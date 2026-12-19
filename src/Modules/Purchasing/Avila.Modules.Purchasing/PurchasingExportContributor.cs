using System.Text.Json;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Purchasing;

public sealed class PurchasingExportContributor : ITenantExportContributor
{
    public string ModuleKey => "purchasing";
    public int Order => 40;
    public int SchemaVersion => 1;

    public async Task<TenantExportSection> ExportAsync(IUnitOfWork unitOfWork, TenantExportContext context, CancellationToken cancellationToken = default)
    {
        await using var db = new PurchasingDbContext(unitOfWork.OptionsFor<PurchasingDbContext>("purchasing"));
        unitOfWork.Enlist(db);
        var records = new List<TenantExportRecord>();

        var suppliers = await db.Suppliers.OrderBy(x => x.Code).ToListAsync(cancellationToken);
        records.AddRange(suppliers.Select(x => new TenantExportRecord("supplier", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.Code, x.Name, x.TaxId, x.Currency, x.PaymentTerms, x.IsActive, x.Version }))));

        var orders = await db.PurchaseOrders.OrderBy(x => x.Number).ToListAsync(cancellationToken);
        records.AddRange(orders.Select(x => new TenantExportRecord("purchase_order", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.CompanyId, x.SupplierId, x.Number, x.Status, x.Currency, x.OrderDate, x.Subtotal, x.TaxTotal, x.Total, x.TaxSnapshotId, x.ApprovalRequestId, x.Version }))));

        var orderLines = await db.PurchaseOrderLines.OrderBy(x => x.PurchaseOrderId).ThenBy(x => x.LineNumber).ToListAsync(cancellationToken);
        records.AddRange(orderLines.Select(x => new TenantExportRecord("purchase_order_line", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.PurchaseOrderId, x.LineNumber, x.ItemId, x.Description, x.Quantity, x.UnitOfMeasureId, x.ConversionFactor, x.UnitCost, x.NetUnitCost, x.DiscountAmount, x.LineTotal, x.CategoryCode, x.ReceivedQuantity, x.ReturnedQuantity }))));

        var receipts = await db.GoodsReceipts.OrderBy(x => x.Number).ToListAsync(cancellationToken);
        records.AddRange(receipts.Select(x => new TenantExportRecord("goods_receipt", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.PurchaseOrderId, x.SupplierId, x.WarehouseId, x.Number, x.Status, x.Currency, x.BusinessDate, x.TotalCost, x.ReceivedBy, x.Version }))));

        var receiptLines = await db.GoodsReceiptLines.OrderBy(x => x.GoodsReceiptId).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        records.AddRange(receiptLines.Select(x => new TenantExportRecord("goods_receipt_line", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.GoodsReceiptId, x.PurchaseOrderLineId, x.ItemId, x.LotId, x.Quantity, x.BaseQuantity, x.UnitOfMeasureId, x.ConversionFactor, x.UnitCost, x.BaseUnitCost, x.TotalCost, x.StockTotalCost, x.ReturnedQuantity }))));

        var returns = await db.PurchaseReturns.OrderBy(x => x.Number).ToListAsync(cancellationToken);
        records.AddRange(returns.Select(x => new TenantExportRecord("purchase_return", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.PurchaseOrderId, x.SupplierId, x.WarehouseId, x.Number, x.Status, x.Currency, x.BusinessDate, x.TotalCost, x.RequestedBy, x.Version }))));

        var returnLines = await db.PurchaseReturnLines.OrderBy(x => x.PurchaseReturnId).ThenBy(x => x.Id).ToListAsync(cancellationToken);
        records.AddRange(returnLines.Select(x => new TenantExportRecord("purchase_return_line", x.Id.ToString("D"), JsonSerializer.SerializeToElement(new { x.PurchaseReturnId, x.GoodsReceiptLineId, x.ItemId, x.LotId, x.Quantity, x.BaseQuantity, x.UnitCost, x.TotalCost }))));

        return new TenantExportSection(ModuleKey, SchemaVersion, records);
    }
}
