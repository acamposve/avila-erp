using System.Globalization;
using System.Text.Json;
using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Outbox;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Modules.Purchasing;

public sealed class PayablesModule : IPayablesModule
{
    public async Task<PayableDto> CreateAdjustmentAsync(
        IUnitOfWork unitOfWork,
        CreatePayableAdjustmentCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.SupplierId == Guid.Empty
            || command.DocumentDate == default
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("PAYABLE_ADJUSTMENT_INVALID");
        }

        var currency = PayablesMath.NormalizeCurrency(command.Currency);
        var amount = PayablesMath.NormalizeSignedAmount(command.Amount);
        ValidateSource(command.SourceType, command.SourceId, command.IdempotencyKey);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "payables.adjustment.create",
            IdempotencyService.HashRequest(new
            {
                command.SupplierId,
                command.PurchaseOrderId,
                currency,
                command.DocumentDate,
                command.DueDate,
                amount,
                command.Reason,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PayableDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"payable-adjustment|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindPayableBySourceAsync(unitOfWork, command.SourceType, command.SourceId);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        await using var context = Context(unitOfWork);
        var supplierExists = await context.Suppliers.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.Id == command.SupplierId
                 && x.IsActive,
            cancellationToken);
        if (!supplierExists)
        {
            throw new DomainException("PAYABLE_SUPPLIER_NOT_FOUND");
        }

        var payable = new Payable
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            SupplierId = command.SupplierId,
            PurchaseOrderId = command.PurchaseOrderId,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            SourceNumber = command.SourceId.ToString("N")[..12],
            Currency = currency,
            DocumentDate = command.DocumentDate,
            DueDate = command.DueDate,
            Description = command.Reason.Trim(),
            OriginalAmount = amount,
            OpenAmount = amount,
            Status = "open"
        };
        context.Payables.Add(payable);
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToDto(payable);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "payables.adjustment.created",
            "payable",
            payable.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "payables.adjustment.created",
            new { payable = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<PayablePaymentDto> RegisterPaymentAsync(
        IUnitOfWork unitOfWork,
        RegisterPayablePaymentCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.SupplierId == Guid.Empty
            || command.PaymentDate == default
            || string.IsNullOrWhiteSpace(command.Reference)
            || command.Allocations is null
            || command.Allocations.Count == 0)
        {
            throw new DomainException("PAYABLE_PAYMENT_INVALID");
        }

        var currency = PayablesMath.NormalizeCurrency(command.Currency);
        var amount = PayablesMath.NormalizePaymentAmount(command.Amount);
        ValidateSource(command.SourceType, command.SourceId, command.IdempotencyKey);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "payables.payment.register",
            IdempotencyService.HashRequest(new
            {
                command.SupplierId,
                currency,
                command.PaymentDate,
                amount,
                command.Reference,
                command.Allocations,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PayablePaymentDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"payable-payment|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindPaymentBySourceAsync(unitOfWork, command.SourceType, command.SourceId);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        if (command.Allocations.Select(x => x.PayableId).Distinct().Count() != command.Allocations.Count)
        {
            throw new DomainException("PAYABLE_ALLOCATION_DUPLICATED");
        }

        var allocations = command.Allocations
            .Select(x => (x.PayableId, Amount: PayablesMath.NormalizeAllocationAmount(x.Amount)))
            .OrderBy(x => x.PayableId)
            .ToList();
        if (allocations.Sum(x => x.Amount) != amount)
        {
            PayablesMath.EnsurePaymentIsFullyAllocated(amount, allocations.Sum(x => x.Amount));
        }

        await using var context = Context(unitOfWork);
        var supplierExists = await context.Suppliers.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.Id == command.SupplierId
                 && x.IsActive,
            cancellationToken);
        if (!supplierExists)
        {
            throw new DomainException("PAYABLE_SUPPLIER_NOT_FOUND");
        }

        var locked = new Dictionary<Guid, Payable>();
        foreach (var allocation in allocations)
        {
            var payable = await LockPayableAsync(
                context,
                unitOfWork,
                allocation.PayableId,
                cancellationToken);
            if (payable.SupplierId != command.SupplierId
                || !string.Equals(payable.Currency, currency, StringComparison.Ordinal)
                || payable.OpenAmount <= 0m)
            {
                throw new DomainException("PAYABLE_NOT_PAYABLE");
            }

            PayablesMath.EnsureNotOverpaid(payable.OpenAmount, allocation.Amount);
            locked[payable.Id] = payable;
        }

        var payment = new PayablePayment
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            SupplierId = command.SupplierId,
            Currency = currency,
            PaymentDate = command.PaymentDate,
            Amount = amount,
            Reference = command.Reference.Trim(),
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        context.PayablePayments.Add(payment);
        var entities = new List<PayableAllocation>();
        foreach (var allocation in allocations)
        {
            var payable = locked[allocation.PayableId];
            payable.OpenAmount = Money.Round(payable.OpenAmount - allocation.Amount, PayablesMath.AmountScale);
            payable.Status = PayablesMath.StatusFor(payable.OriginalAmount, payable.OpenAmount);
            payable.Version++;
            entities.Add(new PayableAllocation
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                PaymentId = payment.Id,
                PayableId = payable.Id,
                Amount = allocation.Amount
            });
        }

        context.PayableAllocations.AddRange(entities);
        await context.SaveChangesAsync(cancellationToken);

        var dto = new PayablePaymentDto(
            payment.Id,
            payment.SupplierId,
            payment.Currency,
            payment.PaymentDate,
            payment.Amount,
            payment.Reference,
            payment.SourceType,
            payment.SourceId,
            entities.Select(x => new PayablePaymentAllocationDto(
                x.Id,
                x.PayableId,
                x.Amount)).ToList());
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "payables.payment.applied",
            "payable_payment",
            payment.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "payables.payment.applied",
            new { payment = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<PayableCreditResultDto> ApplyCreditAsync(
        IUnitOfWork unitOfWork,
        ApplyPayableCreditCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CreditPayableId == Guid.Empty
            || command.Allocations is null
            || command.Allocations.Count == 0)
        {
            throw new DomainException("PAYABLE_CREDIT_INVALID");
        }

        ValidateSource(command.SourceType, command.SourceId, command.IdempotencyKey);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "payables.credit.apply",
            IdempotencyService.HashRequest(new
            {
                command.CreditPayableId,
                command.Allocations,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PayableCreditResultDto>(lease);
        }

        if (command.Allocations.Select(x => x.TargetPayableId).Distinct().Count() != command.Allocations.Count)
        {
            throw new DomainException("PAYABLE_CREDIT_ALLOCATION_DUPLICATED");
        }

        await LockSourceAsync(
            unitOfWork,
            $"payable-credit|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        await using var context = Context(unitOfWork);
        var applications = await context.PayableCreditApplications
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.SourceType == command.SourceType.Trim()
                        && x.SourceId == command.SourceId)
            .ToListAsync(cancellationToken);
        if (applications.Count > 0)
        {
            var replayResult = await BuildCreditResultAsync(
                unitOfWork,
                command.CreditPayableId,
                applications,
                cancellationToken);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, replayResult, 200, cancellationToken);
            return replayResult;
        }

        var allocations = command.Allocations
            .Select(x => (x.TargetPayableId, Amount: PayablesMath.NormalizeAllocationAmount(x.Amount)))
            .OrderBy(x => x.TargetPayableId)
            .ToList();
        var credit = await LockPayableAsync(
            context,
            unitOfWork,
            command.CreditPayableId,
            cancellationToken);
        if (credit.OpenAmount >= 0m)
        {
            throw new DomainException("PAYABLE_CREDIT_NOT_AVAILABLE");
        }

        var total = allocations.Sum(x => x.Amount);
        if (total > Math.Abs(credit.OpenAmount))
        {
            throw new DomainException("PAYABLE_CREDIT_OVERAPPLIED");
        }

        foreach (var allocation in allocations)
        {
            var target = await LockPayableAsync(
                context,
                unitOfWork,
                allocation.TargetPayableId,
                cancellationToken);
            if (target.Id == credit.Id
                || target.SupplierId != credit.SupplierId
                || !string.Equals(target.Currency, credit.Currency, StringComparison.Ordinal)
                || target.OpenAmount <= 0m)
            {
                throw new DomainException("PAYABLE_CREDIT_TARGET_INVALID");
            }

            PayablesMath.EnsureNotOverpaid(target.OpenAmount, allocation.Amount);
        }

        credit.OpenAmount = Money.Round(credit.OpenAmount + total, PayablesMath.AmountScale);
        credit.Status = PayablesMath.StatusFor(credit.OriginalAmount, credit.OpenAmount);
        credit.Version++;
        var entities = new List<PayableCreditApplication>();
        foreach (var allocation in allocations)
        {
            var target = await context.Payables.SingleAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == allocation.TargetPayableId,
                cancellationToken);
            target.OpenAmount = Money.Round(target.OpenAmount - allocation.Amount, PayablesMath.AmountScale);
            target.Status = PayablesMath.StatusFor(target.OriginalAmount, target.OpenAmount);
            target.Version++;
            entities.Add(new PayableCreditApplication
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                CreditPayableId = credit.Id,
                TargetPayableId = target.Id,
                Amount = allocation.Amount,
                SourceType = command.SourceType.Trim(),
                SourceId = command.SourceId,
                CreatedBy = actor.UserId,
                CorrelationId = command.CorrelationId.Trim()
            });
        }

        context.PayableCreditApplications.AddRange(entities);
        await context.SaveChangesAsync(cancellationToken);
        var result = new PayableCreditResultDto(
            credit.Id,
            credit.OpenAmount,
            entities.Select(x => new PayableCreditApplicationDto(
                x.Id,
                x.CreditPayableId,
                x.TargetPayableId,
                x.Amount)).ToList());
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "payables.credit.applied",
            "payable",
            credit.Id,
            before: null,
            after: result,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "payables.credit.applied",
            new { creditApplication = result },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, result, 201, cancellationToken);
        return result;
    }

    public async Task<PayableDto> ConsumeOutboxEventAsync(
        IUnitOfWork unitOfWork,
        ConsumePayableEventCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.EventId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("PAYABLE_EVENT_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.PurchasingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "payables.outbox.consume",
            IdempotencyService.HashRequest(new { command.EventId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<PayableDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"payable-event|{command.EventId:D}",
            cancellationToken);
        await using (var context = Context(unitOfWork))
        {
            var consumption = await context.PayableEventConsumptions
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.EventId == command.EventId,
                    cancellationToken);
            if (consumption is not null)
            {
                var existing = await context.Payables
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.TenantId == unitOfWork.TenantId && x.Id == consumption.PayableId,
                        cancellationToken);
                if (existing is not null)
                {
                    var dto = ToDto(existing);
                    await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
                    return dto;
                }
            }
        }

        OutboxEvent outboxEvent;
        await using (var platform = new PlatformDbContext(
                         unitOfWork.OptionsFor<PlatformDbContext>("platform")))
        {
            unitOfWork.Enlist(platform);
            outboxEvent = await platform.OutboxEvents
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.Id == command.EventId,
                    cancellationToken)
                ?? throw new DomainException("PAYABLE_EVENT_NOT_FOUND");
        }

        var parsed = ParseOutboxEvent(outboxEvent);
        await using (var context = Context(unitOfWork))
        {
            var supplierExists = await context.Suppliers.AnyAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == parsed.SupplierId,
                cancellationToken);
            if (!supplierExists)
            {
                throw new DomainException("PAYABLE_SUPPLIER_NOT_FOUND");
            }

            var sourceExists = await context.Payables.AnyAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == parsed.SourceType
                     && x.SourceId == parsed.SourceId,
                cancellationToken);
            if (sourceExists)
            {
                throw new DomainException("PAYABLE_SOURCE_EXISTS");
            }

            var payable = new Payable
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                SupplierId = parsed.SupplierId,
                PurchaseOrderId = parsed.PurchaseOrderId,
                SourceType = parsed.SourceType,
                SourceId = parsed.SourceId,
                SourceNumber = parsed.SourceNumber,
                EventId = command.EventId,
                Currency = parsed.Currency,
                DocumentDate = parsed.DocumentDate,
                Description = parsed.Description,
                OriginalAmount = parsed.Amount,
                OpenAmount = parsed.Amount,
                Status = "open"
            };
            context.Payables.Add(payable);
            context.PayableEventConsumptions.Add(new PayableEventConsumption
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                EventId = command.EventId,
                EventType = outboxEvent.EventType,
                PayableId = payable.Id
            });
            await context.SaveChangesAsync(cancellationToken);
            var dto = ToDto(payable);
            await new AuditService().RecordAsync(
                unitOfWork,
                actor,
                "payables.outbox.consumed",
                "payable",
                payable.Id,
                before: null,
                after: dto,
                command.CorrelationId,
                cancellationToken);
            await new OutboxWriter().EnqueueAsync(
                unitOfWork,
                "payables.payable.opened",
                new { payable = dto },
                command.CorrelationId,
                cancellationToken);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
            return dto;
        }
    }

    public async Task<PayableDto?> GetPayableAsync(
        IUnitOfWork unitOfWork,
        Guid payableId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var payable = await context.Payables
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == payableId,
                cancellationToken);
        return payable is null ? null : ToDto(payable);
    }

    public async Task<IReadOnlyList<PayableDto>> GetOpenPayablesAsync(
        IUnitOfWork unitOfWork,
        Guid? supplierId = null,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var query = context.Payables
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.OpenAmount != 0m);
        if (supplierId.HasValue)
        {
            query = query.Where(x => x.SupplierId == supplierId.Value);
        }

        var rows = await query
            .OrderBy(x => x.DocumentDate)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<PayableAgingRowDto>> GetAgingAsync(
        IUnitOfWork unitOfWork,
        DateOnly asOfDate,
        Guid? supplierId = null,
        CancellationToken cancellationToken = default)
    {
        if (asOfDate == default)
        {
            throw new DomainException("PAYABLE_AGING_DATE_REQUIRED");
        }

        await using var context = Context(unitOfWork);
        var query = context.Payables
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.OpenAmount != 0m);
        if (supplierId.HasValue)
        {
            query = query.Where(x => x.SupplierId == supplierId.Value);
        }

        var payables = await query.ToListAsync(cancellationToken);
        var supplierIds = payables.Select(x => x.SupplierId).Distinct().ToList();
        var suppliers = await context.Suppliers
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && supplierIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name, cancellationToken);
        var rows = new List<PayableAgingRowDto>();
        foreach (var group in payables.GroupBy(x => x.SupplierId))
        {
            decimal current = 0m, d1 = 0m, d31 = 0m, d61 = 0m, over = 0m, credits = 0m;
            foreach (var payable in group)
            {
                if (payable.OpenAmount < 0m)
                {
                    credits += -payable.OpenAmount;
                    continue;
                }

                var bucket = PayablesMath.AgingBucket(
                    payable.DocumentDate,
                    payable.DueDate,
                    asOfDate);
                switch (bucket)
                {
                    case "current": current += payable.OpenAmount; break;
                    case "1-30": d1 += payable.OpenAmount; break;
                    case "31-60": d31 += payable.OpenAmount; break;
                    case "61-90": d61 += payable.OpenAmount; break;
                    default: over += payable.OpenAmount; break;
                }
            }

            var net = current + d1 + d31 + d61 + over - credits;
            rows.Add(new PayableAgingRowDto(
                group.Key,
                suppliers.GetValueOrDefault(group.Key, string.Empty),
                Money.Round(current, 4),
                Money.Round(d1, 4),
                Money.Round(d31, 4),
                Money.Round(d61, 4),
                Money.Round(over, 4),
                Money.Round(credits, 4),
                Money.Round(net, 4)));
        }

        return rows.OrderBy(x => x.SupplierName).ThenBy(x => x.SupplierId).ToList();
    }

    private async Task<PayableCreditResultDto> BuildCreditResultAsync(
        IUnitOfWork unitOfWork,
        Guid creditPayableId,
        IReadOnlyList<PayableCreditApplication> applications,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var credit = await context.Payables
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == creditPayableId,
                cancellationToken)
            ?? throw new DomainException("PAYABLE_NOT_FOUND");
        return new PayableCreditResultDto(
            credit.Id,
            credit.OpenAmount,
            applications.Select(x => new PayableCreditApplicationDto(
                x.Id,
                x.CreditPayableId,
                x.TargetPayableId,
                x.Amount)).ToList());
    }

    private sealed record ParsedEvent(
        Guid SupplierId,
        Guid? PurchaseOrderId,
        string SourceType,
        Guid SourceId,
        string SourceNumber,
        string Currency,
        DateOnly DocumentDate,
        decimal Amount,
        string Description);

    private static ParsedEvent ParseOutboxEvent(OutboxEvent outboxEvent)
    {
        using var document = JsonDocument.Parse(outboxEvent.PayloadJson);
        var root = document.RootElement;
        var apHook = Property(root, "apHook")
            ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID");
        var nestedName = outboxEvent.EventType switch
        {
            "purchasing.goods-receipt.posted" => "receipt",
            "purchasing.purchase-return.posted" => "purchaseReturn",
            _ => throw new DomainException("PAYABLE_EVENT_TYPE_UNSUPPORTED")
        };
        var nested = Property(root, nestedName)
            ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID");
        var sourceType = outboxEvent.EventType == "purchasing.goods-receipt.posted"
            ? "goods_receipt"
            : "purchase_return";
        var amount = Property(apHook, "amount")?.GetDecimal()
            ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID");
        if ((sourceType == "goods_receipt" && amount <= 0m)
            || (sourceType == "purchase_return" && amount >= 0m))
        {
            throw new DomainException("PAYABLE_EVENT_AMOUNT_SIGN_INVALID");
        }

        var businessDate = Property(nested, "businessDate")?.GetString()
            ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID");
        var sourceNumber = Property(nested, "number")?.GetString()
            ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID");
        var descriptionPrefix = sourceType == "goods_receipt"
            ? "Goods receipt"
            : "Vendor return";
        return new ParsedEvent(
            Property(apHook, "supplierId")?.GetGuid()
                ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID"),
            Property(apHook, "purchaseOrderId")?.GetGuid(),
            sourceType,
            Property(nested, "id")?.GetGuid()
                ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID"),
            sourceNumber,
            Property(apHook, "currency")?.GetString()
                ?? throw new DomainException("PAYABLE_EVENT_PAYLOAD_INVALID"),
            DateOnly.Parse(businessDate, CultureInfo.InvariantCulture),
            amount,
            $"{descriptionPrefix} {sourceNumber}");
    }

    private static JsonElement? Property(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static PurchasingDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new PurchasingDbContext(
            unitOfWork.OptionsFor<PurchasingDbContext>("purchasing"));
        unitOfWork.Enlist(context);
        return context;
    }

    private static async Task<Payable> LockPayableAsync(
        PurchasingDbContext context,
        IUnitOfWork unitOfWork,
        Guid payableId,
        CancellationToken cancellationToken)
    {
        return await context.Payables
            .FromSqlInterpolated(
                $"""
                 SELECT *
                 FROM purchasing.payables
                 WHERE id = {payableId}
                   AND tenant_id = {unitOfWork.TenantId}
                 FOR UPDATE
                 """)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("PAYABLE_NOT_FOUND");
    }

    private static async Task<PayableDto?> FindPayableBySourceAsync(
        IUnitOfWork unitOfWork,
        string sourceType,
        Guid sourceId)
    {
        await using var context = Context(unitOfWork);
        var payable = await context.Payables
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == sourceType.Trim()
                     && x.SourceId == sourceId);
        return payable is null ? null : ToDto(payable);
    }

    private static async Task<PayablePaymentDto?> FindPaymentBySourceAsync(
        IUnitOfWork unitOfWork,
        string sourceType,
        Guid sourceId)
    {
        await using var context = Context(unitOfWork);
        var payment = await context.PayablePayments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == sourceType.Trim()
                     && x.SourceId == sourceId);
        if (payment is null)
        {
            return null;
        }

        var allocations = await context.PayableAllocations
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.PaymentId == payment.Id)
            .ToListAsync();
        return new PayablePaymentDto(
            payment.Id,
            payment.SupplierId,
            payment.Currency,
            payment.PaymentDate,
            payment.Amount,
            payment.Reference,
            payment.SourceType,
            payment.SourceId,
            allocations.Select(x => new PayablePaymentAllocationDto(
                x.Id,
                x.PayableId,
                x.Amount)).ToList());
    }

    private static async Task LockSourceAsync(
        IUnitOfWork unitOfWork,
        string key,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction);
        command.Parameters.AddWithValue("key", $"{unitOfWork.TenantId:D}|{key}");
        await command.ExecuteScalarAsync(cancellationToken);
    }

    private static void ValidateSource(string? sourceType, Guid sourceId, string? idempotencyKey)
    {
        if (sourceId == Guid.Empty
            || string.IsNullOrWhiteSpace(sourceType)
            || sourceType.Trim().Length > 64
            || string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new DomainException("PAYABLE_SOURCE_INVALID");
        }
    }

    private static PayableDto ToDto(Payable payable)
        => new(
            payable.Id,
            payable.SupplierId,
            payable.PurchaseOrderId,
            payable.SourceType,
            payable.SourceId,
            payable.SourceNumber,
            payable.Currency,
            payable.DocumentDate,
            payable.DueDate,
            payable.Description,
            payable.OriginalAmount,
            payable.OpenAmount,
            payable.Status,
            payable.Version);
}
