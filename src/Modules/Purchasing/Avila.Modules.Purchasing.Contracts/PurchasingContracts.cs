using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Purchasing.Contracts;

public sealed record CreateSupplierCommand(
    string Code,
    string Name,
    string TaxId,
    string Currency,
    string? PaymentTerms = null);

public sealed record SupplierDto(
    Guid Id,
    string Code,
    string Name,
    string TaxId,
    string Currency,
    string? PaymentTerms,
    bool IsActive,
    int Version);

public sealed record PurchaseTaxSelection(string TaxType, string TaxCode);

public sealed record PurchaseOrderLineInput(
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    Guid? UnitOfMeasureId,
    decimal UnitCost,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<PurchaseTaxSelection> Taxes);

public sealed record CreatePurchaseOrderCommand(
    Guid CompanyId,
    Guid SupplierId,
    string Currency,
    DateTimeOffset OrderDate,
    IReadOnlyList<PurchaseOrderLineInput> Lines,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record DecidePurchaseOrderCommand(
    Guid PurchaseOrderId,
    bool Approve,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PurchaseOrderLineDto(
    Guid Id,
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    Guid? UnitOfMeasureId,
    decimal UnitCost,
    decimal NetUnitCost,
    decimal ConversionFactor,
    decimal DiscountAmount,
    decimal LineTotal,
    string CategoryCode,
    decimal ReceivedQuantity,
    decimal ReturnedQuantity);

public sealed record PurchaseOrderDto(
    Guid Id,
    Guid SupplierId,
    string Number,
    string Status,
    string Currency,
    DateTimeOffset OrderDate,
    decimal Subtotal,
    decimal TaxTotal,
    decimal Total,
    Guid? TaxSnapshotId,
    Guid? ApprovalRequestId,
    IReadOnlyList<PurchaseOrderLineDto> Lines);

public sealed record PurchaseReceiptLineInput(
    Guid PurchaseOrderLineId,
    decimal Quantity,
    Guid? LotId = null);

public sealed record CreateGoodsReceiptCommand(
    Guid PurchaseOrderId,
    Guid WarehouseId,
    DateOnly BusinessDate,
    IReadOnlyList<PurchaseReceiptLineInput> Lines,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record GoodsReceiptLineDto(
    Guid Id,
    Guid PurchaseOrderLineId,
    Guid ItemId,
    Guid? LotId,
    decimal Quantity,
    decimal BaseQuantity,
    Guid? UnitOfMeasureId,
    decimal ConversionFactor,
    decimal UnitCost,
    decimal BaseUnitCost,
    decimal TotalCost,
    decimal StockTotalCost,
    decimal ReturnedQuantity);

public sealed record GoodsReceiptDto(
    Guid Id,
    Guid PurchaseOrderId,
    Guid SupplierId,
    Guid WarehouseId,
    string Number,
    string Status,
    string Currency,
    DateOnly BusinessDate,
    decimal TotalCost,
    IReadOnlyList<GoodsReceiptLineDto> Lines);

public sealed record PurchaseReturnLineInput(
    Guid GoodsReceiptLineId,
    decimal Quantity);

public sealed record CreatePurchaseReturnCommand(
    Guid PurchaseOrderId,
    Guid WarehouseId,
    DateOnly BusinessDate,
    IReadOnlyList<PurchaseReturnLineInput> Lines,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PurchaseReturnLineDto(
    Guid Id,
    Guid GoodsReceiptLineId,
    Guid ItemId,
    Guid? LotId,
    decimal Quantity,
    decimal BaseQuantity,
    decimal UnitCost,
    decimal TotalCost);

public sealed record PurchaseReturnDto(
    Guid Id,
    Guid PurchaseOrderId,
    Guid SupplierId,
    Guid WarehouseId,
    string Number,
    string Status,
    string Currency,
    DateOnly BusinessDate,
    decimal TotalCost,
    IReadOnlyList<PurchaseReturnLineDto> Lines);

public interface IPurchasingModule
{
    Task<SupplierDto> CreateSupplierAsync(
        IUnitOfWork unitOfWork,
        CreateSupplierCommand command,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderDto> CreatePurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        CreatePurchaseOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderDto> DecidePurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        DecidePurchaseOrderCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<GoodsReceiptDto> PostGoodsReceiptAsync(
        IUnitOfWork unitOfWork,
        CreateGoodsReceiptCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PurchaseReturnDto> PostPurchaseReturnAsync(
        IUnitOfWork unitOfWork,
        CreatePurchaseReturnCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<PurchaseOrderDto?> GetPurchaseOrderAsync(
        IUnitOfWork unitOfWork,
        Guid purchaseOrderId,
        CancellationToken cancellationToken = default);

    Task<GoodsReceiptDto?> GetGoodsReceiptAsync(
        IUnitOfWork unitOfWork,
        Guid goodsReceiptId,
        CancellationToken cancellationToken = default);

    Task<PurchaseReturnDto?> GetPurchaseReturnAsync(
        IUnitOfWork unitOfWork,
        Guid purchaseReturnId,
        CancellationToken cancellationToken = default);
}
