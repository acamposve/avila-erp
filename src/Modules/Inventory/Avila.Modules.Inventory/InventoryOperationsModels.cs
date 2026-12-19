namespace Avila.Modules.Inventory;

public sealed class UomConversion
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid FromUnitOfMeasureId { get; set; }
    public Guid ToUnitOfMeasureId { get; set; }
    public decimal Factor { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StockLot
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ItemId { get; set; }
    public string LotNumber { get; set; } = string.Empty;
    public DateOnly? ExpiresOn { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StockReservation
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ItemId { get; set; }
    public decimal Quantity { get; set; }
    public string Status { get; set; } = "active";
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public Guid SourceLineId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReleasedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class ReorderPoint
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ItemId { get; set; }
    public decimal MinimumQuantity { get; set; }
    public decimal MaximumQuantity { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StockTransfer
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid FromWarehouseId { get; set; }
    public Guid ToWarehouseId { get; set; }
    public string Status { get; set; } = "posted";
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
    public int Version { get; set; } = 1;
}

public sealed class StockTransferLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid TransferId { get; set; }
    public Guid ItemId { get; set; }
    public Guid? LotId { get; set; }
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
    public Guid? SourceLineId { get; set; }
    public decimal FromBalanceAfter { get; set; }
    public decimal ToBalanceAfter { get; set; }
    public decimal ToAverageCostAfter { get; set; }
}

public sealed class StockAdjustment
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ItemId { get; set; }
    public Guid? LotId { get; set; }
    public decimal QuantityDelta { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public string Status { get; set; } = "pending";
    public Guid? ApprovalRequestId { get; set; }
    public Guid RequestedBy { get; set; }
    public Guid? DecidedBy { get; set; }
    public DateTimeOffset? DecidedAt { get; set; }
    public DateTimeOffset? PostedAt { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StockCount
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public string Status { get; set; } = "open";
    public string Reason { get; set; } = string.Empty;
    public string? Currency { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public DateTimeOffset OpenedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? PostedAt { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class StockCountLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CountId { get; set; }
    public Guid ItemId { get; set; }
    public decimal ExpectedQuantity { get; set; }
    public decimal? CountedQuantity { get; set; }
    public decimal? VarianceQuantity { get; set; }
    public int Version { get; set; } = 1;
}
