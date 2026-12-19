using System.Text.Json;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Inventory;

public sealed class InventoryExportContributor : ITenantExportContributor
{
    public string ModuleKey => "inventory";
    public int Order => 20;
    public int SchemaVersion => 3;

    public async Task<TenantExportSection> ExportAsync(
        IUnitOfWork unitOfWork,
        TenantExportContext context,
        CancellationToken cancellationToken = default)
    {
        await using var db = new InventoryDbContext(
            unitOfWork.OptionsFor<InventoryDbContext>("inventory"));
        unitOfWork.Enlist(db);

        var records = new List<TenantExportRecord>();
        var categories = await db.Categories.OrderBy(x => x.Name).ToListAsync(cancellationToken);
        records.AddRange(categories.Select(x => new TenantExportRecord(
            "category", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new { x.Name, x.ParentCode, x.Version }))));

        var uoms = await db.UnitOfMeasures.OrderBy(x => x.Code).ToListAsync(cancellationToken);
        records.AddRange(uoms.Select(x => new TenantExportRecord(
            "unit_of_measure", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new { x.Code, x.Name, x.Version }))));

        var warehouses = await db.Warehouses.OrderBy(x => x.Code).ToListAsync(cancellationToken);
        records.AddRange(warehouses.Select(x => new TenantExportRecord(
            "warehouse", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new { x.Code, x.Name, x.Address, x.IsActive, x.Version }))));

        var bins = await db.BinLocations.OrderBy(x => x.Code).ToListAsync(cancellationToken);
        records.AddRange(bins.Select(x => new TenantExportRecord(
            "bin_location", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new { x.WarehouseId, x.Code, x.Name, x.Version }))));

        var items = await db.Items.OrderBy(x => x.Sku).ToListAsync(cancellationToken);
        records.AddRange(items.Select(x => new TenantExportRecord(
            "item", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.Sku,
                x.Name,
                unit_price = x.UnitPrice,
                is_service = x.IsService,
                tax_classification_code = x.TaxClassificationCode,
                category_id = x.CategoryId,
                unit_of_measure_id = x.UnitOfMeasureId,
                x.Version
            }))));

        var variants = await db.ItemVariants.OrderBy(x => x.Sku).ToListAsync(cancellationToken);
        records.AddRange(variants.Select(x => new TenantExportRecord(
            "item_variant", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new { x.ItemId, x.Sku, x.Name, x.Version }))));

        var balances = await db.StockBalances
            .OrderBy(x => x.WarehouseId)
            .ThenBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        records.AddRange(balances.Select(x => new TenantExportRecord(
            "stock_balance", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.WarehouseId,
                x.ItemId,
                x.Quantity,
                x.Reserved,
                average_cost = x.AverageCost,
                x.Currency,
                x.AllowNegative,
                x.Version,
                x.UpdatedAt
            }))));

        var movements = await db.StockMovements
            .OrderBy(x => x.WarehouseId)
            .ThenBy(x => x.ItemId)
            .ThenBy(x => x.BusinessDate)
            .ThenBy(x => x.OccurredAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(movements.Select(x => new TenantExportRecord(
            "stock_movement", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.WarehouseId,
                x.ItemId,
                x.MovementType,
                x.Quantity,
                x.UnitCost,
                x.TotalCost,
                x.BalanceAfter,
                x.AverageCostAfter,
                x.Currency,
                x.SourceType,
                x.SourceId,
                source_line_id = x.SourceLineId == Guid.Empty ? (Guid?)null : x.SourceLineId,
                x.CorrelationId,
                x.BusinessDate,
                x.OccurredAt,
                x.LotId
            }))));

        var conversions = await db.UomConversions
            .OrderBy(x => x.FromUnitOfMeasureId)
            .ThenBy(x => x.ToUnitOfMeasureId)
            .ToListAsync(cancellationToken);
        records.AddRange(conversions.Select(x => new TenantExportRecord(
            "uom_conversion", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.FromUnitOfMeasureId,
                x.ToUnitOfMeasureId,
                x.Factor,
                x.Version
            }))));

        var lots = await db.StockLots
            .OrderBy(x => x.ItemId)
            .ThenBy(x => x.LotNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(lots.Select(x => new TenantExportRecord(
            "stock_lot", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.ItemId,
                x.LotNumber,
                x.ExpiresOn,
                x.Version
            }))));

        var reorderPoints = await db.ReorderPoints
            .OrderBy(x => x.WarehouseId)
            .ThenBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        records.AddRange(reorderPoints.Select(x => new TenantExportRecord(
            "reorder_point", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.WarehouseId,
                x.ItemId,
                x.MinimumQuantity,
                x.MaximumQuantity,
                x.Version
            }))));

        var reservations = await db.StockReservations
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(reservations.Select(x => new TenantExportRecord(
            "stock_reservation", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.WarehouseId,
                x.ItemId,
                x.Quantity,
                x.Status,
                x.SourceType,
                x.SourceId,
                source_line_id = x.SourceLineId == Guid.Empty ? (Guid?)null : x.SourceLineId,
                x.CorrelationId,
                x.CreatedAt,
                x.ReleasedAt,
                x.Version
            }))));

        var transfers = await db.StockTransfers
            .OrderBy(x => x.OccurredAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(transfers.Select(x => new TenantExportRecord(
            "stock_transfer", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.FromWarehouseId,
                x.ToWarehouseId,
                x.Status,
                x.SourceType,
                x.SourceId,
                x.CorrelationId,
                x.BusinessDate,
                x.OccurredAt,
                x.Version
            }))));

        var transferLines = await db.StockTransferLines
            .OrderBy(x => x.TransferId)
            .ThenBy(x => x.ItemId)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(transferLines.Select(x => new TenantExportRecord(
            "stock_transfer_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.TransferId,
                x.ItemId,
                x.LotId,
                x.Quantity,
                x.UnitCost,
                x.TotalCost,
                x.SourceLineId,
                x.FromBalanceAfter,
                x.ToBalanceAfter,
                x.ToAverageCostAfter
            }))));

        var adjustments = await db.StockAdjustments
            .OrderBy(x => x.CreatedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(adjustments.Select(x => new TenantExportRecord(
            "stock_adjustment", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.WarehouseId,
                x.ItemId,
                x.LotId,
                x.QuantityDelta,
                x.UnitCost,
                x.TotalCost,
                x.Currency,
                x.Reason,
                x.Status,
                x.ApprovalRequestId,
                x.RequestedBy,
                x.DecidedBy,
                x.DecidedAt,
                x.PostedAt,
                x.SourceType,
                x.SourceId,
                x.CorrelationId,
                x.BusinessDate,
                x.Version
            }))));

        var counts = await db.StockCounts
            .OrderBy(x => x.OpenedAt)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(counts.Select(x => new TenantExportRecord(
            "stock_count", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.WarehouseId,
                x.Status,
                x.Reason,
                x.Currency,
                x.SourceType,
                x.SourceId,
                x.CorrelationId,
                x.BusinessDate,
                x.OpenedAt,
                x.PostedAt,
                x.Version
            }))));

        var countLines = await db.StockCountLines
            .OrderBy(x => x.CountId)
            .ThenBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        records.AddRange(countLines.Select(x => new TenantExportRecord(
            "stock_count_line", x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CountId,
                x.ItemId,
                x.ExpectedQuantity,
                x.CountedQuantity,
                x.VarianceQuantity,
                x.Version
            }))));

        return new TenantExportSection(ModuleKey, SchemaVersion, records);
    }
}
