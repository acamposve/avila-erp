using System.Text.Json;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Sales;

public sealed class SalesExportContributor : ITenantExportContributor
{
    public string ModuleKey => "sales";
    public int Order => 30;
    public int SchemaVersion => 1;

    public async Task<TenantExportSection> ExportAsync(
        IUnitOfWork unitOfWork,
        TenantExportContext context,
        CancellationToken cancellationToken = default)
    {
        await using var db = new SalesDbContext(unitOfWork.OptionsFor<SalesDbContext>("sales"));
        unitOfWork.Enlist(db);
        var records = new List<TenantExportRecord>();

        var quotes = await db.Quotes.OrderBy(x => x.Number).ToListAsync(cancellationToken);
        records.AddRange(quotes.Select(x => new TenantExportRecord(
            "quote",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.WarehouseId,
                x.Number,
                x.Status,
                x.Currency,
                x.TaxPoint,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.TaxValidationStatus,
                x.DiscountApprovalRequestId,
                x.Version
            }))));

        var quoteLines = await db.Quotes
            .SelectMany(x => x.Lines)
            .OrderBy(x => x.QuoteId)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(quoteLines.Select(x => new TenantExportRecord(
            "quote_line",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.QuoteId,
                x.LineNumber,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.PriceListId,
                x.DiscountAmount,
                x.CategoryCode,
                x.TaxesJson,
                x.LineTotal,
                x.TaxTotal
            }))));

        var orders = await db.Orders.OrderBy(x => x.Number).ToListAsync(cancellationToken);
        records.AddRange(orders.Select(x => new TenantExportRecord(
            "order",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.QuoteId,
                x.WarehouseId,
                x.Number,
                x.Status,
                x.Currency,
                x.TaxPoint,
                x.Subtotal,
                x.TaxTotal,
                x.Total,
                x.TaxValidationStatus,
                x.TaxSnapshotId,
                x.Version
            }))));

        var orderLines = await db.Orders
            .SelectMany(x => x.Lines)
            .OrderBy(x => x.OrderId)
            .ThenBy(x => x.LineNumber)
            .ToListAsync(cancellationToken);
        records.AddRange(orderLines.Select(x => new TenantExportRecord(
            "order_line",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.OrderId,
                x.LineNumber,
                x.ItemId,
                x.Description,
                x.Quantity,
                x.UnitPrice,
                x.PriceListId,
                x.DiscountAmount,
                x.CategoryCode,
                x.TaxesJson,
                x.LineTotal,
                x.TaxTotal
            }))));

        var creditLimits = await db.CustomerCreditProfiles
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.PartyId)
            .ThenBy(x => x.Currency)
            .ToListAsync(cancellationToken);
        records.AddRange(creditLimits.Select(x => new TenantExportRecord(
            "customer_credit_profile",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.Currency,
                x.CreditLimit,
                x.Version
            }))));

        var reservations = await db.OrderReservations
            .OrderBy(x => x.OrderId)
            .ThenBy(x => x.OrderLineId)
            .ToListAsync(cancellationToken);
        records.AddRange(reservations.Select(x => new TenantExportRecord(
            "order_reservation",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.OrderId,
                x.OrderLineId,
                x.ReservationId,
                x.WarehouseId,
                x.ItemId,
                x.Quantity,
                x.Status,
                x.ReleasedAt
            }))));

        var priceLists = await db.PriceLists
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.Code)
            .ToListAsync(cancellationToken);
        records.AddRange(priceLists.Select(x => new TenantExportRecord(
            "price_list",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.Code,
                x.Name,
                x.Currency,
                x.IsBase,
                x.EffectiveFrom,
                x.EffectiveTo,
                x.Version
            }))));

        var priceListItems = await db.PriceListItems
            .OrderBy(x => x.PriceListId)
            .ThenBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        records.AddRange(priceListItems.Select(x => new TenantExportRecord(
            "price_list_item",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.PriceListId,
                x.ItemId,
                x.UnitPrice
            }))));

        var customerPriceLists = await db.CustomerPriceLists
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.PartyId)
            .ThenBy(x => x.Currency)
            .ToListAsync(cancellationToken);
        records.AddRange(customerPriceLists.Select(x => new TenantExportRecord(
            "customer_price_list",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PartyId,
                x.Currency,
                x.PriceListId,
                x.Version
            }))));

        return new TenantExportSection(ModuleKey, SchemaVersion, records);
    }
}
