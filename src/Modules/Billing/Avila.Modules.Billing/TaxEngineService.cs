using Avila.Modules.Billing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Outbox;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Modules.Billing;

internal sealed class TaxEngineService
{
    public async Task<TaxRuleVersionDto> PublishTaxRuleAsync(
        IUnitOfWork unitOfWork,
        PublishTaxRuleCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken)
    {
        var taxType = NormalizeCode(command.TaxType, "TAX_TYPE_INVALID");
        var taxCode = NormalizeCode(command.TaxCode, "TAX_CODE_INVALID");
        var categoryCode = NormalizeCategory(command.CategoryCode);
        var rate = TaxCalculationMath.NormalizeRate(command.Rate);
        if (command.IsExempt && rate != 0m)
        {
            throw new DomainException("TAX_EXEMPT_RATE_INVALID");
        }

        if (command.EffectiveFrom == default)
        {
            throw new DomainException("TAX_EFFECTIVE_FROM_REQUIRED");
        }

        if (command.EffectiveTo.HasValue && command.EffectiveTo.Value <= command.EffectiveFrom)
        {
            throw new DomainException("TAX_EFFECTIVE_RANGE_INVALID");
        }

        if (string.IsNullOrWhiteSpace(command.LegalSource) || command.LegalSource.Trim().Length > 400)
        {
            throw new DomainException("TAX_LEGAL_SOURCE_REQUIRED");
        }

        if (string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId)
            || command.CorrelationId.Trim().Length > 120)
        {
            throw new DomainException("TAX_IDEMPOTENCY_OR_CORRELATION_REQUIRED");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingTaxManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.tax_rule.publish",
            IdempotencyService.HashRequest(new
            {
                taxType,
                taxCode,
                categoryCode,
                rate,
                command.IsExempt,
                command.LegalSource,
                command.EffectiveFrom,
                command.EffectiveTo
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<TaxRuleVersionDto>(lease);
        }

        await using (var lockCommand = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction))
        {
            lockCommand.Parameters.AddWithValue(
                "key",
                $"{unitOfWork.TenantId:D}|tax-rule|{taxType}|{taxCode}|{categoryCode}");
            await lockCommand.ExecuteScalarAsync(cancellationToken);
        }

        await using var context = new BillingDbContext(
            unitOfWork.OptionsFor<BillingDbContext>("billing"));
        unitOfWork.Enlist(context);
        var overlaps = await context.TaxRuleVersions.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.TaxType == taxType
                 && x.TaxCode == taxCode
                 && x.CategoryCode == categoryCode
                 && x.EffectiveFrom < (command.EffectiveTo ?? DateTimeOffset.MaxValue)
                 && (x.EffectiveTo == null || x.EffectiveTo > command.EffectiveFrom),
            cancellationToken);
        if (overlaps)
        {
            throw new DomainException("TAX_RULE_EFFECTIVE_RANGE_OVERLAP");
        }

        var versionNumber = (await context.TaxRuleVersions
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.TaxType == taxType
                        && x.TaxCode == taxCode
                        && x.CategoryCode == categoryCode)
            .MaxAsync(x => (int?)x.VersionNumber, cancellationToken) ?? 0) + 1;
        var rule = new TaxRuleVersion
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            TaxType = taxType,
            TaxCode = taxCode,
            CategoryCode = categoryCode,
            Rate = rate,
            IsExempt = command.IsExempt,
            LegalSource = command.LegalSource.Trim(),
            ValidationStatus = TaxValidationStatuses.Pending,
            EffectiveFrom = command.EffectiveFrom,
            EffectiveTo = command.EffectiveTo,
            VersionNumber = versionNumber,
            CreatedBy = actor.UserId
        };
        context.TaxRuleVersions.Add(rule);
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToDto(rule);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "billing.tax_rule.published",
            "tax_rule_version",
            rule.Id,
            before: null,
            after: dto,
            command.CorrelationId.Trim(),
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "billing.tax_rule.published",
            new { rule = dto },
            command.CorrelationId.Trim(),
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<TaxRuleVersionDto?> GetEffectiveTaxRuleAsync(
        IUnitOfWork unitOfWork,
        string taxType,
        string taxCode,
        string? categoryCode,
        DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var type = NormalizeCode(taxType, "TAX_TYPE_INVALID");
        var code = NormalizeCode(taxCode, "TAX_CODE_INVALID");
        var category = NormalizeCategory(categoryCode);
        await using var context = new BillingDbContext(
            unitOfWork.OptionsFor<BillingDbContext>("billing"));
        unitOfWork.Enlist(context);
        var rule = await ResolveRuleAsync(
            context,
            unitOfWork,
            type,
            code,
            category,
            at,
            cancellationToken);
        return rule is null ? null : ToDto(rule);
    }

    public async Task<TaxCalculationResultDto> CalculateTaxAsync(
        IUnitOfWork unitOfWork,
        CalculateTaxCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = new BillingDbContext(
            unitOfWork.OptionsFor<BillingDbContext>("billing"));
        unitOfWork.Enlist(context);
        return await CalculateAsync(context, unitOfWork, command, cancellationToken);
    }

    public async Task<TaxSnapshotDto> CreateTaxSnapshotAsync(
        IUnitOfWork unitOfWork,
        CreateTaxSnapshotCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.DocumentType)
            || command.DocumentType.Trim().Length > 60
            || command.DocumentId == Guid.Empty)
        {
            throw new DomainException("TAX_SNAPSHOT_DOCUMENT_REQUIRED");
        }

        if (command.TaxPoint == default
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId)
            || command.CorrelationId.Trim().Length > 120)
        {
            throw new DomainException("TAX_SNAPSHOT_INPUT_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingTaxRead,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.tax_snapshot.create",
            IdempotencyService.HashRequest(new
            {
                command.DocumentType,
                command.DocumentId,
                command.Currency,
                command.TaxPoint,
                command.Lines
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<TaxSnapshotDto>(lease);
        }

        var documentType = command.DocumentType.Trim();
        await using (var lockCommand = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction))
        {
            lockCommand.Parameters.AddWithValue(
                "key",
                $"{unitOfWork.TenantId:D}|tax-snapshot|{documentType}|{command.DocumentId:D}");
            await lockCommand.ExecuteScalarAsync(cancellationToken);
        }

        var existing = await FindSnapshotAsync(
            unitOfWork,
            documentType,
            command.DocumentId,
            cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        var calculation = await CalculateTaxAsync(
            unitOfWork,
            new CalculateTaxCommand(command.Currency, command.TaxPoint, command.Lines),
            cancellationToken);
        var snapshotId = Guid.NewGuid();
        var snapshot = new TaxSnapshot
        {
            Id = snapshotId,
            TenantId = unitOfWork.TenantId,
            DocumentType = documentType,
            DocumentId = command.DocumentId,
            Currency = calculation.Currency,
            TaxPoint = calculation.TaxPoint,
            Subtotal = calculation.Subtotal,
            TaxTotal = calculation.TaxTotal,
            Total = calculation.Total,
            ValidationStatus = calculation.ValidationStatus,
            CorrelationId = command.CorrelationId.Trim()
        };

        var inputByLine = command.Lines.ToDictionary(x => x.LineNumber);
        var lines = new List<TaxSnapshotLine>();
        var taxes = new List<TaxSnapshotTax>();
        foreach (var resultLine in calculation.Lines)
        {
            var input = inputByLine[resultLine.LineNumber];
            var line = new TaxSnapshotLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                SnapshotId = snapshotId,
                LineNumber = resultLine.LineNumber,
                Description = resultLine.Description,
                Quantity = TaxCalculationMath.NormalizeQuantity(input.Quantity),
                UnitPrice = TaxCalculationMath.NormalizeUnitPrice(input.UnitPrice),
                DiscountAmount = Money.Round(input.DiscountAmount, TaxCalculationMath.AmountScale),
                BaseAmount = resultLine.BaseAmount,
                CategoryCode = NormalizeCategory(input.CategoryCode)
            };
            lines.Add(line);
            taxes.AddRange(resultLine.Taxes.Select(tax => new TaxSnapshotTax
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                SnapshotId = snapshotId,
                LineId = line.Id,
                TaxType = tax.TaxType,
                TaxCode = tax.TaxCode,
                CategoryCode = tax.CategoryCode,
                RuleVersionId = tax.RuleVersionId,
                RuleVersionNumber = tax.RuleVersionNumber,
                Rate = tax.Rate,
                IsExempt = tax.IsExempt,
                TaxableBase = tax.TaxableBase,
                TaxAmount = tax.TaxAmount,
                LegalSource = tax.LegalSource,
                ValidationStatus = tax.ValidationStatus
            }));
        }

        await using (var context = new BillingDbContext(
                         unitOfWork.OptionsFor<BillingDbContext>("billing")))
        {
            unitOfWork.Enlist(context);
            context.TaxSnapshots.Add(snapshot);
            context.TaxSnapshotLines.AddRange(lines);
            context.TaxSnapshotTaxes.AddRange(taxes);
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = new TaxSnapshotDto(
            snapshot.Id,
            snapshot.DocumentType,
            snapshot.DocumentId,
            snapshot.Currency,
            snapshot.TaxPoint,
            snapshot.Subtotal,
            snapshot.TaxTotal,
            snapshot.Total,
            snapshot.ValidationStatus,
            lines.OrderBy(x => x.LineNumber)
                .Select(line => new TaxSnapshotLineDto(
                    line.LineNumber,
                    line.Description,
                    line.Quantity,
                    line.UnitPrice,
                    line.DiscountAmount,
                    line.BaseAmount,
                    line.CategoryCode,
                    taxes.Where(x => x.LineId == line.Id)
                        .OrderBy(x => x.TaxType)
                        .ThenBy(x => x.TaxCode)
                        .Select(ToComponent)
                        .ToList()))
                .ToList(),
            snapshot.CreatedAt);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "billing.tax_snapshot.captured",
            "tax_snapshot",
            snapshot.Id,
            before: null,
            after: new { dto.DocumentType, dto.DocumentId, dto.Subtotal, dto.TaxTotal, dto.Total },
            command.CorrelationId.Trim(),
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "billing.tax_snapshot.captured",
            new { snapshot = dto },
            command.CorrelationId.Trim(),
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<TaxSnapshotDto?> GetTaxSnapshotAsync(
        IUnitOfWork unitOfWork,
        string documentType,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(documentType) || documentId == Guid.Empty)
        {
            throw new DomainException("TAX_SNAPSHOT_DOCUMENT_REQUIRED");
        }

        return await FindSnapshotAsync(unitOfWork, documentType.Trim(), documentId, cancellationToken);
    }

    private static async Task<TaxCalculationResultDto> CalculateAsync(
        BillingDbContext context,
        IUnitOfWork unitOfWork,
        CalculateTaxCommand command,
        CancellationToken cancellationToken)
    {
        var currency = TaxCalculationMath.NormalizeCurrency(command.Currency);
        if (command.TaxPoint == default)
        {
            throw new DomainException("TAX_POINT_REQUIRED");
        }

        if (command.Lines is null || command.Lines.Count == 0 || command.Lines.Count > 1000)
        {
            throw new DomainException("TAX_LINES_INVALID");
        }

        if (command.Lines.Select(x => x.LineNumber).Distinct().Count() != command.Lines.Count
            || command.Lines.Any(x => x.LineNumber <= 0))
        {
            throw new DomainException("TAX_LINE_NUMBERS_INVALID");
        }

        var allPending = false;
        var results = new List<TaxLineResultDto>();
        foreach (var line in command.Lines)
        {
            if (string.IsNullOrWhiteSpace(line.Description) || line.Description.Trim().Length > 240)
            {
                throw new DomainException("TAX_LINE_DESCRIPTION_INVALID");
            }

            if (line.Taxes is null || line.Taxes.Count == 0)
            {
                throw new DomainException("TAX_SELECTION_REQUIRED");
            }

            var selections = line.Taxes
                .Select(x => new TaxRuleSelection(
                    NormalizeCode(x.TaxType, "TAX_TYPE_INVALID"),
                    NormalizeCode(x.TaxCode, "TAX_CODE_INVALID")))
                .ToList();
            if (selections.Select(x => (x.TaxType, x.TaxCode)).Distinct().Count() != selections.Count)
            {
                throw new DomainException("TAX_SELECTION_DUPLICATED");
            }

            var category = NormalizeCategory(line.CategoryCode);
            var baseAmount = TaxCalculationMath.CalculateLineBase(
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount);
            var components = new List<TaxComponentDto>();
            foreach (var selection in selections)
            {
                var rule = await ResolveRuleAsync(
                    context,
                    unitOfWork,
                    selection.TaxType,
                    selection.TaxCode,
                    category,
                    command.TaxPoint,
                    cancellationToken)
                    ?? throw new DomainException(
                        $"TAX_RULE_NOT_FOUND:{selection.TaxType}:{selection.TaxCode}");
                var taxAmount = TaxCalculationMath.CalculateTaxAmount(
                    baseAmount,
                    rule.Rate,
                    rule.IsExempt);
                if (rule.ValidationStatus == TaxValidationStatuses.Pending)
                {
                    allPending = true;
                }

                components.Add(new TaxComponentDto(
                    rule.TaxType,
                    rule.TaxCode,
                    rule.CategoryCode,
                    rule.Id,
                    rule.VersionNumber,
                    rule.Rate,
                    rule.IsExempt,
                    baseAmount,
                    taxAmount,
                    rule.LegalSource,
                    rule.ValidationStatus));
            }

            results.Add(new TaxLineResultDto(
                line.LineNumber,
                line.Description.Trim(),
                baseAmount,
                components,
                Money.Round(components.Sum(x => x.TaxAmount), TaxCalculationMath.AmountScale)));
        }

        var subtotal = Money.Round(results.Sum(x => x.BaseAmount), TaxCalculationMath.AmountScale);
        var taxTotal = Money.Round(results.Sum(x => x.TaxTotal), TaxCalculationMath.AmountScale);
        return new TaxCalculationResultDto(
            currency,
            command.TaxPoint,
            subtotal,
            taxTotal,
            subtotal + taxTotal,
            allPending ? TaxValidationStatuses.Pending : TaxValidationStatuses.Verified,
            results.OrderBy(x => x.LineNumber).ToList());
    }

    private static async Task<TaxRuleVersion?> ResolveRuleAsync(
        BillingDbContext context,
        IUnitOfWork unitOfWork,
        string taxType,
        string taxCode,
        string categoryCode,
        DateTimeOffset at,
        CancellationToken cancellationToken)
    {
        var candidates = await context.TaxRuleVersions
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.TaxType == taxType
                        && x.TaxCode == taxCode
                        && x.EffectiveFrom <= at
                        && (x.EffectiveTo == null || x.EffectiveTo > at))
            .ToListAsync(cancellationToken);
        if (candidates.Count == 0)
        {
            return null;
        }

        if (!string.IsNullOrEmpty(categoryCode))
        {
            var specific = candidates.SingleOrDefault(x => x.CategoryCode == categoryCode);
            if (specific is not null)
            {
                return specific;
            }
        }

        return candidates.SingleOrDefault(x => x.CategoryCode.Length == 0);
    }

    private static async Task<TaxSnapshotDto?> FindSnapshotAsync(
        IUnitOfWork unitOfWork,
        string documentType,
        Guid documentId,
        CancellationToken cancellationToken)
    {
        await using var context = new BillingDbContext(
            unitOfWork.OptionsFor<BillingDbContext>("billing"));
        unitOfWork.Enlist(context);
        var header = await context.TaxSnapshots
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.DocumentType == documentType
                     && x.DocumentId == documentId,
                cancellationToken);
        if (header is null)
        {
            return null;
        }

        var lines = await context.TaxSnapshotLines
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.SnapshotId == header.Id)
            .OrderBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        var taxes = await context.TaxSnapshotTaxes
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.SnapshotId == header.Id)
            .ToListAsync(cancellationToken);
        return new TaxSnapshotDto(
            header.Id,
            header.DocumentType,
            header.DocumentId,
            header.Currency,
            header.TaxPoint,
            header.Subtotal,
            header.TaxTotal,
            header.Total,
            header.ValidationStatus,
            lines.Select(line => new TaxSnapshotLineDto(
                line.LineNumber,
                line.Description,
                line.Quantity,
                line.UnitPrice,
                line.DiscountAmount,
                line.BaseAmount,
                line.CategoryCode,
                taxes.Where(x => x.LineId == line.Id)
                    .OrderBy(x => x.TaxType)
                    .ThenBy(x => x.TaxCode)
                    .Select(ToComponent)
                    .ToList())).ToList(),
            header.CreatedAt);
    }

    private static TaxComponentDto ToComponent(TaxSnapshotTax tax)
        => new(
            tax.TaxType,
            tax.TaxCode,
            tax.CategoryCode,
            tax.RuleVersionId,
            tax.RuleVersionNumber,
            tax.Rate,
            tax.IsExempt,
            tax.TaxableBase,
            tax.TaxAmount,
            tax.LegalSource,
            tax.ValidationStatus);

    private static TaxRuleVersionDto ToDto(TaxRuleVersion rule)
        => new(
            rule.Id,
            rule.TaxType,
            rule.TaxCode,
            rule.CategoryCode,
            rule.Rate,
            rule.IsExempt,
            rule.LegalSource,
            rule.ValidationStatus,
            rule.EffectiveFrom,
            rule.EffectiveTo,
            rule.VersionNumber,
            rule.CreatedBy,
            rule.CreatedAt);

    private static string NormalizeCode(string? value, string error)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > 64)
        {
            throw new DomainException(error);
        }

        return value.Trim().ToUpperInvariant();
    }

    private static string NormalizeCategory(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        if (value.Trim().Length > 64)
        {
            throw new DomainException("TAX_CATEGORY_INVALID");
        }

        return value.Trim().ToUpperInvariant();
    }
}
