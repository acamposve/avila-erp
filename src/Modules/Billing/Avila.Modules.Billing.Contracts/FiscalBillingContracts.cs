using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Billing.Contracts;

public sealed record ConsumeSalesOrderEventCommand(
    Guid EventId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record CreditNoteLineInput(
    Guid InvoiceLineId,
    decimal Quantity);

public sealed record IssueCreditNoteCommand(
    Guid InvoiceId,
    IReadOnlyList<CreditNoteLineInput> Lines,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record DebitNoteLineInput(
    int LineNumber,
    Guid? ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<TaxRuleSelection> Taxes);

public sealed record IssueDebitNoteCommand(
    Guid InvoiceId,
    string Reason,
    DateTimeOffset TaxPoint,
    IReadOnlyList<DebitNoteLineInput> Lines,
    string IdempotencyKey,
    string CorrelationId);

public sealed record InvoiceLineDto(
    Guid Id,
    int LineNumber,
    Guid OrderLineId,
    Guid? ReservationId,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    decimal BaseAmount,
    decimal TaxTotal,
    decimal TotalAmount);

public sealed record InvoiceDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    Guid OrderId,
    string OrderNumber,
    string Number,
    string Status,
    string Currency,
    Guid TaxSnapshotId,
    DateTimeOffset TaxPoint,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    string TaxValidationStatus,
    Guid CreatedBy,
    IReadOnlyList<InvoiceLineDto> Lines);

public sealed record CreditNoteLineDto(
    Guid Id,
    Guid InvoiceLineId,
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal BaseAmount,
    decimal TaxTotal,
    decimal TotalAmount);

public sealed record CreditNoteDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    Guid InvoiceId,
    string InvoiceNumber,
    string Number,
    string Status,
    string Currency,
    string Reason,
    Guid TaxSnapshotId,
    string TaxValidationStatus,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    IReadOnlyList<CreditNoteLineDto> Lines);

public sealed record DebitNoteLineDto(
    Guid Id,
    int LineNumber,
    Guid? ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    decimal BaseAmount,
    decimal TaxTotal,
    decimal TotalAmount);

public sealed record DebitNoteDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    Guid InvoiceId,
    string InvoiceNumber,
    string Number,
    string Status,
    string Currency,
    string Reason,
    DateTimeOffset TaxPoint,
    Guid TaxSnapshotId,
    string TaxValidationStatus,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    IReadOnlyList<DebitNoteLineDto> Lines);

public interface IFiscalBillingModule
{
    Task<InvoiceDto> IssueInvoiceFromSalesOrderEventAsync(
        IUnitOfWork unitOfWork,
        ConsumeSalesOrderEventCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<CreditNoteDto> IssueCreditNoteAsync(
        IUnitOfWork unitOfWork,
        IssueCreditNoteCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<DebitNoteDto> IssueDebitNoteAsync(
        IUnitOfWork unitOfWork,
        IssueDebitNoteCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<InvoiceDto?> GetInvoiceAsync(
        IUnitOfWork unitOfWork,
        Guid invoiceId,
        CancellationToken cancellationToken = default);

    Task<CreditNoteDto?> GetCreditNoteAsync(
        IUnitOfWork unitOfWork,
        Guid creditNoteId,
        CancellationToken cancellationToken = default);

    Task<DebitNoteDto?> GetDebitNoteAsync(
        IUnitOfWork unitOfWork,
        Guid debitNoteId,
        CancellationToken cancellationToken = default);
}
