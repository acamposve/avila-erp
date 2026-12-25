using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Purchasing;
using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Exporting;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class PurchasingTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly PurchaseDate = new(2026, 2, 1);
    private readonly ProductionFixture _fixture;

    public PurchasingTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Purchase_order_receipt_lot_uom_return_and_hooks_are_consistent()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var requester = Owner(tenant);
        var approver = Owner(tenant);
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var purchasing = new PurchasingModule(inventory, billing);

        var uom = await CreateUomAsync(tenant, "EA");
        var box = await CreateUomAsync(tenant, "BOX");
        var warehouse = await CreateWarehouseAsync(tenant, "WH-PURCHASE");
        var item = await CreateItemAsync(tenant, "SKU-PURCHASE", uom.Id, inventory);
        var lot = await CreateLotAsync(tenant, item.Id, inventory);
        await using (var unit = await BeginAsync(tenant))
        {
            await inventory.CreateUomConversionAsync(
                unit,
                new CreateUomConversionCommand(box.Id, uom.Id, 12m));
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand(
                    "VAT",
                    "VAT",
                    "STANDARD",
                    0.16m,
                    false,
                    "SYNTHETIC-TEST-SOURCE — PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE",
                    January,
                    null,
                    Guid.NewGuid().ToString("N"),
                    "purchase-tax-setup"),
                requester);
            await new ApprovalRuleAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .ConfigureRuleAsync(
                    unit,
                    requester,
                    ApprovalTypes.PurchasingPurchaseOrder,
                    "VES",
                    1m,
                    "purchasing-order-rule",
                    "purchasing-order-rule");
            await unit.CommitAsync();
        }

        SupplierDto supplier;
        await using (var unit = await BeginAsync(tenant))
        {
            supplier = await purchasing.CreateSupplierAsync(
                unit,
                new CreateSupplierCommand(
                    $"SUP-{Guid.NewGuid():N}"[..24],
                    "Supplier",
                    $"J-{Guid.NewGuid():N}"[..14],
                    "VES",
                    "Net 30"));
            await unit.CommitAsync();
        }

        var sourceId = Guid.NewGuid();
        PurchaseOrderDto order;
        await using (var unit = await BeginAsync(tenant))
        {
            order = await purchasing.CreatePurchaseOrderAsync(
                unit,
                OrderCommand(tenant, supplier.Id, warehouse.Id, item.Id, box.Id, sourceId, Guid.NewGuid().ToString("N")),
                requester);
            Assert.Equal("pending_approval", order.Status);
            Assert.Equal(300m, order.Subtotal);
            Assert.Equal(48m, order.TaxTotal);
            Assert.Equal(348m, order.Total);
            Assert.NotNull(order.TaxSnapshotId);
            var line = Assert.Single(order.Lines);
            Assert.Equal(12m, line.ConversionFactor);
            Assert.Equal(100m, line.NetUnitCost);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => purchasing.PostGoodsReceiptAsync(
                unit,
                new CreateGoodsReceiptCommand(
                    order.Id,
                    warehouse.Id,
                    PurchaseDate,
                    [new PurchaseReceiptLineInput(order.Lines[0].Id, 2m, lot.Id)],
                    "grn",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "receipt-before-approval"),
                requester));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var decided = await purchasing.DecidePurchaseOrderAsync(
                unit,
                new DecidePurchaseOrderCommand(
                    order.Id,
                    true,
                    "Approved by second owner",
                    Guid.NewGuid().ToString("N"),
                    "purchase-approval"),
                approver);
            Assert.Equal("approved", decided.Status);
            await unit.CommitAsync();
        }

        var receiptSourceId = Guid.NewGuid();
        var receiptKey = Guid.NewGuid().ToString("N");
        GoodsReceiptDto receipt;
        await using (var unit = await BeginAsync(tenant))
        {
            receipt = await purchasing.PostGoodsReceiptAsync(
                unit,
                new CreateGoodsReceiptCommand(
                    order.Id,
                    warehouse.Id,
                    PurchaseDate,
                    [new PurchaseReceiptLineInput(order.Lines[0].Id, 2m, lot.Id)],
                    "grn",
                    receiptSourceId,
                    receiptKey,
                    "purchase-receipt"),
                requester);
            await unit.CommitAsync();
        }

        var receiptLine = Assert.Single(receipt.Lines);
        Assert.Equal(2m, receiptLine.Quantity);
        Assert.Equal(24m, receiptLine.BaseQuantity);
        Assert.Equal(12m, receiptLine.ConversionFactor);
        Assert.Equal(8.333333m, receiptLine.BaseUnitCost);
        Assert.Equal(200m, receiptLine.TotalCost);
        Assert.Equal(200m, receiptLine.StockTotalCost);
        Assert.Equal(200m, receipt.TotalCost);

        var stock = await GetStockAsync(tenant, warehouse.Id, item.Id);
        Assert.Equal(24m, stock!.Quantity);
        Assert.Equal(8.333333m, stock.AverageCost);
        var lotBalance = await GetLotAsync(tenant, warehouse.Id, lot.Id);
        Assert.Equal(24m, lotBalance!.Quantity);
        var storedOrder = await GetOrderAsync(purchasing, tenant, order.Id);
        Assert.Equal("partially_received", storedOrder!.Status);
        Assert.Equal(2m, storedOrder.Lines[0].ReceivedQuantity);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await purchasing.PostGoodsReceiptAsync(
                unit,
                new CreateGoodsReceiptCommand(
                    order.Id,
                    warehouse.Id,
                    PurchaseDate,
                    [new PurchaseReceiptLineInput(order.Lines[0].Id, 2m, lot.Id)],
                    "grn",
                    receiptSourceId,
                    receiptKey,
                    "purchase-receipt"),
                requester);
            Assert.Equal(receipt.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => purchasing.PostGoodsReceiptAsync(
                unit,
                new CreateGoodsReceiptCommand(
                    order.Id,
                    warehouse.Id,
                    PurchaseDate,
                    [new PurchaseReceiptLineInput(order.Lines[0].Id, 2m, lot.Id)],
                    "grn",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "purchase-over-receipt"),
                requester));
        }

        Assert.Equal(24m, await ScalarDecimalAsync(
            "SELECT quantity FROM inventory.stock_balances WHERE tenant_id = @tenant AND warehouse_id = @warehouse AND item_id = @item",
            tenant,
            warehouse.Id,
            item.Id));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM purchasing.purchase_orders WHERE tenant_id = @tenant",
            tenant));

        var returnSourceId = Guid.NewGuid();
        var returnKey = Guid.NewGuid().ToString("N");
        PurchaseReturnDto returned;
        await using (var unit = await BeginAsync(tenant))
        {
            returned = await purchasing.PostPurchaseReturnAsync(
                unit,
                new CreatePurchaseReturnCommand(
                    order.Id,
                    warehouse.Id,
                    PurchaseDate,
                    [new PurchaseReturnLineInput(receiptLine.Id, 1m)],
                    "purchase-return",
                    returnSourceId,
                    returnKey,
                    "purchase-return"),
                requester);
            await unit.CommitAsync();
        }

        Assert.Equal(100m, returned.TotalCost);
        Assert.Equal(12m, Assert.Single(returned.Lines).BaseQuantity);
        Assert.Equal(12m, await ScalarDecimalAsync(
            "SELECT quantity FROM inventory.stock_balances WHERE tenant_id = @tenant AND warehouse_id = @warehouse AND item_id = @item",
            tenant,
            warehouse.Id,
            item.Id));
        Assert.Equal(12m, (await GetLotAsync(tenant, warehouse.Id, lot.Id))!.Quantity);
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'purchasing.purchase-return.posted'",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'purchasing.goods-receipt.posted'",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new PurchasingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "supplier");
            Assert.Contains(export.Records, x => x.Entity == "purchase_order");
            Assert.Contains(export.Records, x => x.Entity == "goods_receipt");
            Assert.Contains(export.Records, x => x.Entity == "purchase_return");
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            var export = await new PurchasingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(otherTenant));
            Assert.Empty(export.Records);
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => purchasing.PostPurchaseReturnAsync(
                unit,
                new CreatePurchaseReturnCommand(
                    order.Id,
                    warehouse.Id,
                    PurchaseDate,
                    [new PurchaseReturnLineInput(receiptLine.Id, 2m)],
                    "purchase-return",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "purchase-over-return"),
                requester));
        }

        Assert.Equal(12m, await ScalarDecimalAsync(
            "SELECT quantity FROM inventory.stock_balances WHERE tenant_id = @tenant AND warehouse_id = @warehouse AND item_id = @item",
            tenant,
            warehouse.Id,
            item.Id));

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await purchasing.GetPurchaseOrderAsync(unit, order.Id));
        }

        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var update = new NpgsqlCommand(
            "UPDATE purchasing.goods_receipts SET total_cost = total_cost WHERE id = @id",
            connection);
        update.Parameters.AddWithValue("id", receipt.Id);
        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => update.ExecuteNonQueryAsync());
        Assert.Contains("append-only", exception.MessageText);
    }

    private async Task<UnitOfMeasureDto> CreateUomAsync(Guid tenant, string code)
    {
        await using var unit = await BeginAsync(tenant);
        var dto = await new InventoryModule().CreateUnitOfMeasureAsync(
            unit,
            new CreateUnitOfMeasureCommand($"{code}-{Guid.NewGuid():N}"[..16], code));
        await unit.CommitAsync();
        return dto;
    }

    private async Task<WarehouseDto> CreateWarehouseAsync(Guid tenant, string code)
    {
        await using var unit = await BeginAsync(tenant);
        var dto = await new InventoryModule().CreateWarehouseAsync(
            unit,
            new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], code));
        await unit.CommitAsync();
        return dto;
    }

    private async Task<ItemDto> CreateItemAsync(
        Guid tenant,
        string sku,
        Guid uomId,
        InventoryModule inventory)
    {
        await using var unit = await BeginAsync(tenant);
        var item = await inventory.CreateItemAsync(
            unit,
            new CreateItemCommand(
                $"{sku}-{Guid.NewGuid():N}",
                "Purchased item",
                100m,
                0.16m,
                false,
                "SYNTHETIC",
                null,
                uomId));
        await unit.CommitAsync();
        return item;
    }

    private async Task<StockLotDto> CreateLotAsync(
        Guid tenant,
        Guid itemId,
        InventoryModule inventory)
    {
        await using var unit = await BeginAsync(tenant);
        var lot = await inventory.CreateStockLotAsync(
            unit,
            new CreateStockLotCommand(itemId, $"LOT-{Guid.NewGuid():N}", PurchaseDate.AddYears(1)));
        await unit.CommitAsync();
        return lot;
    }

    private static CreatePurchaseOrderCommand OrderCommand(
        Guid tenant,
        Guid supplierId,
        Guid warehouseId,
        Guid itemId,
        Guid boxId,
        Guid sourceId,
        string idempotencyKey)
        => new(
            Guid.NewGuid(),
            supplierId,
            "VES",
            February,
            [
                new PurchaseOrderLineInput(
                    1,
                    itemId,
                    "Purchased item",
                    3m,
                    boxId,
                    100m,
                    0m,
                    "STANDARD",
                    [new PurchaseTaxSelection("VAT", "VAT")])
            ],
            "purchase-order",
            sourceId,
            idempotencyKey,
            $"purchase-order-{tenant:D}");


    private async Task<StockBalanceDto?> GetStockAsync(Guid tenant, Guid warehouseId, Guid itemId)
    {
        await using var unit = await BeginAsync(tenant);
        return await new InventoryModule().GetStockBalanceAsync(unit, warehouseId, itemId);
    }

    private async Task<StockLotBalanceDto?> GetLotAsync(Guid tenant, Guid warehouseId, Guid lotId)
    {
        await using var unit = await BeginAsync(tenant);
        return await new InventoryModule().GetStockLotBalanceAsync(unit, warehouseId, lotId);
    }

    private async Task<PurchaseOrderDto?> GetOrderAsync(
        PurchasingModule module,
        Guid tenant,
        Guid orderId)
    {
        await using var unit = await BeginAsync(tenant);
        return await module.GetPurchaseOrderAsync(unit, orderId);
    }

    private static SessionPrincipal Owner(Guid tenant)
        => new(Guid.NewGuid(), tenant, "owner@example.test", "owner");

    private Task<IUnitOfWork> BeginAsync(Guid tenant)
        => new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);

    private async Task<long> CountAsync(string sql, Guid tenant)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private async Task<decimal> ScalarDecimalAsync(
        string sql,
        Guid tenant,
        Guid warehouse,
        Guid item)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("warehouse", warehouse);
        command.Parameters.AddWithValue("item", item);
        return (decimal)(await command.ExecuteScalarAsync() ?? 0m);
    }
}
