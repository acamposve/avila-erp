using System.Text.Json;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Billing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Numbering;
using Avila.Platform.Outbox;
using Avila.Platform.Persistence;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Modules.Billing;

public sealed class FiscalBillingModule : IFiscalBillingModule
{
    private readonly IAdministrationModule _administration;
    private readonly TaxEngineService _taxEngine = new();

    public FiscalBillingModule(IAdministrationModule administration)
    {
        _administration = administration;
    }

    public async Task<InvoiceDto> IssueInvoiceFromSalesOrderEventAsync(
        IUnitOfWork unitOfWork,
        ConsumeSalesOrderEventCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.EventId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("BILLING_INVOICE_EVENT_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingInvoiceManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.invoice.issue_from_sales_order_event",
            IdempotencyService.HashRequest(new { command.EventId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<InvoiceDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"billing-sales-order-event|{command.EventId:D}",
            cancellationToken);
        await using (var context = Context(unitOfWork))
        {
            var consumption = await context.BillingEventConsumptions
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.EventId == command.EventId,
                    cancellationToken);
            if (consumption is not null)
            {
                var existing = await LoadInvoiceAsync(context, unitOfWork.TenantId, consumption.DocumentId, cancellationToken);
                var existingDto = ToInvoiceDto(existing);
                await IdempotencyService.CompleteAsync(unitOfWork, lease, existingDto, 200, cancellationToken);
                return existingDto;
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
                ?? throw new DomainException("BILLING_INVOICE_EVENT_NOT_FOUND");
        }

        if (outboxEvent.EventType != "sales.order.confirmed")
        {
            throw new DomainException("BILLING_INVOICE_EVENT_TYPE_UNSUPPORTED");
        }

        var order = ParseSalesOrderEvent(outboxEvent);
        if (!string.Equals(order.Status, "confirmed", StringComparison.Ordinal))
        {
            throw new DomainException("BILLING_SOURCE_ORDER_NOT_CONFIRMED");
        }

        if (order.TaxSnapshotId is null)
        {
            throw new DomainException("BILLING_SOURCE_ORDER_SNAPSHOT_REQUIRED");
        }

        await EnsureCompanyFiscalProfileAsync(unitOfWork, order.CompanyId, cancellationToken);
        var snapshot = await _taxEngine.GetTaxSnapshotAsync(
                unitOfWork,
                "sales_order",
                order.Id,
                cancellationToken)
            ?? throw new DomainException("BILLING_SOURCE_ORDER_SNAPSHOT_NOT_FOUND");
        if (snapshot.Id != order.TaxSnapshotId.Value
            || !string.Equals(snapshot.Currency, order.Currency, StringComparison.Ordinal))
        {
            throw new DomainException("BILLING_SOURCE_ORDER_SNAPSHOT_INVALID");
        }

        if (snapshot.Lines.Count != order.Lines.Count)
        {
            throw new DomainException("BILLING_SOURCE_ORDER_SNAPSHOT_LINE_MISMATCH");
        }

        var snapshotByLine = snapshot.Lines.ToDictionary(x => x.LineNumber);
        var invoiceId = Guid.NewGuid();
        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(order.CompanyId),
            "invoice",
            "INV",
            cancellationToken);
        var invoice = new Invoice
        {
            Id = invoiceId,
            TenantId = unitOfWork.TenantId,
            CompanyId = order.CompanyId,
            PartyId = order.PartyId,
            OrderId = order.Id,
            OrderNumber = order.Number,
            Number = number,
            Status = "issued",
            Currency = snapshot.Currency,
            TaxSnapshotId = snapshot.Id,
            TaxPoint = snapshot.TaxPoint,
            Subtotal = snapshot.Subtotal,
            TaxTotal = snapshot.TaxTotal,
            Total = snapshot.Total,
            TaxValidationStatus = snapshot.ValidationStatus,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        foreach (var line in order.Lines.OrderBy(x => x.LineNumber))
        {
            var snapshotLine = snapshotByLine[line.LineNumber];
            var taxTotal = snapshotLine.Taxes.Sum(x => x.TaxAmount);
            invoice.Lines.Add(new InvoiceLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                InvoiceId = invoiceId,
                LineNumber = line.LineNumber,
                OrderLineId = line.Id,
                ReservationId = line.ReservationId,
                ItemId = line.ItemId,
                Description = line.Description,
                Quantity = line.Quantity,
                UnitPrice = line.UnitPrice,
                DiscountAmount = line.DiscountAmount,
                CategoryCode = line.CategoryCode,
                BaseAmount = snapshotLine.BaseAmount,
                TaxTotal = taxTotal,
                TotalAmount = snapshotLine.BaseAmount + taxTotal
            });
        }

        await using (var context = Context(unitOfWork))
        {
            var existing = await context.Invoices
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.OrderId == order.Id,
                    cancellationToken);
            if (existing is not null)
            {
                throw new DomainException("BILLING_INVOICE_ALREADY_EXISTS");
            }

            context.Invoices.Add(invoice);
            context.BillingEventConsumptions.Add(new BillingEventConsumption
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                EventId = command.EventId,
                EventType = outboxEvent.EventType,
                DocumentId = invoice.Id,
                DocumentType = "invoice"
            });
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToInvoiceDto(invoice);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "billing.invoice.issued",
            "invoice",
            invoice.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "billing.invoice.issued",
            new { invoice = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<CreditNoteDto> IssueCreditNoteAsync(
        IUnitOfWork unitOfWork,
        IssueCreditNoteCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.InvoiceId == Guid.Empty
            || command.Lines is null
            || command.Lines.Count == 0
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("BILLING_CREDIT_NOTE_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingInvoiceManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.credit_note.issue",
            IdempotencyService.HashRequest(new
            {
                command.InvoiceId,
                command.Lines,
                command.Reason
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<CreditNoteDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"billing-invoice|{command.InvoiceId:D}",
            cancellationToken);
        await using var context = Context(unitOfWork);
        var invoice = await LoadInvoiceAsync(context, unitOfWork.TenantId, command.InvoiceId, cancellationToken);
        if (command.Lines.Select(x => x.InvoiceLineId).Distinct().Count() != command.Lines.Count)
        {
            throw new DomainException("BILLING_CREDIT_NOTE_LINE_DUPLICATED");
        }

        var noteIds = await context.CreditNotes
            .Where(x => x.TenantId == unitOfWork.TenantId && x.InvoiceId == invoice.Id)
            .Select(x => x.Id)
            .ToListAsync(cancellationToken);
        var creditedLines = noteIds.Count == 0
            ? []
            : await context.CreditNoteLines
                .Where(x => x.TenantId == unitOfWork.TenantId && noteIds.Contains(x.CreditNoteId))
                .ToListAsync(cancellationToken);
        var creditNoteId = Guid.NewGuid();
        var creditNote = new CreditNote
        {
            Id = creditNoteId,
            TenantId = unitOfWork.TenantId,
            CompanyId = invoice.CompanyId,
            PartyId = invoice.PartyId,
            InvoiceId = invoice.Id,
            InvoiceNumber = invoice.Number,
            Number = await DocumentNumberService.ReserveAsync(
                unitOfWork,
                DocumentScope.Company(invoice.CompanyId),
                "credit_note",
                "CN",
                cancellationToken),
            Status = "issued",
            Currency = invoice.Currency,
            Reason = command.Reason.Trim(),
            TaxSnapshotId = invoice.TaxSnapshotId,
            TaxValidationStatus = invoice.TaxValidationStatus,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        foreach (var input in command.Lines.OrderBy(x => x.InvoiceLineId))
        {
            var invoiceLine = invoice.Lines.SingleOrDefault(x => x.Id == input.InvoiceLineId)
                ?? throw new DomainException("BILLING_CREDIT_INVOICE_LINE_NOT_FOUND");
            var quantity = FiscalBillingMath.NormalizeCreditQuantity(input.Quantity);
            var prior = creditedLines.Where(x => x.InvoiceLineId == invoiceLine.Id).ToList();
            var creditedQuantity = prior.Sum(x => x.Quantity);
            var remainingQuantity = Money.Round(invoiceLine.Quantity - creditedQuantity, FiscalBillingMath.QuantityScale);
            FiscalBillingMath.EnsureCreditDoesNotExceedRemaining(quantity, remainingQuantity);
            var alreadyCreditedBase = prior.Sum(x => x.BaseAmount);
            var alreadyCreditedTax = prior.Sum(x => x.TaxTotal);
            var isFinal = quantity == remainingQuantity;
            var baseAmount = isFinal
                ? Money.Round(invoiceLine.BaseAmount - alreadyCreditedBase, FiscalBillingMath.MoneyScale)
                : FiscalBillingMath.ProportionalCredit(invoiceLine.BaseAmount, invoiceLine.Quantity, quantity);
            var taxAmount = isFinal
                ? Money.Round(invoiceLine.TaxTotal - alreadyCreditedTax, FiscalBillingMath.MoneyScale)
                : FiscalBillingMath.ProportionalCredit(invoiceLine.TaxTotal, invoiceLine.Quantity, quantity);
            if (baseAmount < 0m || taxAmount < 0m)
            {
                throw new DomainException("BILLING_CREDIT_AMOUNT_INVALID");
            }

            creditNote.Lines.Add(new CreditNoteLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                CreditNoteId = creditNoteId,
                InvoiceLineId = invoiceLine.Id,
                LineNumber = invoiceLine.LineNumber,
                ItemId = invoiceLine.ItemId,
                Description = invoiceLine.Description,
                Quantity = quantity,
                UnitPrice = invoiceLine.UnitPrice,
                BaseAmount = baseAmount,
                TaxTotal = taxAmount,
                TotalAmount = baseAmount + taxAmount
            });
        }

        creditNote.Subtotal = Money.Round(creditNote.Lines.Sum(x => x.BaseAmount), FiscalBillingMath.MoneyScale);
        creditNote.TaxTotal = Money.Round(creditNote.Lines.Sum(x => x.TaxTotal), FiscalBillingMath.MoneyScale);
        creditNote.Total = Money.Round(creditNote.Lines.Sum(x => x.TotalAmount), FiscalBillingMath.MoneyScale);
        context.CreditNotes.Add(creditNote);
        await context.SaveChangesAsync(cancellationToken);

        var dto = ToCreditNoteDto(creditNote);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "billing.credit_note.issued",
            "credit_note",
            creditNote.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "billing.credit_note.issued",
            new { creditNote = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<DebitNoteDto> IssueDebitNoteAsync(
        IUnitOfWork unitOfWork,
        IssueDebitNoteCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.InvoiceId == Guid.Empty
            || command.TaxPoint == default
            || command.Lines is null
            || command.Lines.Count == 0
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("BILLING_DEBIT_NOTE_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.BillingInvoiceManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "billing.debit_note.issue",
            IdempotencyService.HashRequest(new
            {
                command.InvoiceId,
                command.TaxPoint,
                command.Reason,
                command.Lines
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<DebitNoteDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"billing-invoice|{command.InvoiceId:D}",
            cancellationToken);
        Invoice invoice;
        await using (var context = Context(unitOfWork))
        {
            invoice = await context.Invoices
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.Id == command.InvoiceId,
                    cancellationToken)
                ?? throw new DomainException("BILLING_INVOICE_NOT_FOUND");
        }

        await EnsureCompanyFiscalProfileAsync(unitOfWork, invoice.CompanyId, cancellationToken);
        var debitNoteId = Guid.NewGuid();
        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(invoice.CompanyId),
            "debit_note",
            "DN",
            cancellationToken);
        var snapshot = await _taxEngine.CreateTaxSnapshotAsync(
            unitOfWork,
            new CreateTaxSnapshotCommand(
                "debit_note",
                debitNoteId,
                invoice.Currency,
                command.TaxPoint,
                command.Lines.Select(line => new TaxCalculationLineInput(
                    line.LineNumber,
                    line.Description,
                    FiscalBillingMath.NormalizeNoteQuantity(line.Quantity),
                    line.UnitPrice,
                    line.DiscountAmount,
                    line.CategoryCode,
                    line.Taxes)).ToList(),
                $"billing-debit-note-tax:{debitNoteId:N}",
                command.CorrelationId),
            actor,
            cancellationToken);
        var debitNote = new DebitNote
        {
            Id = debitNoteId,
            TenantId = unitOfWork.TenantId,
            CompanyId = invoice.CompanyId,
            PartyId = invoice.PartyId,
            InvoiceId = invoice.Id,
            InvoiceNumber = invoice.Number,
            Number = number,
            Status = "issued",
            Currency = snapshot.Currency,
            Reason = command.Reason.Trim(),
            TaxPoint = command.TaxPoint,
            TaxSnapshotId = snapshot.Id,
            TaxValidationStatus = snapshot.ValidationStatus,
            Subtotal = snapshot.Subtotal,
            TaxTotal = snapshot.TaxTotal,
            Total = snapshot.Total,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        var snapshotByLine = snapshot.Lines.ToDictionary(x => x.LineNumber);
        foreach (var line in command.Lines.OrderBy(x => x.LineNumber))
        {
            var calculated = snapshotByLine[line.LineNumber];
            var taxTotal = calculated.Taxes.Sum(x => x.TaxAmount);
            debitNote.Lines.Add(new DebitNoteLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                DebitNoteId = debitNoteId,
                LineNumber = line.LineNumber,
                ItemId = line.ItemId,
                Description = line.Description,
                Quantity = FiscalBillingMath.NormalizeNoteQuantity(line.Quantity),
                UnitPrice = line.UnitPrice,
                DiscountAmount = line.DiscountAmount,
                CategoryCode = line.CategoryCode,
                BaseAmount = calculated.BaseAmount,
                TaxTotal = taxTotal,
                TotalAmount = calculated.BaseAmount + taxTotal
            });
        }

        await using (var context = Context(unitOfWork))
        {
            context.DebitNotes.Add(debitNote);
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDebitNoteDto(debitNote);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "billing.debit_note.issued",
            "debit_note",
            debitNote.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "billing.debit_note.issued",
            new { debitNote = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<InvoiceDto?> GetInvoiceAsync(
        IUnitOfWork unitOfWork,
        Guid invoiceId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var invoice = await context.Invoices
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == invoiceId,
                cancellationToken);
        return invoice is null ? null : ToInvoiceDto(invoice);
    }

    public async Task<CreditNoteDto?> GetCreditNoteAsync(
        IUnitOfWork unitOfWork,
        Guid creditNoteId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var note = await context.CreditNotes
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == creditNoteId,
                cancellationToken);
        return note is null ? null : ToCreditNoteDto(note);
    }

    public async Task<DebitNoteDto?> GetDebitNoteAsync(
        IUnitOfWork unitOfWork,
        Guid debitNoteId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var note = await context.DebitNotes
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == debitNoteId,
                cancellationToken);
        return note is null ? null : ToDebitNoteDto(note);
    }

    private async Task EnsureCompanyFiscalProfileAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken)
    {
        var company = await _administration.GetCompanyAsync(unitOfWork, companyId, cancellationToken)
            ?? throw new DomainException("BILLING_COMPANY_NOT_FOUND");
        if (!company.FiscalProfileComplete)
        {
            throw new DomainException("FISCAL_PROFILE_INCOMPLETE: company fiscal profile must be complete before issuing an invoice.");
        }
    }

    private static async Task<Invoice> LoadInvoiceAsync(
        BillingDbContext context,
        Guid tenantId,
        Guid invoiceId,
        CancellationToken cancellationToken)
        => await context.Invoices
               .Include(x => x.Lines)
               .SingleOrDefaultAsync(
                   x => x.TenantId == tenantId && x.Id == invoiceId,
                   cancellationToken)
           ?? throw new DomainException("BILLING_INVOICE_NOT_FOUND");

    private static ParsedOrder ParseSalesOrderEvent(OutboxEvent outboxEvent)
    {
        using var document = JsonDocument.Parse(outboxEvent.PayloadJson);
        var root = document.RootElement;
        var orderElement = Property(root, "order")
            ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID");
        var order = new ParsedOrder(
            Property(orderElement, "id")?.GetGuid()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(orderElement, "companyId")?.GetGuid()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(orderElement, "partyId")?.GetGuid()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(orderElement, "number")?.GetString()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(orderElement, "status")?.GetString()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(orderElement, "currency")?.GetString()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(orderElement, "taxSnapshotId")?.GetGuid(),
            Property(orderElement, "lines")?.EnumerateArray()
                .Select(ParseSalesOrderLine)
                .ToList()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"));
        return order;
    }

    private static ParsedOrderLine ParseSalesOrderLine(JsonElement element)
        => new(
            Property(element, "id")?.GetGuid()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(element, "lineNumber")?.GetInt32()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(element, "itemId")?.GetGuid()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(element, "description")?.GetString() ?? string.Empty,
            Property(element, "quantity")?.GetDecimal()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(element, "unitPrice")?.GetDecimal()
                ?? throw new DomainException("BILLING_SOURCE_ORDER_EVENT_INVALID"),
            Property(element, "discountAmount")?.GetDecimal() ?? 0m,
            Property(element, "categoryCode")?.GetString(),
            Property(element, "reservationId")?.GetGuid());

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

    private static InvoiceDto ToInvoiceDto(Invoice invoice)
        => new(
            invoice.Id,
            invoice.CompanyId,
            invoice.PartyId,
            invoice.OrderId,
            invoice.OrderNumber,
            invoice.Number,
            invoice.Status,
            invoice.Currency,
            invoice.TaxSnapshotId,
            invoice.TaxPoint,
            invoice.Subtotal,
            invoice.TaxTotal,
            invoice.Total,
            invoice.TaxValidationStatus,
            invoice.CreatedBy,
            invoice.Lines
                .OrderBy(x => x.LineNumber)
                .Select(x => new InvoiceLineDto(
                    x.Id,
                    x.LineNumber,
                    x.OrderLineId,
                    x.ReservationId,
                    x.ItemId,
                    x.Description,
                    x.Quantity,
                    x.UnitPrice,
                    x.DiscountAmount,
                    x.CategoryCode,
                    x.BaseAmount,
                    x.TaxTotal,
                    x.TotalAmount))
                .ToList());

    private static CreditNoteDto ToCreditNoteDto(CreditNote note)
        => new(
            note.Id,
            note.CompanyId,
            note.PartyId,
            note.InvoiceId,
            note.InvoiceNumber,
            note.Number,
            note.Status,
            note.Currency,
            note.Reason,
            note.TaxSnapshotId,
            note.TaxValidationStatus,
            note.Subtotal,
            note.TaxTotal,
            note.Total,
            note.Lines
                .OrderBy(x => x.LineNumber)
                .Select(x => new CreditNoteLineDto(
                    x.Id,
                    x.InvoiceLineId,
                    x.LineNumber,
                    x.ItemId,
                    x.Description,
                    x.Quantity,
                    x.UnitPrice,
                    x.BaseAmount,
                    x.TaxTotal,
                    x.TotalAmount))
                .ToList());

    private static DebitNoteDto ToDebitNoteDto(DebitNote note)
        => new(
            note.Id,
            note.CompanyId,
            note.PartyId,
            note.InvoiceId,
            note.InvoiceNumber,
            note.Number,
            note.Status,
            note.Currency,
            note.Reason,
            note.TaxPoint,
            note.TaxSnapshotId,
            note.TaxValidationStatus,
            note.Subtotal,
            note.TaxTotal,
            note.Total,
            note.Lines
                .OrderBy(x => x.LineNumber)
                .Select(x => new DebitNoteLineDto(
                    x.Id,
                    x.LineNumber,
                    x.ItemId,
                    x.Description,
                    x.Quantity,
                    x.UnitPrice,
                    x.DiscountAmount,
                    x.CategoryCode,
                    x.BaseAmount,
                    x.TaxTotal,
                    x.TotalAmount))
                .ToList());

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

    private sealed record ParsedOrder(
        Guid Id,
        Guid CompanyId,
        Guid PartyId,
        string Number,
        string Status,
        string Currency,
        Guid? TaxSnapshotId,
        IReadOnlyList<ParsedOrderLine> Lines);

    private sealed record ParsedOrderLine(
        Guid Id,
        int LineNumber,
        Guid ItemId,
        string Description,
        decimal Quantity,
        decimal UnitPrice,
        decimal DiscountAmount,
        string? CategoryCode,
        Guid? ReservationId);
}
