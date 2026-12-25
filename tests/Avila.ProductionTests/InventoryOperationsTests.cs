using Avila.Modules.Inventory;
using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class InventoryOperationsTests
{
    private static readonly DateOnly DayOne = new(2026, 2, 10);
    private readonly ProductionFixture _fixture;

    public InventoryOperationsTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Uom_conversion_and_reorder_detect_low_stock_with_tenant_isolation()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "UOM");

        UomConversionDto conversion;
        await using (var unit = await BeginAsync(tenant))
        {
            var module = new InventoryModule();
            var box = await module.CreateUnitOfMeasureAsync(
                unit,
                new CreateUnitOfMeasureCommand($"BOX-{Guid.NewGuid():N}"[..12], "Box"));
            conversion = await module.CreateUomConversionAsync(
                unit,
                new CreateUomConversionCommand(catalog.UnitOfMeasureId, box.Id, 12m));
            Assert.Equal(12m, conversion.Factor);
            Assert.Equal(24m, await module.ConvertQuantityAsync(
                unit,
                catalog.UnitOfMeasureId,
                box.Id,
                2m));
            Assert.Equal(
                0.166667m,
                await module.ConvertQuantityAsync(unit, box.Id, catalog.UnitOfMeasureId, 2m));
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            var module = new InventoryModule();
            await Assert.ThrowsAsync<DomainException>(() => module.ConvertQuantityAsync(
                unit,
                catalog.UnitOfMeasureId,
                catalog.UnitOfMeasureId == Guid.Empty ? Guid.NewGuid() : Guid.NewGuid(),
                1m));
            await unit.RollbackAsync();
        }

        await ReceiveAsync(tenant, catalog, 10m, 5m, "VES", "opening", DayOne);
        await using (var unit = await BeginAsync(tenant))
        {
            var module = new InventoryModule();
            var point = await module.SetReorderPointAsync(
                unit,
                new SetReorderPointCommand(
                    catalog.WarehouseA,
                    catalog.ItemId,
                    12m,
                    20m));
            Assert.Equal(12m, point.MinimumQuantity);
            Assert.Equal(20m, point.MaximumQuantity);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var low = await new InventoryModule().GetLowStockAsync(unit, catalog.WarehouseA);
            var row = Assert.Single(low);
            Assert.Equal(10m, row.OnHand);
            Assert.Equal(10m, row.SuggestedQuantity);
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var module = new InventoryModule();
            await module.SetReorderPointAsync(
                unit,
                new SetReorderPointCommand(catalog.WarehouseA, catalog.ItemId, 2m, 20m));
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            Assert.Empty(await new InventoryModule().GetLowStockAsync(unit, catalog.WarehouseA));
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Empty(await new InventoryModule().GetLowStockAsync(unit, catalog.WarehouseA));
        }
    }

    [Fact]
    public async Task Transfers_preserve_total_quantity_value_and_idempotency()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "TRANSFER");
        await ReceiveAsync(tenant, catalog, 10m, 10m, "VES", "opening", DayOne);

        var sourceId = Guid.NewGuid();
        StockTransferDto transfer;
        await using (var unit = await BeginAsync(tenant))
        {
            transfer = await new InventoryModule().TransferStockAsync(
                unit,
                TransferCommand(tenant, catalog, 4m, sourceId, Guid.NewGuid().ToString("N")));
            await unit.CommitAsync();
        }

        Assert.Equal("posted", transfer.Status);
        var line = Assert.Single(transfer.Lines);
        Assert.Equal(4m, line.Quantity);
        Assert.Equal(10m, line.UnitCost);
        Assert.Equal(40m, line.TotalCost);

        var source = await GetBalanceAsync(tenant, catalog.WarehouseA, catalog.ItemId);
        var destination = await GetBalanceAsync(tenant, catalog.WarehouseB, catalog.ItemId);
        Assert.Equal(6m, source!.Quantity);
        Assert.Equal(4m, destination!.Quantity);
        Assert.Equal(10m, destination.AverageCost);
        Assert.Equal(100m, (source.Quantity * source.AverageCost) + (destination.Quantity * destination.AverageCost));

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await new InventoryModule().TransferStockAsync(
                unit,
                TransferCommand(tenant, catalog, 4m, sourceId, Guid.Empty.ToString("N")));
            Assert.Equal(transfer.Id, replay.Id);
            await unit.CommitAsync();
        }

        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM inventory.stock_transfers WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(3L, await CountAsync(
            "SELECT COUNT(*) FROM inventory.stock_movements WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'inventory.transfer.completed'",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => new InventoryModule().TransferStockAsync(
                unit,
                TransferCommand(tenant, catalog, 7m, Guid.NewGuid(), Guid.NewGuid().ToString("N"))));
        }

        Assert.Equal(6m, (await GetBalanceAsync(tenant, catalog.WarehouseA, catalog.ItemId))!.Quantity);
        Assert.Equal(4m, (await GetBalanceAsync(tenant, catalog.WarehouseB, catalog.ItemId))!.Quantity);

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await new InventoryModule().GetStockTransferAsync(unit, transfer.Id));
        }
    }

    [Fact]
    public async Task Reservations_lock_available_stock_and_prevent_concurrent_oversell()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "RESERVE");
        await ReceiveAsync(tenant, catalog, 10m, 5m, "VES", "opening", DayOne);

        var results = await Task.WhenAll(
            TryReserveAsync(tenant, catalog, 8m),
            TryReserveAsync(tenant, catalog, 8m));

        Assert.Equal(1, results.Count(x => x.Reservation is not null));
        var failure = Assert.IsType<DomainException>(Assert.Single(results, x => x.Error is not null).Error);
        Assert.Equal("INVENTORY_STOCK_INSUFFICIENT", failure.Message);
        var reservation = Assert.Single(results, x => x.Reservation is not null).Reservation!;
        var balance = await GetBalanceAsync(tenant, catalog.WarehouseA, catalog.ItemId);
        Assert.Equal(10m, balance!.Quantity);
        Assert.Equal(8m, balance.Reserved);
        Assert.Equal(2m, balance.AvailableQuantity);

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => new InventoryModule().IssueStockAsync(
                unit,
                new StockIssueCommand(
                    catalog.WarehouseA,
                    catalog.ItemId,
                    3m,
                    "sale",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "reservation-issue-denied",
                    DayOne)));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var released = await new InventoryModule().ReleaseReservationAsync(
                unit,
                new ReleaseStockReservationCommand(
                    reservation.Id,
                    Guid.NewGuid().ToString("N"),
                    "release-replay"));
            Assert.Equal("released", released.Status);
            await unit.CommitAsync();
        }

        balance = await GetBalanceAsync(tenant, catalog.WarehouseA, catalog.ItemId);
        Assert.Equal(0m, balance!.Reserved);
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM inventory.stock_reservations WHERE tenant_id = @tenant",
            tenant));
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'inventory.reservation.released'",
            tenant));
    }

    [Fact]
    public async Task Adjustments_require_second_person_approval_and_post_once()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "ADJUST");
        await ReceiveAsync(tenant, catalog, 5m, 10m, "VES", "opening", DayOne);
        var requester = new SessionPrincipal(Guid.NewGuid(), tenant, "requester@example.test", "owner");
        var approver = new SessionPrincipal(Guid.NewGuid(), tenant, "approver@example.test", "owner");

        await using (var unit = await BeginAsync(tenant))
        {
            await new ApprovalRuleAdministrationService(
                    new AuthorizationService(),
                    new AuditService())
                .ConfigureRuleAsync(
                    unit,
                    requester,
                    ApprovalTypes.InventoryAdjustment,
                    "VES",
                    1m,
                    "inventory-adjustment-rule",
                    "inventory-adjustment-rule");
            await unit.CommitAsync();
        }

        StockAdjustmentDto adjustment;
        await using (var unit = await BeginAsync(tenant))
        {
            adjustment = await new InventoryModule().RequestStockAdjustmentAsync(
                unit,
                new RequestStockAdjustmentCommand(
                    catalog.WarehouseA,
                    catalog.ItemId,
                    -2m,
                    null,
                    null,
                    null,
                    "Damaged stock",
                    "adjustment",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "adjustment-request",
                    DayOne),
                requester);
            Assert.Equal("pending", adjustment.Status);
            Assert.NotNull(adjustment.ApprovalRequestId);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => new InventoryModule().PostStockAdjustmentAsync(
                unit,
                new PostStockAdjustmentCommand(
                    adjustment.Id,
                    Guid.NewGuid().ToString("N"),
                    "adjustment-post-pending")));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => new InventoryModule().DecideStockAdjustmentAsync(
                unit,
                new DecideStockAdjustmentCommand(
                    adjustment.Id,
                    true,
                    "Self approval",
                    Guid.NewGuid().ToString("N"),
                    "adjustment-self-decide"),
                requester));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var decided = await new InventoryModule().DecideStockAdjustmentAsync(
                unit,
                new DecideStockAdjustmentCommand(
                    adjustment.Id,
                    true,
                    "Approved by second owner",
                    Guid.NewGuid().ToString("N"),
                    "adjustment-decide"),
                approver);
            Assert.Equal("approved", decided.Status);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var posted = await new InventoryModule().PostStockAdjustmentAsync(
                unit,
                new PostStockAdjustmentCommand(
                    adjustment.Id,
                    Guid.NewGuid().ToString("N"),
                    "adjustment-post"));
            Assert.Equal("posted", posted.Status);
            await unit.CommitAsync();
        }

        var balance = await GetBalanceAsync(tenant, catalog.WarehouseA, catalog.ItemId);
        Assert.Equal(3m, balance!.Quantity);
        Assert.Equal(10m, balance.AverageCost);
        Assert.Equal(1L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'inventory.stock.adjusted'",
            tenant));
    }

    [Fact]
    public async Task Counts_reconcile_variances_and_reject_stale_snapshots()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "COUNT");
        await ReceiveAsync(tenant, catalog, 10m, 2m, "VES", "opening", DayOne);

        StockCountDto count;
        await using (var unit = await BeginAsync(tenant))
        {
            count = await new InventoryModule().OpenStockCountAsync(
                unit,
                new OpenStockCountCommand(
                    catalog.WarehouseA,
                    new[] { catalog.ItemId },
                    "Cycle count",
                    "count",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "count-open",
                    DayOne,
                    "VES"));
            Assert.Equal(10m, Assert.Single(count.Lines).ExpectedQuantity);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            count = await new InventoryModule().RecordStockCountLineAsync(
                unit,
                new RecordStockCountLineCommand(
                    count.Id,
                    catalog.ItemId,
                    7m,
                    Guid.NewGuid().ToString("N"),
                    "count-record"));
            Assert.Equal(-3m, Assert.Single(count.Lines).VarianceQuantity);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            count = await new InventoryModule().PostStockCountAsync(
                unit,
                new PostStockCountCommand(
                    count.Id,
                    Guid.NewGuid().ToString("N"),
                    "count-post"));
            Assert.Equal("posted", count.Status);
            await unit.CommitAsync();
        }

        var balance = await GetBalanceAsync(tenant, catalog.WarehouseA, catalog.ItemId);
        Assert.Equal(7m, balance!.Quantity);
        Assert.Equal(2L, await CountAsync(
            "SELECT COUNT(*) FROM inventory.stock_movements WHERE tenant_id = @tenant",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var stale = await new InventoryModule().OpenStockCountAsync(
                unit,
                new OpenStockCountCommand(
                    catalog.WarehouseA,
                    new[] { catalog.ItemId },
                    "Stale count",
                    "count",
                    Guid.NewGuid(),
                    Guid.NewGuid().ToString("N"),
                    "count-stale-open",
                    DayOne.AddDays(1),
                    "VES"));
            await ReceiveAsyncInUnitAsync(unit, tenant, catalog, 2m, 2m, DayOne.AddDays(1));
            var recorded = await new InventoryModule().RecordStockCountLineAsync(
                unit,
                new RecordStockCountLineCommand(
                    stale.Id,
                    catalog.ItemId,
                    7m,
                    Guid.NewGuid().ToString("N"),
                    "count-stale-record"));
            Assert.Equal(0m, Assert.Single(recorded.Lines).VarianceQuantity);
            await Assert.ThrowsAsync<DomainException>(() => new InventoryModule().PostStockCountAsync(
                unit,
                new PostStockCountCommand(
                    stale.Id,
                    Guid.NewGuid().ToString("N"),
                    "count-stale-post")));
        }
    }

    [Fact]
    public async Task Lots_track_quantity_by_warehouse_and_expiry_without_inventing_policy()
    {
        var tenant = Guid.NewGuid();
        var catalog = await CreateCatalogAsync(tenant, "LOT");
        StockLotDto lot;
        await using (var unit = await BeginAsync(tenant))
        {
            lot = await new InventoryModule().CreateStockLotAsync(
                unit,
                new CreateStockLotCommand(catalog.ItemId, "LOT-001", DayOne.AddYears(1)));
            await unit.CommitAsync();
        }

        await ReceiveAsync(tenant, catalog, 10m, 3m, "VES", "lot-receipt", DayOne, lot.Id);
        await using (var unit = await BeginAsync(tenant))
        {
            var lotBalance = await new InventoryModule().GetStockLotBalanceAsync(
                unit,
                catalog.WarehouseA,
                lot.Id);
            Assert.Equal(10m, lotBalance!.Quantity);
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await new InventoryModule().IssueStockAsync(
                unit,
                new StockIssueCommand(
                    catalog.WarehouseA,
                    catalog.ItemId,
                    3m,
                    "sale",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "lot-issue",
                    DayOne,
                    lot.Id));
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var expiring = await new InventoryModule().GetExpiringLotsAsync(
                unit,
                catalog.WarehouseA,
                DayOne.AddYears(2));
            Assert.Equal(7m, Assert.Single(expiring).Quantity);
            await Assert.ThrowsAsync<DomainException>(() => new InventoryModule().IssueStockAsync(
                unit,
                new StockIssueCommand(
                    catalog.WarehouseA,
                    catalog.ItemId,
                    8m,
                    "sale",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "lot-overissue",
                    DayOne,
                    lot.Id)));
        }
    }

    private async Task<ReservationAttempt> TryReserveAsync(
        Guid tenant,
        Catalog catalog,
        decimal quantity)
    {
        try
        {
            await using var unit = await BeginAsync(tenant);
            var reservation = await new InventoryModule().ReserveStockAsync(
                unit,
                new ReserveStockCommand(
                    catalog.WarehouseA,
                    catalog.ItemId,
                    quantity,
                    "sale",
                    Guid.NewGuid(),
                    null,
                    Guid.NewGuid().ToString("N"),
                    "reserve-concurrent"),
                CancellationToken.None);
            await unit.CommitAsync();
            return new ReservationAttempt(reservation, null);
        }
        catch (DomainException exception)
        {
            return new ReservationAttempt(null, exception);
        }
    }

    private static TransferStockCommand TransferCommand(
        Guid tenant,
        Catalog catalog,
        decimal quantity,
        Guid sourceId,
        string idempotencyKey)
        => new(
            catalog.WarehouseA,
            catalog.WarehouseB,
            new[] { new StockTransferLineCommand(catalog.ItemId, quantity) },
            "transfer",
            sourceId,
            idempotencyKey,
            $"transfer-{tenant:D}",
            DayOne);

    private async Task<Catalog> CreateCatalogAsync(Guid tenant, string prefix)
    {
        await using var unit = await BeginAsync(tenant);
        var module = new InventoryModule();
        var uom = await module.CreateUnitOfMeasureAsync(
            unit,
            new CreateUnitOfMeasureCommand($"EA-{Guid.NewGuid():N}"[..12], "Each"));
        var warehouseA = await module.CreateWarehouseAsync(
            unit,
            new CreateWarehouseCommand($"WH-A-{prefix}", $"Warehouse A {prefix}"));
        var warehouseB = await module.CreateWarehouseAsync(
            unit,
            new CreateWarehouseCommand($"WH-B-{prefix}", $"Warehouse B {prefix}"));
        var item = await module.CreateItemAsync(
            unit,
            new CreateItemCommand(
                $"SKU-{prefix}-{Guid.NewGuid():N}",
                $"Item {prefix}",
                10m,
                0m,
                false,
                "SYNTHETIC",
                null,
                uom.Id));
        await unit.CommitAsync();
        return new Catalog(warehouseA.Id, warehouseB.Id, item.Id, uom.Id);
    }

    private async Task<StockMovementDto> ReceiveAsync(
        Guid tenant,
        Catalog catalog,
        decimal quantity,
        decimal unitCost,
        string currency,
        string sourceType,
        DateOnly businessDate,
        Guid? lotId = null)
    {
        await using var unit = await BeginAsync(tenant);
        var movement = await ReceiveAsyncInUnitAsync(
            unit,
            tenant,
            catalog,
            quantity,
            unitCost,
            businessDate,
            currency,
            sourceType,
            lotId);
        await unit.CommitAsync();
        return movement;
    }

    private static async Task<StockMovementDto> ReceiveAsyncInUnitAsync(
        IUnitOfWork unit,
        Guid tenant,
        Catalog catalog,
        decimal quantity,
        decimal unitCost,
        DateOnly businessDate,
        string currency = "VES",
        string sourceType = "opening",
        Guid? lotId = null)
        => await new InventoryModule().ReceiveStockAsync(
            unit,
            new StockReceiptCommand(
                catalog.WarehouseA,
                catalog.ItemId,
                quantity,
                unitCost,
                currency,
                sourceType,
                Guid.NewGuid(),
                null,
                Guid.NewGuid().ToString("N"),
                $"receipt-{tenant:D}",
                businessDate,
                lotId));

    private async Task<StockBalanceDto?> GetBalanceAsync(Guid tenant, Guid warehouseId, Guid itemId)
    {
        await using var unit = await BeginAsync(tenant);
        return await new InventoryModule().GetStockBalanceAsync(unit, warehouseId, itemId);
    }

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

    private sealed record Catalog(
        Guid WarehouseA,
        Guid WarehouseB,
        Guid ItemId,
        Guid UnitOfMeasureId);

    private sealed record ReservationAttempt(
        StockReservationDto? Reservation,
        Exception? Error);
}
