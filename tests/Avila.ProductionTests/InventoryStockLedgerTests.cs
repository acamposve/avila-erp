using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Exporting;
using Avila.Platform.Idempotency;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class InventoryStockLedgerTests
{
    private static readonly DateOnly DayOne = new(2026, 1, 15);
    private readonly ProductionFixture _fixture;

    public InventoryStockLedgerTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Stock_movements_kardex_valuation_rls_and_outbox_are_consistent()
    {
        var tenantA = Guid.NewGuid();
        var tenantB = Guid.NewGuid();
        var catalogA = await CreateCatalogAsync(tenantA, "A");
        var catalogB = await CreateCatalogAsync(tenantB, "B");

        var first = await ReceiveAsync(
            tenantA,
            catalogA,
            10m,
            10m,
            "VES",
            "purchase",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),
            DayOne);
        var second = await ReceiveAsync(
            tenantA,
            catalogA,
            10m,
            20m,
            "VES",
            "purchase",
            Guid.NewGuid(),
            null,
            Guid.NewGuid().ToString("N"),
            DayOne.AddDays(1));
        var issue = await IssueAsync(
            tenantA,
            catalogA,
            5m,
            "sale",
            Guid.NewGuid(),
            Guid.NewGuid(),
            Guid.NewGuid().ToString("N"),
            DayOne.AddDays(2));

        Assert.Equal(10m, first.BalanceAfter);
        Assert.Equal(10m, first.AverageCostAfter);
        Assert.Equal(100m, first.TotalCost);
        Assert.Equal(20m, second.BalanceAfter);
        Assert.Equal(15m, second.AverageCostAfter);
        Assert.Equal(300m, second.BalanceAfter * second.AverageCostAfter);
        Assert.Equal(-5m, issue.Quantity);
        Assert.Equal(15m, issue.UnitCost);
        Assert.Equal(-75m, issue.TotalCost);
        Assert.Equal(15m, issue.BalanceAfter);

        var balance = await GetBalanceAsync(tenantA, catalogA);
        Assert.NotNull(balance);
        Assert.Equal(15m, balance.Quantity);
        Assert.Equal(0m, balance.Reserved);
        Assert.Equal(15m, balance.AvailableQuantity);
        Assert.Equal(15m, balance.AverageCost);
        Assert.Equal("VES", balance.Currency);

        var fullKardex = await GetKardexAsync(tenantA, catalogA);
        Assert.Equal(3, fullKardex.Lines.Count);
        Assert.Equal(balance.Quantity, fullKardex.Lines.Sum(x => x.Quantity));
        Assert.Equal(balance.Quantity, fullKardex.Lines[^1].BalanceAfter);
        Assert.Equal(
            new[] { 10m, 20m, 15m },
            fullKardex.Lines.Select(x => x.BalanceAfter));

        var openingKardex = await GetKardexAsync(
            tenantA,
            catalogA,
            from: DayOne.AddDays(1));
        Assert.Equal(10m, openingKardex.OpeningQuantity);
        Assert.Equal(10m, openingKardex.OpeningAverageCost);
        Assert.Equal(2, openingKardex.Lines.Count);

        await using (var unit = await BeginAsync(tenantA))
        {
            var export = await new InventoryExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenantA));
            Assert.Equal(2, export.SchemaVersion);
            Assert.Single(export.Records, x => x.Entity == "stock_balance");
            Assert.Equal(3, export.Records.Count(x => x.Entity == "stock_movement"));
        }

        var tenantBBalance = await GetBalanceAsync(tenantB, catalogA);
        Assert.Null(tenantBBalance);
        var tenantBKardex = await GetKardexAsync(tenantB, catalogA);
        Assert.Empty(tenantBKardex.Lines);
        await Assert.ThrowsAsync<DomainException>(() => ReceiveAsync(
            tenantB,
            catalogA,
            1m,
            1m,
            "VES",
            "purchase",
            Guid.NewGuid(),
            null,
            Guid.NewGuid().ToString("N"),
            DayOne));

        var tenantBReceipt = await ReceiveAsync(
            tenantB,
            catalogB,
            4m,
            2m,
            "VES",
            "purchase",
            Guid.NewGuid(),
            null,
            Guid.NewGuid().ToString("N"),
            DayOne);
        Assert.Equal(4m, tenantBReceipt.BalanceAfter);

        Assert.Equal(2L, await ScalarLongAsync(
            "SELECT COUNT(*) FROM platform.rls_policy_registry WHERE table_schema = 'inventory' AND table_name IN ('stock_balances','stock_movements') AND policy_name = 'tenant_isolation'"));
        Assert.Equal(2L, await CountOutboxAsync(tenantA, "inventory.receipt.posted"));
        Assert.Equal(1L, await CountOutboxAsync(tenantA, "inventory.issue.posted"));
        Assert.Equal(1L, await CountOutboxAsync(tenantB, "inventory.receipt.posted"));

        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var update = new NpgsqlCommand(
            "UPDATE inventory.stock_movements SET quantity = quantity WHERE id = @id",
            connection);
        update.Parameters.AddWithValue("id", issue.Id);
        var exception = await Assert.ThrowsAsync<PostgresException>(
            () => update.ExecuteNonQueryAsync());
        Assert.Contains("append-only", exception.MessageText);
    }

    [Fact]
    public async Task Idempotency_key_and_source_retries_do_not_duplicate_movements()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "IDEM");
        var sourceId = Guid.NewGuid();
        var key = Guid.NewGuid().ToString("N");

        var first = await ReceiveAsync(
            tenant,
            catalog,
            10m,
            10m,
            "VES",
            "purchase",
            sourceId,
            null,
            key,
            DayOne);
        var replay = await ReceiveAsync(
            tenant,
            catalog,
            10m,
            10m,
            "VES",
            "purchase",
            sourceId,
            null,
            key,
            DayOne);
        var sameSourceNewKey = await ReceiveAsync(
            tenant,
            catalog,
            10m,
            10m,
            "VES",
            "purchase",
            sourceId,
            null,
            Guid.NewGuid().ToString("N"),
            DayOne);

        Assert.Equal(first.Id, replay.Id);
        Assert.Equal(first.Id, sameSourceNewKey.Id);
        Assert.Equal(1L, await CountMovementsAsync(tenant));
        Assert.Equal(1L, await CountOutboxAsync(tenant, "inventory.receipt.posted"));
        Assert.Equal(2L, await CountIdempotencyAsync(tenant, "inventory.stock.receipt"));

        var conflict = await Assert.ThrowsAsync<IdempotencyConflictException>(() => ReceiveAsync(
            tenant,
            catalog,
            11m,
            10m,
            "VES",
            "purchase",
            sourceId,
            null,
            key,
            DayOne));
        Assert.Equal("IDEMPOTENCY_KEY_REUSED", conflict.Code);

        var sourceConflict = await Assert.ThrowsAsync<DomainException>(() => ReceiveAsync(
            tenant,
            catalog,
            10m,
            99m,
            "VES",
            "purchase",
            sourceId,
            null,
            Guid.NewGuid().ToString("N"),
            DayOne));
        Assert.Equal("INVENTORY_SOURCE_ALREADY_POSTED", sourceConflict.Message);
        Assert.Equal(1L, await CountMovementsAsync(tenant));
    }

    [Fact]
    public async Task Failed_issue_and_rollback_leave_balance_and_ledger_unchanged()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "ROLLBACK");
        await ReceiveAsync(
            tenant,
            catalog,
            5m,
            8m,
            "VES",
            "purchase",
            Guid.NewGuid(),
            null,
            Guid.NewGuid().ToString("N"),
            DayOne);

        await Assert.ThrowsAsync<DomainException>(() => IssueAsync(
            tenant,
            catalog,
            6m,
            "sale",
            Guid.NewGuid(),
            null,
            Guid.NewGuid().ToString("N"),
            DayOne));

        await using (var unit = await BeginAsync(tenant))
        {
            await new InventoryModule().ReceiveStockAsync(
                unit,
                new StockReceiptCommand(
                    catalog.WarehouseId,
                    catalog.ItemId,
                    3m,
                    8m,
                    "VES",
                    "purchase",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "rollback-receipt",
                    DayOne));
            await unit.RollbackAsync();
        }

        var balance = await GetBalanceAsync(tenant, catalog);
        Assert.NotNull(balance);
        Assert.Equal(5m, balance.Quantity);
        Assert.Equal(8m, balance.AverageCost);
        Assert.Equal(1L, await CountMovementsAsync(tenant));
        Assert.Equal(1L, await CountOutboxAsync(tenant, "inventory.receipt.posted"));
        Assert.Equal(0L, await CountOutboxAsync(tenant, "inventory.issue.posted"));
        Assert.Equal(1L, await CountIdempotencyAsync(tenant, "inventory.stock.receipt"));
    }

    [Fact]
    public async Task Concurrent_issues_cannot_oversell()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "CONCURRENT");
        await ReceiveAsync(
            tenant,
            catalog,
            10m,
            4m,
            "VES",
            "purchase",
            Guid.NewGuid(),
            null,
            Guid.NewGuid().ToString("N"),
            DayOne);

        var results = await Task.WhenAll(
            TryIssueAsync(tenant, catalog, 8m),
            TryIssueAsync(tenant, catalog, 8m));

        Assert.Equal(1, results.Count(x => x is null));
        var failure = Assert.Single(results, x => x is not null);
        var domainFailure = Assert.IsType<DomainException>(failure);
        Assert.Equal("INVENTORY_STOCK_INSUFFICIENT", domainFailure.Message);

        var balance = await GetBalanceAsync(tenant, catalog);
        Assert.NotNull(balance);
        Assert.Equal(2m, balance.Quantity);
        Assert.Equal(2L, await CountMovementsAsync(tenant));
        Assert.Equal(1L, await CountOutboxAsync(tenant, "inventory.issue.posted"));
    }

    [Fact]
    public async Task Concurrent_duplicate_source_posts_once()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "SOURCE-CONCURRENT");
        var sourceId = Guid.NewGuid();

        var results = await Task.WhenAll(
            ReceiveAsync(
                tenant,
                catalog,
                1m,
                3m,
                "VES",
                "purchase",
                sourceId,
                null,
                Guid.NewGuid().ToString("N"),
                DayOne),
            ReceiveAsync(
                tenant,
                catalog,
                1m,
                3m,
                "VES",
                "purchase",
                sourceId,
                null,
                Guid.NewGuid().ToString("N"),
                DayOne));

        Assert.Single(results.Select(x => x.Id).Distinct());
        Assert.Equal(1m, (await GetBalanceAsync(tenant, catalog))!.Quantity);
        Assert.Equal(1L, await CountMovementsAsync(tenant));
        Assert.Equal(1L, await CountOutboxAsync(tenant, "inventory.receipt.posted"));
    }

    private async Task<Exception?> TryIssueAsync(Guid tenant, Catalog catalog, decimal quantity)
    {
        try
        {
            await IssueAsync(
                tenant,
                catalog,
                quantity,
                "sale",
                Guid.NewGuid(),
                null,
                Guid.NewGuid().ToString("N"),
                DayOne);
            return null;
        }
        catch (DomainException exception)
        {
            return exception;
        }
    }

    private async Task<Catalog> CreateCatalogAsync(Guid tenant, string prefix)
    {
        await using var unit = await BeginAsync(tenant);
        var module = new InventoryModule();
        var warehouse = await module.CreateWarehouseAsync(
            unit,
            new CreateWarehouseCommand($"WH-{prefix}", $"Warehouse {prefix}"));
        var item = await module.CreateItemAsync(
            unit,
            new CreateItemCommand(
                $"SKU-{prefix}-{Guid.NewGuid():N}",
                $"Item {prefix}",
                10m,
                0m,
                false));
        await unit.CommitAsync();
        return new Catalog(warehouse.Id, item.Id);
    }

    private async Task<StockMovementDto> ReceiveAsync(
        Guid tenant,
        Catalog catalog,
        decimal quantity,
        decimal unitCost,
        string currency,
        string sourceType,
        Guid sourceId,
        Guid? sourceLineId,
        string idempotencyKey,
        DateOnly businessDate)
    {
        await using var unit = await BeginAsync(tenant);
        var movement = await new InventoryModule().ReceiveStockAsync(
            unit,
            new StockReceiptCommand(
                catalog.WarehouseId,
                catalog.ItemId,
                quantity,
                unitCost,
                currency,
                sourceType,
                sourceId,
                sourceLineId,
                idempotencyKey,
                $"corr-{idempotencyKey}",
                businessDate));
        await unit.CommitAsync();
        return movement;
    }

    private async Task<StockMovementDto> IssueAsync(
        Guid tenant,
        Catalog catalog,
        decimal quantity,
        string sourceType,
        Guid sourceId,
        Guid? sourceLineId,
        string idempotencyKey,
        DateOnly businessDate)
    {
        await using var unit = await BeginAsync(tenant);
        var movement = await new InventoryModule().IssueStockAsync(
            unit,
            new StockIssueCommand(
                catalog.WarehouseId,
                catalog.ItemId,
                quantity,
                sourceType,
                sourceId,
                sourceLineId,
                idempotencyKey,
                $"corr-{idempotencyKey}",
                businessDate));
        await unit.CommitAsync();
        return movement;
    }

    private async Task<StockBalanceDto?> GetBalanceAsync(Guid tenant, Catalog catalog)
    {
        await using var unit = await BeginAsync(tenant);
        return await new InventoryModule().GetStockBalanceAsync(
            unit,
            catalog.WarehouseId,
            catalog.ItemId);
    }

    private async Task<KardexDto> GetKardexAsync(
        Guid tenant,
        Catalog catalog,
        DateOnly? from = null,
        DateOnly? to = null)
    {
        await using var unit = await BeginAsync(tenant);
        return await new InventoryModule().GetKardexAsync(
            unit,
            new KardexQuery(catalog.WarehouseId, catalog.ItemId, from, to));
    }

    private Task<IUnitOfWork> BeginAsync(Guid tenant)
        => new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);

    private async Task<long> CountMovementsAsync(Guid tenant)
        => await CountAsync(
            "SELECT COUNT(*) FROM inventory.stock_movements WHERE tenant_id = @tenant",
            tenant);

    private async Task<long> CountOutboxAsync(Guid tenant, string eventType)
        => await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = @event",
            tenant,
            ("event", eventType));

    private async Task<long> CountIdempotencyAsync(Guid tenant, string operation)
        => await CountAsync(
            "SELECT COUNT(*) FROM platform.idempotency_keys WHERE tenant_id = @tenant AND operation = @operation",
            tenant,
            ("operation", operation));

    private async Task<long> CountAsync(
        string sql,
        Guid tenant,
        (string Name, object Value)? extra = null)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        if (extra is not null)
        {
            command.Parameters.AddWithValue(extra.Value.Name, extra.Value.Value);
        }

        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private async Task<long> ScalarLongAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private sealed record Catalog(Guid WarehouseId, Guid ItemId);
}
