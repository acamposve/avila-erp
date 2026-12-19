using System.Text.Json;
using Avila.Modules.Billing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Outbox;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Modules.Billing;

public sealed class ReceivablesModule : IReceivablesModule
{
    private static readonly TimeZoneInfo Caracas =
        TimeZoneInfo.FindSystemTimeZoneById("America/Caracas");

    public async Task<ReceivableDto> ConsumeOutboxEventAsync(
        IUnitOfWork unitOfWork,
        ConsumeReceivableEventCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.EventId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("RECEIVABLE_EVENT_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingReceivablesManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.receivables.consume_event",
            IdempotencyService.HashRequest(new { command.EventId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<ReceivableDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"receivable-event|{command.EventId:D}",
            cancellationToken);
        await using (var context = Context(unitOfWork))
        {
            var consumption = await context.ReceivableEventConsumptions
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.EventId == command.EventId,
                    cancellationToken);
            if (consumption is not null)
            {
                var existing = await context.Receivables
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.TenantId == unitOfWork.TenantId && x.Id == consumption.ReceivableId,
                        cancellationToken);
                if (existing is not null)
                {
                    var existingDto = ToDto(existing);
                    await IdempotencyService.CompleteAsync(unitOfWork, lease, existingDto, 200, cancellationToken);
                    return existingDto;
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
                ?? throw new DomainException("RECEIVABLE_EVENT_NOT_FOUND");
        }

        var parsed = ParseEvent(outboxEvent);
        await using (var context = Context(unitOfWork))
        {
            if (parsed.SourceType == "credit_note")
            {
                var invoice = await context.Invoices
                    .AsNoTracking()
                    .SingleOrDefaultAsync(
                        x => x.TenantId == unitOfWork.TenantId && x.Id == parsed.InvoiceId,
                        cancellationToken);
                if (invoice is not null)
                {
                    parsed = parsed with { DocumentDate = BusinessDate(invoice.TaxPoint) };
                }
            }

            var sourceExists = await context.Receivables.AnyAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == parsed.SourceType
                     && x.SourceId == parsed.SourceId,
                cancellationToken);
            if (sourceExists)
            {
                throw new DomainException("RECEIVABLE_SOURCE_EXISTS");
            }

            var receivable = new Receivable
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                CompanyId = parsed.CompanyId,
                PartyId = parsed.PartyId,
                InvoiceId = parsed.InvoiceId,
                InvoiceNumber = parsed.InvoiceNumber,
                OrderId = parsed.OrderId,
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
            context.Receivables.Add(receivable);
            context.ReceivableEventConsumptions.Add(new ReceivableEventConsumption
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                EventId = command.EventId,
                EventType = outboxEvent.EventType,
                ReceivableId = receivable.Id
            });
            await context.SaveChangesAsync(cancellationToken);
            var dto = ToDto(receivable);
            await new AuditService().RecordAsync(
                unitOfWork,
                actor,
                "receivables.event.consumed",
                "receivable",
                receivable.Id,
                before: null,
                after: dto,
                command.CorrelationId,
                cancellationToken);
            await new OutboxWriter().EnqueueAsync(
                unitOfWork,
                "receivables.open_item.created",
                new { receivable = dto },
                command.CorrelationId,
                cancellationToken);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
            return dto;
        }
    }

    public async Task<ReceivableCollectionDto> RegisterCollectionAsync(
        IUnitOfWork unitOfWork,
        RegisterReceivableCollectionCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || command.PartyId == Guid.Empty
            || command.CollectionDate == default
            || string.IsNullOrWhiteSpace(command.Reference)
            || command.Allocations is null
            || command.Allocations.Count == 0
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("RECEIVABLE_COLLECTION_INVALID");
        }

        var currency = ReceivablesMath.NormalizeCurrency(command.Currency);
        var amount = ReceivablesMath.NormalizeCollectionAmount(command.Amount);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingReceivablesManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.receivables.collection",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.PartyId,
                currency,
                command.CollectionDate,
                amount,
                command.Reference,
                command.Allocations,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<ReceivableCollectionDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"receivable-collection|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindCollectionBySourceAsync(unitOfWork, command.SourceType, command.SourceId);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        if (command.Allocations.Select(x => x.ReceivableId).Distinct().Count() != command.Allocations.Count)
        {
            throw new DomainException("RECEIVABLE_ALLOCATION_DUPLICATED");
        }

        var allocations = command.Allocations
            .Select(x => (x.ReceivableId, Amount: ReceivablesMath.NormalizeAllocationAmount(x.Amount)))
            .OrderBy(x => x.ReceivableId)
            .ToList();
        if (allocations.Sum(x => x.Amount) != amount)
        {
            ReceivablesMath.EnsureCollectionIsFullyAllocated(amount, allocations.Sum(x => x.Amount));
        }

        await using var context = Context(unitOfWork);
        var locked = new Dictionary<Guid, Receivable>();
        foreach (var allocation in allocations)
        {
            var receivable = await LockReceivableAsync(
                context,
                unitOfWork,
                allocation.ReceivableId,
                cancellationToken);
            if (receivable.CompanyId != command.CompanyId
                || receivable.PartyId != command.PartyId
                || !string.Equals(receivable.Currency, currency, StringComparison.Ordinal)
                || receivable.OpenAmount <= 0m)
            {
                throw new DomainException("RECEIVABLE_NOT_COLLECTIBLE");
            }

            ReceivablesMath.EnsureNotOverpaid(receivable.OpenAmount, allocation.Amount);
            locked[receivable.Id] = receivable;
        }

        var collection = new ReceivableCollection
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            CompanyId = command.CompanyId,
            PartyId = command.PartyId,
            Currency = currency,
            CollectionDate = command.CollectionDate,
            Amount = amount,
            Reference = command.Reference.Trim(),
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        context.ReceivableCollections.Add(collection);
        var entities = new List<ReceivableAllocation>();
        foreach (var allocation in allocations)
        {
            var receivable = locked[allocation.ReceivableId];
            receivable.OpenAmount = Money.Round(receivable.OpenAmount - allocation.Amount, ReceivablesMath.MoneyScale);
            receivable.Status = ReceivablesMath.StatusFor(receivable.OriginalAmount, receivable.OpenAmount);
            receivable.Version++;
            entities.Add(new ReceivableAllocation
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                CollectionId = collection.Id,
                ReceivableId = receivable.Id,
                Amount = allocation.Amount
            });
        }

        context.ReceivableAllocations.AddRange(entities);
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToCollectionDto(collection, entities);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "receivables.collection.registered",
            "receivable_collection",
            collection.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "receivables.collection.registered",
            new { collection = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<ReceivableCreditResultDto> ApplyCreditAsync(
        IUnitOfWork unitOfWork,
        ApplyReceivableCreditCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CreditReceivableId == Guid.Empty
            || command.Allocations is null
            || command.Allocations.Count == 0
            || string.IsNullOrWhiteSpace(command.SourceType)
            || command.SourceId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("RECEIVABLE_CREDIT_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingReceivablesManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.receivables.credit",
            IdempotencyService.HashRequest(new
            {
                command.CreditReceivableId,
                command.Allocations,
                command.SourceType,
                command.SourceId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<ReceivableCreditResultDto>(lease);
        }

        if (command.Allocations.Select(x => x.TargetReceivableId).Distinct().Count() != command.Allocations.Count)
        {
            throw new DomainException("RECEIVABLE_CREDIT_ALLOCATION_DUPLICATED");
        }

        await LockSourceAsync(
            unitOfWork,
            $"receivable-credit|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        await using var context = Context(unitOfWork);
        var previous = await context.ReceivableCreditApplications
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.SourceType == command.SourceType.Trim()
                        && x.SourceId == command.SourceId)
            .ToListAsync(cancellationToken);
        if (previous.Count > 0)
        {
            var replay = await BuildCreditResultAsync(
                unitOfWork,
                command.CreditReceivableId,
                previous,
                cancellationToken);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, replay, 200, cancellationToken);
            return replay;
        }

        var allocations = command.Allocations
            .Select(x => (x.TargetReceivableId, Amount: ReceivablesMath.NormalizeAllocationAmount(x.Amount)))
            .OrderBy(x => x.TargetReceivableId)
            .ToList();
        var credit = await LockReceivableAsync(
            context,
            unitOfWork,
            command.CreditReceivableId,
            cancellationToken);
        if (credit.OpenAmount >= 0m)
        {
            throw new DomainException("RECEIVABLE_CREDIT_NOT_AVAILABLE");
        }

        var total = allocations.Sum(x => x.Amount);
        if (total > Math.Abs(credit.OpenAmount))
        {
            throw new DomainException("RECEIVABLE_CREDIT_OVERAPPLIED");
        }

        foreach (var allocation in allocations)
        {
            var target = await LockReceivableAsync(
                context,
                unitOfWork,
                allocation.TargetReceivableId,
                cancellationToken);
            if (target.Id == credit.Id
                || target.CompanyId != credit.CompanyId
                || target.PartyId != credit.PartyId
                || !string.Equals(target.Currency, credit.Currency, StringComparison.Ordinal)
                || target.OpenAmount <= 0m)
            {
                throw new DomainException("RECEIVABLE_CREDIT_TARGET_INVALID");
            }

            ReceivablesMath.EnsureNotOverpaid(target.OpenAmount, allocation.Amount);
        }

        credit.OpenAmount = Money.Round(credit.OpenAmount + total, ReceivablesMath.MoneyScale);
        credit.Status = ReceivablesMath.StatusFor(credit.OriginalAmount, credit.OpenAmount);
        credit.Version++;
        var entities = new List<ReceivableCreditApplication>();
        foreach (var allocation in allocations)
        {
            var target = await context.Receivables.SingleAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == allocation.TargetReceivableId,
                cancellationToken);
            target.OpenAmount = Money.Round(target.OpenAmount - allocation.Amount, ReceivablesMath.MoneyScale);
            target.Status = ReceivablesMath.StatusFor(target.OriginalAmount, target.OpenAmount);
            target.Version++;
            entities.Add(new ReceivableCreditApplication
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                CreditReceivableId = credit.Id,
                TargetReceivableId = target.Id,
                Amount = allocation.Amount,
                SourceType = command.SourceType.Trim(),
                SourceId = command.SourceId,
                CreatedBy = actor.UserId,
                CorrelationId = command.CorrelationId.Trim()
            });
        }

        context.ReceivableCreditApplications.AddRange(entities);
        await context.SaveChangesAsync(cancellationToken);
        var result = new ReceivableCreditResultDto(
            credit.Id,
            credit.OpenAmount,
            entities.Select(x => new ReceivableCreditApplicationDto(
                x.Id,
                x.CreditReceivableId,
                x.TargetReceivableId,
                x.Amount)).ToList());
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "receivables.credit.applied",
            "receivable",
            credit.Id,
            before: null,
            after: result,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "receivables.credit.applied",
            new { creditApplication = result },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, result, 201, cancellationToken);
        return result;
    }

    public async Task<ReceivableDto?> GetReceivableAsync(
        IUnitOfWork unitOfWork,
        Guid receivableId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var receivable = await context.Receivables
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == receivableId,
                cancellationToken);
        return receivable is null ? null : ToDto(receivable);
    }

    public async Task<IReadOnlyList<ReceivableDto>> GetOpenReceivablesAsync(
        IUnitOfWork unitOfWork,
        Guid? companyId = null,
        Guid? partyId = null,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var query = context.Receivables
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.OpenAmount != 0m);
        if (companyId.HasValue)
        {
            query = query.Where(x => x.CompanyId == companyId.Value);
        }

        if (partyId.HasValue)
        {
            query = query.Where(x => x.PartyId == partyId.Value);
        }

        var rows = await query
            .OrderBy(x => x.DocumentDate)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        return rows.Select(ToDto).ToList();
    }

    public async Task<IReadOnlyList<ReceivableAgingRowDto>> GetAgingAsync(
        IUnitOfWork unitOfWork,
        DateOnly asOfDate,
        Guid? companyId = null,
        Guid? partyId = null,
        CancellationToken cancellationToken = default)
    {
        if (asOfDate == default)
        {
            throw new DomainException("RECEIVABLE_AGING_DATE_REQUIRED");
        }

        await using var context = Context(unitOfWork);
        var query = context.Receivables
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.OpenAmount != 0m);
        if (companyId.HasValue)
        {
            query = query.Where(x => x.CompanyId == companyId.Value);
        }

        if (partyId.HasValue)
        {
            query = query.Where(x => x.PartyId == partyId.Value);
        }

        var receivables = await query.ToListAsync(cancellationToken);
        var rows = new List<ReceivableAgingRowDto>();
        foreach (var group in receivables.GroupBy(x => new { x.CompanyId, x.PartyId, x.Currency }))
        {
            decimal current = 0m, d1 = 0m, d31 = 0m, d61 = 0m, over = 0m, credits = 0m;
            foreach (var receivable in group)
            {
                if (receivable.OpenAmount < 0m)
                {
                    credits += -receivable.OpenAmount;
                    continue;
                }

                var bucket = ReceivablesMath.AgingBucket(
                    receivable.DocumentDate,
                    receivable.DueDate,
                    asOfDate);
                switch (bucket)
                {
                    case "current": current += receivable.OpenAmount; break;
                    case "1-30": d1 += receivable.OpenAmount; break;
                    case "31-60": d31 += receivable.OpenAmount; break;
                    case "61-90": d61 += receivable.OpenAmount; break;
                    default: over += receivable.OpenAmount; break;
                }
            }

            var net = current + d1 + d31 + d61 + over - credits;
            rows.Add(new ReceivableAgingRowDto(
                group.Key.CompanyId,
                group.Key.PartyId,
                group.Key.Currency,
                Money.Round(current, 4),
                Money.Round(d1, 4),
                Money.Round(d31, 4),
                Money.Round(d61, 4),
                Money.Round(over, 4),
                Money.Round(credits, 4),
                Money.Round(net, 4)));
        }

        return rows
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.PartyId)
            .ThenBy(x => x.Currency)
            .ToList();
    }

    public async Task<decimal> GetOpenBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default)
    {
        var normalizedCurrency = ReceivablesMath.NormalizeCurrency(currency);
        await using var context = Context(unitOfWork);
        var amounts = await context.Receivables
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.CompanyId == companyId
                        && x.PartyId == partyId
                        && x.Currency == normalizedCurrency
                        && x.OpenAmount != 0m)
            .Select(x => x.OpenAmount)
            .ToListAsync(cancellationToken);
        return Money.Round(amounts.Sum(), ReceivablesMath.MoneyScale);
    }

    public async Task<IReadOnlyList<Guid>> GetInvoicedOrderIdsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default)
    {
        var normalizedCurrency = ReceivablesMath.NormalizeCurrency(currency);
        await using var context = Context(unitOfWork);
        var orderIds = await context.Receivables
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.CompanyId == companyId
                        && x.PartyId == partyId
                        && x.Currency == normalizedCurrency
                        && x.SourceType == "invoice"
                        && x.OrderId != null)
            .Select(x => x.OrderId!.Value)
            .Distinct()
            .ToListAsync(cancellationToken);
        return orderIds;
    }

    private sealed record ParsedEvent(
        Guid CompanyId,
        Guid PartyId,
        Guid InvoiceId,
        string InvoiceNumber,
        Guid? OrderId,
        string SourceType,
        Guid SourceId,
        string SourceNumber,
        string Currency,
        DateOnly DocumentDate,
        decimal Amount,
        string Description);

    private static ParsedEvent ParseEvent(OutboxEvent outboxEvent)
    {
        using var document = JsonDocument.Parse(outboxEvent.PayloadJson);
        var root = document.RootElement;
        switch (outboxEvent.EventType)
        {
            case "billing.invoice.issued":
            {
                var invoice = Property(root, "invoice")
                    ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");
                var id = RequiredGuid(invoice, "id");
                var number = RequiredString(invoice, "number");
                return new ParsedEvent(
                    RequiredGuid(invoice, "companyId"),
                    RequiredGuid(invoice, "partyId"),
                    id,
                    number,
                    Property(invoice, "orderId")?.GetGuid(),
                    "invoice",
                    id,
                    number,
                    RequiredString(invoice, "currency"),
                    BusinessDate(RequiredInstant(invoice, "taxPoint")),
                    RequiredDecimal(invoice, "total"),
                    $"Invoice {number}");
            }
            case "billing.credit_note.issued":
            {
                var note = Property(root, "creditNote")
                    ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");
                return new ParsedEvent(
                    RequiredGuid(note, "companyId"),
                    RequiredGuid(note, "partyId"),
                    RequiredGuid(note, "invoiceId"),
                    RequiredString(note, "invoiceNumber"),
                    null,
                    "credit_note",
                    RequiredGuid(note, "id"),
                    RequiredString(note, "number"),
                    RequiredString(note, "currency"),
                    BusinessDate(outboxEvent.OccurredAt),
                    -Math.Abs(RequiredDecimal(note, "total")),
                    "Credit note " + RequiredString(note, "number"));
            }
            case "billing.debit_note.issued":
            {
                var note = Property(root, "debitNote")
                    ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");
                return new ParsedEvent(
                    RequiredGuid(note, "companyId"),
                    RequiredGuid(note, "partyId"),
                    RequiredGuid(note, "invoiceId"),
                    RequiredString(note, "invoiceNumber"),
                    null,
                    "debit_note",
                    RequiredGuid(note, "id"),
                    RequiredString(note, "number"),
                    RequiredString(note, "currency"),
                    BusinessDate(RequiredInstant(note, "taxPoint")),
                    RequiredDecimal(note, "total"),
                    "Debit note " + RequiredString(note, "number"));
            }
            default:
                throw new DomainException("RECEIVABLE_EVENT_TYPE_UNSUPPORTED");
        }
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

    private static Guid RequiredGuid(JsonElement element, string name)
        => Property(element, name)?.GetGuid()
            ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");

    private static string RequiredString(JsonElement element, string name)
        => Property(element, name)?.GetString()
            ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");

    private static decimal RequiredDecimal(JsonElement element, string name)
        => Property(element, name)?.GetDecimal()
            ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");

    private static DateTimeOffset RequiredInstant(JsonElement element, string name)
        => Property(element, name)?.GetDateTimeOffset()
            ?? throw new DomainException("RECEIVABLE_EVENT_PAYLOAD_INVALID");

    private static DateOnly BusinessDate(DateTimeOffset instant)
    {
        var local = TimeZoneInfo.ConvertTime(instant, Caracas);
        return DateOnly.FromDateTime(local.DateTime);
    }

    private async Task<ReceivableCreditResultDto> BuildCreditResultAsync(
        IUnitOfWork unitOfWork,
        Guid creditReceivableId,
        IReadOnlyList<ReceivableCreditApplication> applications,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var credit = await context.Receivables
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == creditReceivableId,
                cancellationToken)
            ?? throw new DomainException("RECEIVABLE_NOT_FOUND");
        return new ReceivableCreditResultDto(
            credit.Id,
            credit.OpenAmount,
            applications.Select(x => new ReceivableCreditApplicationDto(
                x.Id,
                x.CreditReceivableId,
                x.TargetReceivableId,
                x.Amount)).ToList());
    }

    private static async Task<Receivable> LockReceivableAsync(
        BillingDbContext context,
        IUnitOfWork unitOfWork,
        Guid receivableId,
        CancellationToken cancellationToken)
        => await context.Receivables
               .FromSqlInterpolated(
                   $"""
                    SELECT *
                    FROM billing.receivables
                    WHERE id = {receivableId}
                      AND tenant_id = {unitOfWork.TenantId}
                    FOR UPDATE
                    """)
               .SingleOrDefaultAsync(cancellationToken)
           ?? throw new DomainException("RECEIVABLE_NOT_FOUND");

    private static async Task<ReceivableCollectionDto?> FindCollectionBySourceAsync(
        IUnitOfWork unitOfWork,
        string sourceType,
        Guid sourceId)
    {
        await using var context = Context(unitOfWork);
        var collection = await context.ReceivableCollections
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == sourceType.Trim()
                     && x.SourceId == sourceId);
        if (collection is null)
        {
            return null;
        }

        var allocations = await context.ReceivableAllocations
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.CollectionId == collection.Id)
            .ToListAsync();
        return ToCollectionDto(collection, allocations);
    }

    private static ReceivableCollectionDto ToCollectionDto(
        ReceivableCollection collection,
        IReadOnlyList<ReceivableAllocation> allocations)
        => new(
            collection.Id,
            collection.CompanyId,
            collection.PartyId,
            collection.Currency,
            collection.CollectionDate,
            collection.Amount,
            collection.Reference,
            collection.SourceType,
            collection.SourceId,
            allocations.Select(x => new ReceivableCollectionAllocationDto(
                x.Id,
                x.ReceivableId,
                x.Amount)).ToList());

    private static ReceivableDto ToDto(Receivable receivable)
        => new(
            receivable.Id,
            receivable.CompanyId,
            receivable.PartyId,
            receivable.InvoiceId,
            receivable.InvoiceNumber,
            receivable.OrderId,
            receivable.SourceType,
            receivable.SourceId,
            receivable.SourceNumber,
            receivable.Currency,
            receivable.DocumentDate,
            receivable.DueDate,
            receivable.Description,
            receivable.OriginalAmount,
            receivable.OpenAmount,
            receivable.Status,
            receivable.Version);

    private static BillingDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new BillingDbContext(unitOfWork.OptionsFor<BillingDbContext>("billing"));
        unitOfWork.Enlist(context);
        return context;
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
}
