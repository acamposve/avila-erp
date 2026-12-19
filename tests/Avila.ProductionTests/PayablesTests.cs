using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Purchasing;
using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Identity;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class PayablesTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public PayablesTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Receipt_and_return_events_create_idempotent_open_items()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var purchasing = new PurchasingModule(inventory, billing);
        var payables = new PayablesModule();

        var uom = await CreateUomAsync(tenant, inventory);
        var warehouse = await CreateWarehouseAsync(tenant, inventory);
        var item = await CreateItemAsync(tenant, inventory, uom.Id);
        var lot = await CreateLotAsync(tenant, inventory, item.Id);
        await using (var unit = await BeginAsync(tenant))
        {
            await billing.PublishTaxRuleAsync(
                unit,
                new PublishTaxRuleCommand(
                    "VAT",
                    "VAT",
                    "STANDARD",
                    0.16m,
                    false,
                    "SYNTHETIC-TEST-SOURCE",
                    January,
                    null,
                    Guid.NewGuid().ToString("N"),
                    "payables-tax-setup"),
                actor);
            await unit.CommitAsync();
        }

        SupplierDto supplier;
        await using (var unit = await BeginAsync(tenant))
        {
            supplier = await purchasing.CreateSupplierAsync(
                unit,
                new CreateSupplierCommand(
                    $"SUP-{Guid.NewGuid():N}"[..24],
                    "Payables Supplier",
                    $"J-{Guid.NewGuid():N}"[..14],
                    "VES"));
            await unit.CommitAsync();
        }

        PurchaseOrderDto order;
        await using (var unit = await BeginAsync(tenant))
        {
            order = await purchasing.CreatePurchaseOrderAsync(
                unit,
                new CreatePurchaseOrderCommand(
                    Guid.NewGuid(),
                    supplier.Id,
                    "VES",
                    February,
                    [
                        new PurchaseOrderLineInput(
                            1,
                            item.Id,
                            "Goods",
                            2m,
                            uom.Id,
                            100m,
                            0m,
                            "STANDARD",
                            [new PurchaseTaxSelection("VAT", "VAT")])
                    ],
                    "purchase-order",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "payables-purchase-order"),
                actor);
            await unit.CommitAsync();
        }

        GoodsReceiptDto receipt;
        await using (var unit = await BeginAsync(tenant))
        {
            receipt = await purchasing.PostGoodsReceiptAsync(
                unit,
                new CreateGoodsReceiptCommand(
                    order.Id,
                    warehouse.Id,
                    new DateOnly(2026, 2, 2),
                    [new PurchaseReceiptLineInput(order.Lines[0].Id, 2m, lot.Id)],
                    "receipt",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "payables-receipt"),
                actor);
            await unit.CommitAsync();
        }

        PurchaseReturnDto vendorReturn;
        await using (var unit = await BeginAsync(tenant))
        {
            vendorReturn = await purchasing.PostPurchaseReturnAsync(
                unit,
                new CreatePurchaseReturnCommand(
                    order.Id,
                    warehouse.Id,
                    new DateOnly(2026, 2, 3),
                    [new PurchaseReturnLineInput(receipt.Lines[0].Id, 1m)],
                    "return",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "payables-return"),
                actor);
            await unit.CommitAsync();
        }

        var receiptEvent = await FindOutboxEventAsync(tenant, "purchasing.goods-receipt.posted");
        var returnEvent = await FindOutboxEventAsync(tenant, "purchasing.purchase-return.posted");

        PayableDto receiptPayable;
        await using (var unit = await BeginAsync(tenant))
        {
            receiptPayable = await payables.ConsumeOutboxEventAsync(
                unit,
                new ConsumePayableEventCommand(
                    receiptEvent,
                    Guid.NewGuid().ToString("N"),
                    "consume-receipt"),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal(200m, receiptPayable.OriginalAmount);
        Assert.Equal(200m, receiptPayable.OpenAmount);
        Assert.Equal("goods_receipt", receiptPayable.SourceType);
        Assert.Equal(receipt.Id, receiptPayable.SourceId);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await payables.ConsumeOutboxEventAsync(
                unit,
                new ConsumePayableEventCommand(
                    receiptEvent,
                    Guid.NewGuid().ToString("N"),
                    "consume-receipt-replay"),
                actor);
            Assert.Equal(receiptPayable.Id, replay.Id);
            await unit.CommitAsync();
        }

        PayableDto returnPayable;
        await using (var unit = await BeginAsync(tenant))
        {
            returnPayable = await payables.ConsumeOutboxEventAsync(
                unit,
                new ConsumePayableEventCommand(
                    returnEvent,
                    Guid.NewGuid().ToString("N"),
                    "consume-return"),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal(-100m, returnPayable.OriginalAmount);
        Assert.Equal(-100m, returnPayable.OpenAmount);
        Assert.Equal("purchase_return", returnPayable.SourceType);

        await using (var unit = await BeginAsync(tenant))
        {
            var open = await payables.GetOpenPayablesAsync(unit);
            Assert.Equal(2, open.Count);
            Assert.Equal(100m, open.Sum(x => x.OpenAmount));
            var aging = await payables.GetAgingAsync(
                unit,
                new DateOnly(2026, 3, 1));
            var row = Assert.Single(aging);
            Assert.Equal(100m, row.NetOpen);
            Assert.Equal(100m, row.OpenCredits);
        }

        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM purchasing.payable_event_consumptions WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'payables.payable.opened'",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new PurchasingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "payable");
            Assert.Contains(export.Records, x => x.Entity == "payable_event_consumption");
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => payables.ConsumeOutboxEventAsync(
                unit,
                new ConsumePayableEventCommand(
                    receiptEvent,
                    Guid.NewGuid().ToString("N"),
                    "cross-tenant-consume"),
                Owner(otherTenant)));
        }
    }

    [Fact]
    public async Task Payments_credit_application_overpayment_and_aging_are_reconciled()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var purchasing = new PurchasingModule(new InventoryModule(), new BillingModule());
        var payables = new PayablesModule();
        SupplierDto supplier;
        await using (var unit = await BeginAsync(tenant))
        {
            supplier = await purchasing.CreateSupplierAsync(
                unit,
                new CreateSupplierCommand(
                    $"SUP-{Guid.NewGuid():N}"[..24],
                    "Payment Supplier",
                    $"J-{Guid.NewGuid():N}"[..14],
                    "VES"));
            await unit.CommitAsync();
        }

        PayableDto first;
        PayableDto second;
        PayableDto credit;
        await using (var unit = await BeginAsync(tenant))
        {
            first = await payables.CreateAdjustmentAsync(
                unit,
                Adjustment(tenant, supplier.Id, 100m, new DateOnly(2026, 1, 1), new DateOnly(2026, 2, 15), "debit-one"),
                actor);
            second = await payables.CreateAdjustmentAsync(
                unit,
                Adjustment(tenant, supplier.Id, 50m, new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 15), "debit-two"),
                actor);
            credit = await payables.CreateAdjustmentAsync(
                unit,
                Adjustment(tenant, supplier.Id, -30m, new DateOnly(2026, 1, 1), null, "credit-one"),
                actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var aging = await payables.GetAgingAsync(
                unit,
                new DateOnly(2026, 3, 20));
            var row = Assert.Single(aging);
            Assert.Equal(100m, row.Days31To60);
            Assert.Equal(50m, row.Days1To30);
            Assert.Equal(30m, row.OpenCredits);
            Assert.Equal(120m, row.NetOpen);
        }

        var paymentKey = Guid.NewGuid().ToString("N");
        var paymentSourceId = Guid.NewGuid();
        PayablePaymentDto payment;
        await using (var unit = await BeginAsync(tenant))
        {
            payment = await payables.RegisterPaymentAsync(
                unit,
                PaymentCommand(tenant, supplier.Id, paymentSourceId, paymentKey, 120m, [(first.Id, 100m), (second.Id, 20m)]),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal(120m, payment.Amount);
        Assert.Equal(2, payment.Allocations.Count);
        Assert.Equal("settled", (await GetPayableAsync(payables, tenant, first.Id))!.Status);
        Assert.Equal(30m, (await GetPayableAsync(payables, tenant, second.Id))!.OpenAmount);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await payables.RegisterPaymentAsync(
                unit,
                PaymentCommand(tenant, supplier.Id, paymentSourceId, paymentKey, 120m, [(first.Id, 100m), (second.Id, 20m)]),
                actor);
            Assert.Equal(payment.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => payables.RegisterPaymentAsync(
                unit,
                PaymentCommand(
                    tenant,
                    supplier.Id,
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    40m,
                    [(second.Id, 40m)]),
                actor));
        }

        Assert.Equal(30m, (await GetPayableAsync(payables, tenant, second.Id))!.OpenAmount);
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM purchasing.payable_payments WHERE tenant_id = @tenant",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => payables.RegisterPaymentAsync(
                unit,
                new RegisterPayablePaymentCommand(
                    supplier.Id,
                    "USD",
                    new DateOnly(2026, 3, 20),
                    30m,
                    "FX payment without conversion",
                    [new PayableAllocationInput(second.Id, 30m)],
                    "payment",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "fx-payment"),
                actor));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var applied = await payables.ApplyCreditAsync(
                unit,
                new ApplyPayableCreditCommand(
                    credit.Id,
                    [new PayableCreditAllocationInput(second.Id, 30m)],
                    "credit-application",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "apply-credit"),
                actor);
            Assert.Equal(0m, applied.CreditOpenAmount);
            await unit.CommitAsync();
        }

        Assert.Equal(0m, (await GetPayableAsync(payables, tenant, second.Id))!.OpenAmount);
        Assert.Equal(0m, (await GetPayableAsync(payables, tenant, credit.Id))!.OpenAmount);
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM purchasing.payable_credit_applications WHERE tenant_id = @tenant",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new PurchasingExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "payable_payment");
            Assert.Contains(export.Records, x => x.Entity == "payable_allocation");
            Assert.Contains(export.Records, x => x.Entity == "payable_credit_application");
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Empty(await payables.GetOpenPayablesAsync(unit));
            Assert.Empty(await payables.GetAgingAsync(unit, new DateOnly(2026, 3, 20)));
        }
    }

    private static CreatePayableAdjustmentCommand Adjustment(
        Guid tenant,
        Guid supplierId,
        decimal amount,
        DateOnly documentDate,
        DateOnly? dueDate,
        string source)
        => new(
            supplierId,
            null,
            "VES",
            documentDate,
            dueDate,
            amount,
            source,
            "adjustment",
            Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),
            $"adjustment-{tenant:D}-{source}");

    private static RegisterPayablePaymentCommand PaymentCommand(
        Guid tenant,
        Guid supplierId,
        Guid sourceId,
        string idempotencyKey,
        decimal amount,
        IReadOnlyList<(Guid PayableId, decimal Amount)> allocations)
        => new(
            supplierId,
            "VES",
            new DateOnly(2026, 3, 20),
            amount,
            "Payment reference",
            allocations.Select(x => new PayableAllocationInput(x.PayableId, x.Amount)).ToList(),
            "payment",
            sourceId,
            idempotencyKey,
            $"payment-{tenant:D}");

    private async Task<UnitOfMeasureDto> CreateUomAsync(Guid tenant, InventoryModule inventory)
    {
        await using var unit = await BeginAsync(tenant);
        var dto = await inventory.CreateUnitOfMeasureAsync(
            unit,
            new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
        await unit.CommitAsync();
        return dto;
    }

    private async Task<WarehouseDto> CreateWarehouseAsync(Guid tenant, InventoryModule inventory)
    {
        await using var unit = await BeginAsync(tenant);
        var dto = await inventory.CreateWarehouseAsync(
            unit,
            new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "Payables warehouse"));
        await unit.CommitAsync();
        return dto;
    }

    private async Task<ItemDto> CreateItemAsync(Guid tenant, InventoryModule inventory, Guid uomId)
    {
        await using var unit = await BeginAsync(tenant);
        var item = await inventory.CreateItemAsync(
            unit,
            new CreateItemCommand(
                $"SKU-{Guid.NewGuid():N}",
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

    private async Task<StockLotDto> CreateLotAsync(Guid tenant, InventoryModule inventory, Guid itemId)
    {
        await using var unit = await BeginAsync(tenant);
        var lot = await inventory.CreateStockLotAsync(
            unit,
            new CreateStockLotCommand(itemId, $"LOT-{Guid.NewGuid():N}", new DateOnly(2027, 2, 1)));
        await unit.CommitAsync();
        return lot;
    }

    private async Task<PayableDto?> GetPayableAsync(
        PayablesModule payables,
        Guid tenant,
        Guid payableId)
    {
        await using var unit = await BeginAsync(tenant);
        return await payables.GetPayableAsync(unit, payableId);
    }

    private async Task<Guid> FindOutboxEventAsync(Guid tenant, string eventType)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT id FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = @event ORDER BY occurred_at LIMIT 1",
            connection);
        command.Parameters.AddWithValue("tenant", tenant);
        command.Parameters.AddWithValue("event", eventType);
        return (Guid)(await command.ExecuteScalarAsync()
            ?? throw new InvalidOperationException("Outbox event not found."));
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
}
