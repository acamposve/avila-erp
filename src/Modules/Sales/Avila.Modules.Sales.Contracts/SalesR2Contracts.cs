using Avila.Modules.Billing.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Sales.Contracts;

public sealed record SalesQuoteLineInput(
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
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
    Guid? PriceListId,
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
    Guid? DiscountApprovalRequestId,
    string? DiscountApprovalStatus,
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
    Guid? PriceListId,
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

public static class SalesApprovalTypes
{
    public const string QuoteDiscount = "sales.quote.discount";
}

public sealed record ConfigureDiscountPolicyCommand(
    decimal ThresholdAmount,
    string RequiredRole,
    string IdempotencyKey,
    string CorrelationId);

public sealed record DiscountPolicyDto(
    string Type,
    decimal ThresholdAmount,
    string RequiredRole);

public sealed record DecideDiscountApprovalCommand(
    Guid QuoteId,
    bool Approve,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record CreatePriceListCommand(
    Guid CompanyId,
    string Code,
    string Name,
    string Currency,
    bool IsBase,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PriceListDto(
    Guid Id,
    Guid CompanyId,
    string Code,
    string Name,
    string Currency,
    bool IsBase,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo,
    int Version,
    IReadOnlyList<PriceListItemDto> Items);

public sealed record SetPriceListItemCommand(
    Guid PriceListId,
    Guid ItemId,
    decimal UnitPrice,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PriceListItemDto(
    Guid Id,
    Guid PriceListId,
    Guid ItemId,
    decimal UnitPrice);

public sealed record AssignCustomerPriceListCommand(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    Guid PriceListId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record CustomerPriceListDto(
    Guid Id,
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    Guid PriceListId,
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

    Task<PriceListDto> CreatePriceListAsync(
        IUnitOfWork unitOfWork,
        CreatePriceListCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PriceListItemDto> SetPriceListItemAsync(
        IUnitOfWork unitOfWork,
        SetPriceListItemCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<CustomerPriceListDto> AssignCustomerPriceListAsync(
        IUnitOfWork unitOfWork,
        AssignCustomerPriceListCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<DiscountPolicyDto> ConfigureDiscountPolicyAsync(
        IUnitOfWork unitOfWork,
        ConfigureDiscountPolicyCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<SalesQuoteDto> DecideDiscountApprovalAsync(
        IUnitOfWork unitOfWork,
        DecideDiscountApprovalCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PriceListDto?> GetPriceListAsync(
        IUnitOfWork unitOfWork,
        Guid priceListId,
        CancellationToken cancellationToken = default);

    Task<CustomerPriceListDto?> GetCustomerPriceListAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        Guid partyId,
        string currency,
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
