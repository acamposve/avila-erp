using Avila.Modules.Billing.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Sales.Contracts;

public sealed record SalesQuoteLineInput(
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<TaxRuleSelection> Taxes);

public sealed record CreateSalesQuoteCommand(
    Guid CompanyId,
    Guid PartyId,
    Guid WarehouseId,
    string Currency,
    DateTimeOffset TaxPoint,
    IReadOnlyList<SalesQuoteLineInput> Lines,
    string IdempotencyKey,
    string CorrelationId);

public sealed record SalesQuoteLineDto(
    Guid Id,
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    decimal BaseAmount,
    decimal TaxTotal,
    IReadOnlyList<TaxRuleSelection> Taxes);

public sealed record SalesQuoteDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    Guid WarehouseId,
    string Number,
    string Status,
    string Currency,
    DateTimeOffset TaxPoint,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    string TaxValidationStatus,
    IReadOnlyList<SalesQuoteLineDto> Lines,
    int Version);

public sealed record ConfirmSalesOrderCommand(
    Guid QuoteId,
    DateTimeOffset TaxPoint,
    string IdempotencyKey,
    string CorrelationId);

public sealed record SalesOrderLineDto(
    Guid Id,
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    decimal BaseAmount,
    decimal TaxTotal,
    IReadOnlyList<TaxRuleSelection> Taxes,
    Guid? ReservationId);

public sealed record SalesOrderDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    Guid QuoteId,
    Guid WarehouseId,
    string Number,
    string Status,
    string Currency,
    DateTimeOffset TaxPoint,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    string TaxValidationStatus,
    Guid? TaxSnapshotId,
    IReadOnlyList<SalesOrderLineDto> Lines,
    int Version);

public sealed record CancelSalesOrderCommand(
    Guid OrderId,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record SetCustomerCreditLimitCommand(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    decimal CreditLimit,
    string IdempotencyKey,
    string CorrelationId);

public sealed record CreditLimitDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    decimal CreditLimit,
    int Version);

public interface ISalesOperationsModule
{
    Task<SalesQuoteDto> CreateQuoteAsync(
        IUnitOfWork unitOfWork,
        CreateSalesQuoteCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<SalesOrderDto> ConfirmOrderAsync(
        IUnitOfWork unitOfWork,
        ConfirmSalesOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<SalesOrderDto> CancelOrderAsync(
        IUnitOfWork unitOfWork,
        CancelSalesOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<CreditLimitDto> SetCreditLimitAsync(
        IUnitOfWork unitOfWork,
        SetCustomerCreditLimitCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<SalesQuoteDto?> GetQuoteAsync(
        IUnitOfWork unitOfWork,
        Guid quoteId,
        CancellationToken cancellationToken = default);

    Task<SalesOrderDto?> GetOrderAsync(
        IUnitOfWork unitOfWork,
        Guid orderId,
        CancellationToken cancellationToken = default);

    Task<CreditLimitDto?> GetCreditLimitAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
        CancellationToken cancellationToken = default);
}
