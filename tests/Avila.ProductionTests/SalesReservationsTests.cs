using Avila.Modules.Billing;
using Avila.Modules.Billing.Contracts;
using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Modules.Sales;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Exporting;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class SalesReservationsTests
{
    private static readonly DateTimeOffset January = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset February = new(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset OrderDate = new(2026, 2, 2, 0, 0, 0, TimeSpan.Zero);
    private readonly ProductionFixture _fixture;

    public SalesReservationsTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Quote_confirmation_snapshots_tax_reserves_stock_and_replays()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, [5m]);
        var itemId = setup.ItemIds[0];

        var quoteKey = Guid.NewGuid().ToString("N");
        var quoteCommand = QuoteCommand(setup, itemId, 2m, 100m, quoteKey);
        SalesQuoteDto quote;
        await using (var unit = await BeginAsync(tenant))
        {
            quote = await setup.Sales.CreateQuoteAsync(unit, quoteCommand, actor);
            await unit.CommitAsync();
        }

        Assert.Equal("draft", quote.Status);
        Assert.Equal(200m, quote.Subtotal);
        Assert.Equal(32m, quote.TaxTotal);
        Assert.Equal(232m, quote.Total);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Sales.CreateQuoteAsync(unit, quoteCommand, actor);
            Assert.Equal(quote.Id, replay.Id);
            await unit.CommitAsync();
        }

        var orderKey = Guid.NewGuid().ToString("N");
        var orderCommand = new ConfirmSalesOrderCommand(quote.Id, OrderDate, orderKey, "confirm-order");
        SalesOrderDto order;
        await using (var unit = await BeginAsync(tenant))
        {
            order = await setup.Sales.ConfirmOrderAsync(unit, orderCommand, actor);
            await unit.CommitAsync();
        }

        Assert.Equal("confirmed", order.Status);
        Assert.Equal(232m, order.Total);
        Assert.NotNull(order.TaxSnapshotId);
        Assert.NotNull(order.Lines[0].ReservationId);
        await using var snapshotUnit = await BeginAsync(tenant);
        var snapshot = await setup.Billing.GetTaxSnapshotAsync(
            snapshotUnit,
            "sales_order",
            order.Id);
        Assert.NotNull(snapshot);
        Assert.Equal(232m, snapshot!.Total);

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Sales.ConfirmOrderAsync(unit, orderCommand, actor);
            Assert.Equal(order.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var balance = await setup.Inventory.GetStockBalanceAsync(unit, setup.WarehouseId, itemId);
            Assert.Equal(5m, balance!.Quantity);
            Assert.Equal(2m, balance.Reserved);
            var reservation = await setup.Inventory.GetStockReservationAsync(
                unit,
                order.Lines[0].ReservationId!.Value);
            Assert.Equal("active", reservation!.Status);
            var stored = await setup.Sales.GetOrderAsync(unit, order.Id);
            Assert.Equal(order.Id, stored!.Id);
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await setup.Sales.GetOrderAsync(unit, order.Id));
            Assert.Null(await setup.Sales.GetQuoteAsync(unit, quote.Id));
            await Assert.ThrowsAsync<DomainException>(() => setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(
                    quote.Id,
                    OrderDate,
                    Guid.NewGuid().ToString("N"),
                    "cross-tenant-order"),
                Owner(otherTenant)));
        }

        var cancelKey = Guid.NewGuid().ToString("N");
        var cancelCommand = new CancelSalesOrderCommand(order.Id, "Customer request", cancelKey, "cancel-order");
        await using (var unit = await BeginAsync(tenant))
        {
            var cancelled = await setup.Sales.CancelOrderAsync(unit, cancelCommand, actor);
            Assert.Equal("cancelled", cancelled.Status);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Sales.CancelOrderAsync(unit, cancelCommand, actor);
            Assert.Equal("cancelled", replay.Status);
            var balance = await setup.Inventory.GetStockBalanceAsync(unit, setup.WarehouseId, itemId);
            Assert.Equal(0m, balance!.Reserved);
            var reservation = await setup.Inventory.GetStockReservationAsync(
                unit,
                order.Lines[0].ReservationId!.Value);
            Assert.Equal("released", reservation!.Status);
        }

        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM sales.orders WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'sales.order.confirmed'",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'sales.order.cancelled'",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new SalesExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "quote");
            Assert.Contains(export.Records, x => x.Entity == "order");
            Assert.Contains(export.Records, x => x.Entity == "order_reservation");
        }
    }

    [Fact]
    public async Task Confirmation_rolls_back_all_reservations_when_a_later_line_is_short()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, [5m, 0m]);
        var quoteKey = Guid.NewGuid().ToString("N");
        var quoteCommand = new CreateSalesQuoteCommand(
            setup.CompanyId,
            setup.PartyId,
            setup.WarehouseId,
            "VES",
            February,
            [
                QuoteLine(1, setup.ItemIds[0], 3m, 100m),
                QuoteLine(2, setup.ItemIds[1], 1m, 50m)
            ],
            quoteKey,
            "short-line-quote");
        SalesQuoteDto quote;
        await using (var unit = await BeginAsync(tenant))
        {
            quote = await setup.Sales.CreateQuoteAsync(unit, quoteCommand, actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(
                    quote.Id,
                    OrderDate,
                    Guid.NewGuid().ToString("N"),
                    "short-line-confirm"),
                actor));
        }

        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM sales.orders WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM sales.order_reservations WHERE tenant_id = @tenant",
            tenant));
        await using (var unit = await BeginAsync(tenant))
        {
            var first = await setup.Inventory.GetStockBalanceAsync(unit, setup.WarehouseId, setup.ItemIds[0]);
            Assert.Equal(5m, first!.Quantity);
            Assert.Equal(0m, first.Reserved);
            var stored = await setup.Sales.GetQuoteAsync(unit, quote.Id);
            Assert.Equal("draft", stored!.Status);
        }
    }

    [Fact]
    public async Task Concurrent_confirmations_do_not_oversell_stock()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, [3m]);
        var itemId = setup.ItemIds[0];
        var firstQuote = await CreateQuoteAsync(tenant, setup, actor, itemId, 2m, 100m);
        var secondQuote = await CreateQuoteAsync(tenant, setup, actor, itemId, 2m, 100m);

        var results = await Task.WhenAll(
            TryConfirmAsync(tenant, setup, actor, firstQuote.Id, "concurrent-stock-1"),
            TryConfirmAsync(tenant, setup, actor, secondQuote.Id, "concurrent-stock-2"));

        Assert.Single(results, x => x.Dto is not null);
        Assert.Contains(results, x => x.Error == "INVENTORY_STOCK_INSUFFICIENT");
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM sales.orders WHERE tenant_id = @tenant",
            tenant));
        await using (var unit = await BeginAsync(tenant))
        {
            var balance = await setup.Inventory.GetStockBalanceAsync(unit, setup.WarehouseId, itemId);
            Assert.Equal(3m, balance!.Quantity);
            Assert.Equal(2m, balance.Reserved);
        }
    }

    [Fact]
    public async Task Concurrent_confirmations_do_not_exceed_credit_limit()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, [10m]);
        var itemId = setup.ItemIds[0];
        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Sales.SetCreditLimitAsync(
                unit,
                new SetCustomerCreditLimitCommand(
                    setup.CompanyId,
                    setup.PartyId,
                    "VES",
                    232m,
                    Guid.NewGuid().ToString("N"),
                    "set-credit"),
                actor);
            await unit.CommitAsync();
        }

        var firstQuote = await CreateQuoteAsync(tenant, setup, actor, itemId, 1m, 200m);
        var secondQuote = await CreateQuoteAsync(tenant, setup, actor, itemId, 1m, 200m);
        var results = await Task.WhenAll(
            TryConfirmAsync(tenant, setup, actor, firstQuote.Id, "concurrent-credit-1"),
            TryConfirmAsync(tenant, setup, actor, secondQuote.Id, "concurrent-credit-2"));

        Assert.Single(results, x => x.Dto is not null);
        Assert.Contains(results, x => x.Error == "SALES_CREDIT_LIMIT_EXCEEDED");
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM sales.orders WHERE tenant_id = @tenant",
            tenant));
        await using (var unit = await BeginAsync(tenant))
        {
            var balance = await setup.Inventory.GetStockBalanceAsync(unit, setup.WarehouseId, itemId);
            Assert.Equal(1m, balance!.Reserved);
            Assert.Equal(9m, balance.AvailableQuantity);
        }
    }

    private async Task<SalesQuoteDto> CreateQuoteAsync(
        Guid tenant,
        SalesSetup setup,
        SessionPrincipal actor,
        Guid itemId,
        decimal quantity,
        decimal price)
    {
        await using var unit = await BeginAsync(tenant);
        var quote = await setup.Sales.CreateQuoteAsync(
            unit,
            QuoteCommand(setup, itemId, quantity, price, Guid.NewGuid().ToString("N")),
            actor);
        await unit.CommitAsync();
        return quote;
    }

    private async Task<(SalesOrderDto? Dto, string? Error)> TryConfirmAsync(
        Guid tenant,
        SalesSetup setup,
        SessionPrincipal actor,
        Guid quoteId,
        string key)
    {
        try
        {
            await using var unit = await BeginAsync(tenant);
            var dto = await setup.Sales.ConfirmOrderAsync(
                unit,
                new ConfirmSalesOrderCommand(
                    quoteId,
                    OrderDate,
                    Guid.NewGuid().ToString("N"),
                    key),
                actor);
            await unit.CommitAsync();
            return (dto, null);
        }
        catch (DomainException exception)
        {
            return (null, exception.Message);
        }
    }

    private CreateSalesQuoteCommand QuoteCommand(
        SalesSetup setup,
        Guid itemId,
        decimal quantity,
        decimal price,
        string key)
        => new(
            setup.CompanyId,
            setup.PartyId,
            setup.WarehouseId,
            "VES",
            February,
            [QuoteLine(1, itemId, quantity, price)],
            key,
            $"quote-{key}");

    private static IReadOnlyList<Avila.Modules.Billing.Contracts.TaxRuleSelection> Taxes()
        => [new Avila.Modules.Billing.Contracts.TaxRuleSelection("VAT", "VAT")];

    private static SalesQuoteLineInput QuoteLine(int lineNumber, Guid itemId, decimal quantity, decimal price)
        => new(
            lineNumber,
            itemId,
            $"Line {lineNumber}",
            quantity,
            price,
            0m,
            "STANDARD",
            Taxes());

    private async Task<SalesSetup> SetupAsync(Guid tenant, IReadOnlyList<decimal> stockQuantities)
    {
        var inventory = new InventoryModule();
        var billing = new BillingModule();
        var sales = new SalesOperationsModule(inventory, billing);
        var actor = Owner(tenant);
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
                    "sales-tax-setup"),
                actor);
            await unit.CommitAsync();
        }

        Guid uomId;
        Guid warehouseId;
        await using (var unit = await BeginAsync(tenant))
        {
            var uom = await inventory.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
            uomId = uom.Id;
            var warehouse = await inventory.CreateWarehouseAsync(
                unit,
                new CreateWarehouseCommand($"WH-{Guid.NewGuid():N}"[..24], "Sales warehouse"));
            warehouseId = warehouse.Id;
            await unit.CommitAsync();
        }

        var itemIds = new List<Guid>();
        for (var index = 0; index < stockQuantities.Count; index++)
        {
            ItemDto item;
            await using (var unit = await BeginAsync(tenant))
            {
                item = await inventory.CreateItemAsync(
                    unit,
                    new CreateItemCommand(
                        $"SKU-{Guid.NewGuid():N}",
                        $"Item {index}",
                        100m,
                        0.16m,
                        false,
                        "SYNTHETIC",
                        null,
                        uomId));
                await unit.CommitAsync();
            }

            if (stockQuantities[index] > 0m)
            {
                await using var unit = await BeginAsync(tenant);
                await inventory.ReceiveStockAsync(
                    unit,
                    new StockReceiptCommand(
                        warehouseId,
                        item.Id,
                        stockQuantities[index],
                        80m,
                        "VES",
                        "seed",
                        Guid.NewGuid(),
                        null,
                        Guid.NewGuid().ToString("N"),
                        "sales-seed-stock",
                        new DateOnly(2026, 1, 5)),
                    default);
                await unit.CommitAsync();
            }

            itemIds.Add(item.Id);
        }

        return new SalesSetup(
            inventory,
            billing,
            sales,
            warehouseId,
            itemIds,
            Guid.NewGuid(),
            Guid.NewGuid());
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

    private sealed record SalesSetup(
        InventoryModule Inventory,
        BillingModule Billing,
        SalesOperationsModule Sales,
        Guid WarehouseId,
        IReadOnlyList<Guid> ItemIds,
        Guid CompanyId,
        Guid PartyId);
}
