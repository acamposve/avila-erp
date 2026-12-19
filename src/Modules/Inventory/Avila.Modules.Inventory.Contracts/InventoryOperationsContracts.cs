using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Inventory.Contracts;

public sealed record CreateUomConversionCommand(
    Guid FromUnitOfMeasureId,
    Guid ToUnitOfMeasureId,
    decimal Factor);

public sealed record UomConversionDto(
    Guid Id,
    Guid FromUnitOfMeasureId,
    Guid ToUnitOfMeasureId,
    decimal Factor,
    int Version);

public sealed record CreateStockLotCommand(
    Guid ItemId,
    string LotNumber,
    DateOnly? ExpiresOn = null);

public sealed record StockLotDto(
    Guid Id,
    Guid ItemId,
    string LotNumber,
    DateOnly? ExpiresOn,
    int Version);

public sealed record StockLotBalanceDto(
    Guid LotId,
    Guid ItemId,
    string LotNumber,
    DateOnly? ExpiresOn,
    decimal Quantity);

public sealed record SetReorderPointCommand(
    Guid WarehouseId,
    Guid ItemId,
    decimal MinimumQuantity,
    decimal MaximumQuantity);

public sealed record ReorderPointDto(
    Guid Id,
    Guid WarehouseId,
    Guid ItemId,
    decimal MinimumQuantity,
    decimal MaximumQuantity,
    int Version);

public sealed record LowStockDto(
    Guid WarehouseId,
    Guid ItemId,
    decimal OnHand,
    decimal Reserved,
    decimal Available,
    decimal MinimumQuantity,
    decimal MaximumQuantity,
    decimal SuggestedQuantity);

public sealed record ReserveStockCommand(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record ReleaseStockReservationCommand(
    Guid ReservationId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record StockReservationDto(
    Guid Id,
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    string Status,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReleasedAt,
    int Version);

public sealed record StockTransferLineCommand(
    Guid ItemId,
    decimal Quantity,
    Guid? LotId = null,
    Guid? SourceLineId = null);

public sealed record TransferStockCommand(
    Guid FromWarehouseId,
    Guid ToWarehouseId,
    IReadOnlyList<StockTransferLineCommand> Lines,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId,
    DateOnly BusinessDate);

public sealed record StockTransferLineDto(
    Guid Id,
    Guid ItemId,
    Guid? LotId,
    decimal Quantity,
    decimal UnitCost,
    decimal TotalCost,
    Guid? SourceLineId,
    decimal FromBalanceAfter,
    decimal ToBalanceAfter,
    decimal ToAverageCostAfter);

public sealed record StockTransferDto(
    Guid Id,
    Guid FromWarehouseId,
    Guid ToWarehouseId,
    string Status,
    IReadOnlyList<StockTransferLineDto> Lines,
    string SourceType,
    Guid SourceId,
    string CorrelationId,
    DateOnly BusinessDate,
    DateTimeOffset OccurredAt,
    int Version);

public sealed record RequestStockAdjustmentCommand(
    Guid WarehouseId,
    Guid ItemId,
    decimal QuantityDelta,
    decimal? UnitCost,
    string? Currency,
    Guid? LotId,
    string Reason,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId,
    DateOnly BusinessDate);

public sealed record DecideStockAdjustmentCommand(
    Guid AdjustmentId,
    bool Approve,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PostStockAdjustmentCommand(
    Guid AdjustmentId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record StockAdjustmentDto(
    Guid Id,
    Guid WarehouseId,
    Guid ItemId,
    Guid? LotId,
    decimal QuantityDelta,
    decimal UnitCost,
    decimal TotalCost,
    string Currency,
    string Reason,
    string Status,
    Guid? ApprovalRequestId,
    Guid RequestedBy,
    Guid? DecidedBy,
    DateTimeOffset? DecidedAt,
    DateTimeOffset? PostedAt,
    string SourceType,
    Guid SourceId,
    string CorrelationId,
    DateOnly BusinessDate,
    int Version);

public sealed record OpenStockCountCommand(
    Guid WarehouseId,
    IReadOnlyList<Guid> ItemIds,
    string Reason,
    string SourceType,
    Guid SourceId,
    string IdempotencyKey,
    string CorrelationId,
    DateOnly BusinessDate,
    string? Currency = null);

public sealed record RecordStockCountLineCommand(
    Guid CountId,
    Guid ItemId,
    decimal CountedQuantity,
    string IdempotencyKey,
    string CorrelationId);

public sealed record PostStockCountCommand(
    Guid CountId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record StockCountLineDto(
    Guid Id,
    Guid ItemId,
    decimal ExpectedQuantity,
    decimal? CountedQuantity,
    decimal? VarianceQuantity,
    int Version);

public sealed record StockCountDto(
    Guid Id,
    Guid WarehouseId,
    string Status,
    string Reason,
    IReadOnlyList<StockCountLineDto> Lines,
    string SourceType,
    Guid SourceId,
    string CorrelationId,
    DateOnly BusinessDate,
    DateTimeOffset OpenedAt,
    DateTimeOffset? PostedAt,
    int Version);

public partial interface IInventoryModule
{
    Task<UomConversionDto> CreateUomConversionAsync(
        IUnitOfWork unitOfWork,
        CreateUomConversionCommand command,
        CancellationToken cancellationToken = default);

    Task<decimal> ConvertQuantityAsync(
        IUnitOfWork unitOfWork,
        Guid fromUnitOfMeasureId,
        Guid toUnitOfMeasureId,
        decimal quantity,
        CancellationToken cancellationToken = default);

    Task<StockLotDto> CreateStockLotAsync(
        IUnitOfWork unitOfWork,
        CreateStockLotCommand command,
        CancellationToken cancellationToken = default);

    Task<StockLotBalanceDto?> GetStockLotBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid lotId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StockLotBalanceDto>> GetExpiringLotsAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        DateOnly expiresOnOrBefore,
        CancellationToken cancellationToken = default);

    Task<ReorderPointDto> SetReorderPointAsync(
        IUnitOfWork unitOfWork,
        SetReorderPointCommand command,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LowStockDto>> GetLowStockAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        CancellationToken cancellationToken = default);

    Task<StockReservationDto> ReserveStockAsync(
        IUnitOfWork unitOfWork,
        ReserveStockCommand command,
        CancellationToken cancellationToken = default);

    Task<StockReservationDto> ReleaseReservationAsync(
        IUnitOfWork unitOfWork,
        ReleaseStockReservationCommand command,
        CancellationToken cancellationToken = default);

    Task<StockReservationDto?> GetStockReservationAsync(
        IUnitOfWork unitOfWork,
        Guid reservationId,
        CancellationToken cancellationToken = default);

    Task<StockTransferDto> TransferStockAsync(
        IUnitOfWork unitOfWork,
        TransferStockCommand command,
        CancellationToken cancellationToken = default);

    Task<StockTransferDto?> GetStockTransferAsync(
        IUnitOfWork unitOfWork,
        Guid transferId,
        CancellationToken cancellationToken = default);

    Task<StockAdjustmentDto> RequestStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        RequestStockAdjustmentCommand command,
        SessionPrincipal requestedBy,
        CancellationToken cancellationToken = default);

    Task<StockAdjustmentDto> DecideStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        DecideStockAdjustmentCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<StockAdjustmentDto> PostStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        PostStockAdjustmentCommand command,
        CancellationToken cancellationToken = default);

    Task<StockAdjustmentDto?> GetStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        Guid adjustmentId,
        CancellationToken cancellationToken = default);

    Task<StockCountDto> OpenStockCountAsync(
        IUnitOfWork unitOfWork,
        OpenStockCountCommand command,
        CancellationToken cancellationToken = default);

    Task<StockCountDto> RecordStockCountLineAsync(
        IUnitOfWork unitOfWork,
        RecordStockCountLineCommand command,
        CancellationToken cancellationToken = default);

    Task<StockCountDto> PostStockCountAsync(
        IUnitOfWork unitOfWork,
        PostStockCountCommand command,
        CancellationToken cancellationToken = default);

    Task<StockCountDto?> GetStockCountAsync(
        IUnitOfWork unitOfWork,
        Guid countId,
        CancellationToken cancellationToken = default);
}
