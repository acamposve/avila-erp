using Avila.Platform.Tenancy;

namespace Avila.Modules.Inventory.Contracts;

public sealed record CreateItemCommand(
    string Sku,
    string Name,
    decimal UnitPrice,
    decimal TaxRate,
    bool IsService,
    string? TaxClassificationCode = null,
    Guid? CategoryId = null,
    Guid? UnitOfMeasureId = null);

public sealed record ItemDto(
    Guid Id,
    Guid TenantId,
    string Sku,
    string Name,
    decimal UnitPrice,
    decimal TaxRate,
    bool IsService,
    string? TaxClassificationCode = null,
    Guid? CategoryId = null,
    Guid? UnitOfMeasureId = null,
    int Version = 1);

public sealed record CreateCategoryCommand(string Name, string? ParentCode = null);
public sealed record CategoryDto(Guid Id, string Name, string? ParentCode, int Version = 1);

public sealed record CreateWarehouseCommand(string Code, string Name, string? Address = null);
public sealed record WarehouseDto(Guid Id, string Code, string Name, string? Address, bool IsActive, int Version = 1);

public sealed record CreateUnitOfMeasureCommand(string Code, string Name);
public sealed record UnitOfMeasureDto(Guid Id, string Code, string Name, int Version = 1);

public sealed record CreateItemVariantCommand(Guid ItemId, string Sku, string Name);
public sealed record ItemVariantDto(Guid Id, Guid ItemId, string Sku, string Name, int Version = 1);

public sealed record CreateBinLocationCommand(Guid WarehouseId, string Code, string Name);
public sealed record BinLocationDto(Guid Id, Guid WarehouseId, string Code, string Name, int Version = 1);

public sealed record StockReceiptCommand(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    decimal UnitCost,
    string Currency,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    string IdempotencyKey,
    string CorrelationId,
    DateOnly BusinessDate,
    Guid? LotId = null);

public sealed record StockIssueCommand(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    string IdempotencyKey,
    string CorrelationId,
    DateOnly BusinessDate,
    Guid? LotId = null);

public sealed record StockMovementDto(
    Guid Id,
    Guid WarehouseId,
    Guid ItemId,
    string MovementType,
    decimal Quantity,
    decimal UnitCost,
    decimal TotalCost,
    string Currency,
    decimal BalanceAfter,
    decimal AverageCostAfter,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    string CorrelationId,
    DateOnly BusinessDate,
    DateTimeOffset OccurredAt,
    Guid? LotId = null);

public sealed record StockBalanceDto(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    decimal Reserved,
    decimal AvailableQuantity,
    decimal AverageCost,
    string Currency,
    bool AllowNegative,
    int Version,
    DateTimeOffset UpdatedAt);

public sealed record KardexQuery(
    Guid WarehouseId,
    Guid ItemId,
    DateOnly? From = null,
    DateOnly? To = null,
    int Offset = 0,
    int Limit = 200);

public sealed record KardexDto(
    Guid WarehouseId,
    Guid ItemId,
    decimal OpeningQuantity,
    decimal OpeningAverageCost,
    IReadOnlyList<StockMovementDto> Lines);

public partial interface IInventoryModule
{
    Task<ItemDto> CreateItemAsync(
        IUnitOfWork unitOfWork,
        CreateItemCommand command,
        CancellationToken cancellationToken = default);

    Task<CategoryDto> CreateCategoryAsync(
        IUnitOfWork unitOfWork,
        CreateCategoryCommand command,
        CancellationToken cancellationToken = default);

    Task<WarehouseDto> CreateWarehouseAsync(
        IUnitOfWork unitOfWork,
        CreateWarehouseCommand command,
        CancellationToken cancellationToken = default);

    Task<UnitOfMeasureDto> CreateUnitOfMeasureAsync(
        IUnitOfWork unitOfWork,
        CreateUnitOfMeasureCommand command,
        CancellationToken cancellationToken = default);

    Task<ItemVariantDto> CreateVariantAsync(
        IUnitOfWork unitOfWork,
        CreateItemVariantCommand command,
        CancellationToken cancellationToken = default);

    Task<BinLocationDto> CreateBinLocationAsync(
        IUnitOfWork unitOfWork,
        CreateBinLocationCommand command,
        CancellationToken cancellationToken = default);

    Task<ItemDto?> GetItemAsync(
        IUnitOfWork unitOfWork,
        Guid itemId,
        CancellationToken cancellationToken = default);

    Task<StockMovementDto> ReceiveStockAsync(
        IUnitOfWork unitOfWork,
        StockReceiptCommand command,
        CancellationToken cancellationToken = default);

    Task<StockMovementDto> IssueStockAsync(
        IUnitOfWork unitOfWork,
        StockIssueCommand command,
        CancellationToken cancellationToken = default);

    Task<StockBalanceDto?> GetStockBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        CancellationToken cancellationToken = default);

    Task<KardexDto> GetKardexAsync(
        IUnitOfWork unitOfWork,
        KardexQuery query,
        CancellationToken cancellationToken = default);
}
