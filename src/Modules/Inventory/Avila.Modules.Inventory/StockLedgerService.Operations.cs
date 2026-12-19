using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Idempotency;
using Avila.Platform.Outbox;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Avila.Modules.Inventory;

internal sealed partial class StockLedgerService
{
    public async Task<UomConversionDto> CreateUomConversionAsync(
        IUnitOfWork unitOfWork,
        CreateUomConversionCommand command,
        CancellationToken cancellationToken)
    {
        if (command.FromUnitOfMeasureId == Guid.Empty
            || command.ToUnitOfMeasureId == Guid.Empty
            || command.FromUnitOfMeasureId == command.ToUnitOfMeasureId)
        {
            throw new DomainException("INVENTORY_UOM_CONVERSION_INVALID");
        }

        var factor = Money.Round(command.Factor, StockValuation.UnitCostScale);
        if (factor <= 0m)
        {
            throw new DomainException("INVENTORY_UOM_CONVERSION_INVALID");
        }

        await using var context = Context(unitOfWork);
        var uoms = await context.UnitOfMeasures
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && (x.Id == command.FromUnitOfMeasureId || x.Id == command.ToUnitOfMeasureId))
            .CountAsync(cancellationToken);
        if (uoms != 2)
        {
            throw new DomainException("INVENTORY_UOM_NOT_FOUND");
        }

        var existing = await context.UomConversions
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.FromUnitOfMeasureId == command.FromUnitOfMeasureId
                     && x.ToUnitOfMeasureId == command.ToUnitOfMeasureId,
                cancellationToken);
        if (existing is not null)
        {
            if (existing.Factor != factor)
            {
                throw new DomainException("INVENTORY_UOM_CONVERSION_CONFLICT");
            }

            return ToDto(existing);
        }

        var conversion = new UomConversion
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            FromUnitOfMeasureId = command.FromUnitOfMeasureId,
            ToUnitOfMeasureId = command.ToUnitOfMeasureId,
            Factor = factor
        };
        context.UomConversions.Add(conversion);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(conversion);
    }

    public async Task<decimal> ConvertQuantityAsync(
        IUnitOfWork unitOfWork,
        Guid fromUnitOfMeasureId,
        Guid toUnitOfMeasureId,
        decimal quantity,
        CancellationToken cancellationToken)
    {
        if (quantity <= 0m)
        {
            throw new DomainException("INVENTORY_CONVERSION_QUANTITY_INVALID");
        }

        if (fromUnitOfMeasureId == toUnitOfMeasureId)
        {
            return Money.Round(quantity, StockValuation.QuantityScale);
        }

        await using var context = Context(unitOfWork);
        var direct = await context.UomConversions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.FromUnitOfMeasureId == fromUnitOfMeasureId
                     && x.ToUnitOfMeasureId == toUnitOfMeasureId,
                cancellationToken);
        if (direct is not null)
        {
            return InventoryOperationsMath.ConvertQuantity(quantity, direct.Factor);
        }

        var reverse = await context.UomConversions
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.FromUnitOfMeasureId == toUnitOfMeasureId
                     && x.ToUnitOfMeasureId == fromUnitOfMeasureId,
                cancellationToken);
        if (reverse is null)
        {
            throw new DomainException("INVENTORY_UOM_CONVERSION_NOT_FOUND");
        }

        return InventoryOperationsMath.ConvertQuantity(quantity, reverse.Factor, reverse: true);
    }

    public async Task<StockLotDto> CreateStockLotAsync(
        IUnitOfWork unitOfWork,
        CreateStockLotCommand command,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.LotNumber) || command.LotNumber.Trim().Length > 64)
        {
            throw new DomainException("INVENTORY_LOT_NUMBER_INVALID");
        }

        var lotNumber = command.LotNumber.Trim();
        await using var context = Context(unitOfWork);
        await EnsureWarehouseAndItemAsync(unitOfWork, Guid.Empty, command.ItemId, cancellationToken);
        var existing = await context.StockLots
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.ItemId == command.ItemId
                     && x.LotNumber == lotNumber,
                cancellationToken);
        if (existing is not null)
        {
            if (existing.ExpiresOn != command.ExpiresOn)
            {
                throw new DomainException("INVENTORY_LOT_CONFLICT");
            }

            return ToDto(existing);
        }

        var lot = new StockLot
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            ItemId = command.ItemId,
            LotNumber = lotNumber,
            ExpiresOn = command.ExpiresOn
        };
        context.StockLots.Add(lot);
        await context.SaveChangesAsync(cancellationToken);
        return ToDto(lot);
    }

    public async Task<StockLotBalanceDto?> GetStockLotBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid lotId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var lot = await context.StockLots
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == lotId,
                cancellationToken);
        if (lot is null)
        {
            return null;
        }

        var quantity = await context.StockMovements
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.WarehouseId == warehouseId
                        && x.ItemId == lot.ItemId
                        && x.LotId == lotId)
            .SumAsync(x => (decimal?)x.Quantity, cancellationToken) ?? 0m;
        return new StockLotBalanceDto(
            lot.Id,
            lot.ItemId,
            lot.LotNumber,
            lot.ExpiresOn,
            quantity);
    }

    public async Task<IReadOnlyList<StockLotBalanceDto>> GetExpiringLotsAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        DateOnly expiresOnOrBefore,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var lots = await context.StockLots
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.ExpiresOn.HasValue
                        && x.ExpiresOn.Value <= expiresOnOrBefore)
            .OrderBy(x => x.ExpiresOn)
            .ThenBy(x => x.LotNumber)
            .ToListAsync(cancellationToken);

        var results = new List<StockLotBalanceDto>();
        foreach (var lot in lots)
        {
            var quantity = await context.StockMovements
                .Where(x => x.TenantId == unitOfWork.TenantId
                            && x.WarehouseId == warehouseId
                            && x.ItemId == lot.ItemId
                            && x.LotId == lot.Id)
                .SumAsync(x => (decimal?)x.Quantity, cancellationToken) ?? 0m;
            if (quantity > 0m)
            {
                results.Add(new StockLotBalanceDto(
                    lot.Id,
                    lot.ItemId,
                    lot.LotNumber,
                    lot.ExpiresOn,
                    quantity));
            }
        }

        return results;
    }

    public async Task<ReorderPointDto> SetReorderPointAsync(
        IUnitOfWork unitOfWork,
        SetReorderPointCommand command,
        CancellationToken cancellationToken)
    {
        var minimum = NormalizeNonNegative(command.MinimumQuantity, "INVENTORY_REORDER_MINIMUM_INVALID");
        var maximum = NormalizeNonNegative(command.MaximumQuantity, "INVENTORY_REORDER_MAXIMUM_INVALID");
        if (maximum < minimum)
        {
            throw new DomainException("INVENTORY_REORDER_MAXIMUM_INVALID");
        }

        await using var context = Context(unitOfWork);
        await EnsureWarehouseAndItemAsync(
            unitOfWork,
            command.WarehouseId,
            command.ItemId,
            cancellationToken);
        var point = await context.ReorderPoints
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.WarehouseId == command.WarehouseId
                     && x.ItemId == command.ItemId,
                cancellationToken);
        if (point is null)
        {
            point = new ReorderPoint
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                WarehouseId = command.WarehouseId,
                ItemId = command.ItemId,
                MinimumQuantity = minimum,
                MaximumQuantity = maximum
            };
            context.ReorderPoints.Add(point);
        }
        else
        {
            point.MinimumQuantity = minimum;
            point.MaximumQuantity = maximum;
            point.Version++;
            point.UpdatedAt = DateTimeOffset.UtcNow;
        }

        await context.SaveChangesAsync(cancellationToken);
        return new ReorderPointDto(
            point.Id,
            point.WarehouseId,
            point.ItemId,
            point.MinimumQuantity,
            point.MaximumQuantity,
            point.Version);
    }

    public async Task<IReadOnlyList<LowStockDto>> GetLowStockAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var points = await context.ReorderPoints
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.WarehouseId == warehouseId)
            .OrderBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        var itemIds = points.Select(x => x.ItemId).ToList();
        var balances = await context.StockBalances
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.WarehouseId == warehouseId
                        && itemIds.Contains(x.ItemId))
            .ToDictionaryAsync(x => x.ItemId, cancellationToken);

        var results = new List<LowStockDto>();
        foreach (var point in points)
        {
            balances.TryGetValue(point.ItemId, out var balance);
            var onHand = balance?.Quantity ?? 0m;
            if (onHand >= point.MinimumQuantity)
            {
                continue;
            }

            results.Add(new LowStockDto(
                point.WarehouseId,
                point.ItemId,
                onHand,
                balance?.Reserved ?? 0m,
                (balance?.Quantity ?? 0m) - (balance?.Reserved ?? 0m),
                point.MinimumQuantity,
                point.MaximumQuantity,
                InventoryOperationsMath.SuggestedReorderQuantity(
                    onHand,
                    point.MinimumQuantity,
                    point.MaximumQuantity)));
        }

        return results;
    }

    public async Task<StockReservationDto> ReserveStockAsync(
        IUnitOfWork unitOfWork,
        ReserveStockCommand command,
        CancellationToken cancellationToken)
    {
        var quantity = StockValuation.NormalizeQuantity(command.Quantity);
        var sourceLineId = command.SourceLineId ?? Guid.Empty;
        ValidateOperationSource(
            command.SourceType,
            command.SourceId,
            command.IdempotencyKey,
            command.CorrelationId);

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.reservation.create",
            IdempotencyService.HashRequest(new
            {
                command.WarehouseId,
                command.ItemId,
                command.Quantity,
                command.SourceType,
                command.SourceId,
                command.SourceLineId
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockReservationDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"reservation|{command.SourceType.Trim()}|{command.SourceId:D}|{sourceLineId:D}",
            cancellationToken);

        await using (var context = Context(unitOfWork))
        {
            var existing = await context.StockReservations
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.SourceType == command.SourceType.Trim()
                         && x.SourceId == command.SourceId
                         && x.SourceLineId == sourceLineId,
                    cancellationToken);
            if (existing is not null)
            {
                var dto = ToDto(existing);
                await IdempotencyService.CompleteAsync(
                    unitOfWork,
                    lease,
                    dto,
                    200,
                    cancellationToken);
                return dto;
            }
        }

        await EnsureWarehouseAndItemAsync(
            unitOfWork,
            command.WarehouseId,
            command.ItemId,
            cancellationToken);
        var balance = await LockBalanceAsync(
            unitOfWork,
            command.WarehouseId,
            command.ItemId,
            cancellationToken);
        if (balance is null
            || (balance.Quantity - balance.Reserved) < quantity)
        {
            throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
        }

        await UpdateReservedAsync(
            unitOfWork,
            balance,
            balance.Reserved + quantity,
            cancellationToken);

        var reservation = new StockReservation
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            WarehouseId = command.WarehouseId,
            ItemId = command.ItemId,
            Quantity = quantity,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            SourceLineId = sourceLineId,
            CorrelationId = command.CorrelationId.Trim()
        };
        await using (var context = Context(unitOfWork))
        {
            context.StockReservations.Add(reservation);
            await context.SaveChangesAsync(cancellationToken);
        }

        var reservationDto = ToDto(reservation);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "inventory.reservation.created",
            new { reservation = reservationDto },
            command.CorrelationId.Trim(),
            cancellationToken);
        await IdempotencyService.CompleteAsync(
            unitOfWork,
            lease,
            reservationDto,
            201,
            cancellationToken);
        return reservationDto;
    }

    public async Task<StockReservationDto> ReleaseReservationAsync(
        IUnitOfWork unitOfWork,
        ReleaseStockReservationCommand command,
        CancellationToken cancellationToken)
    {
        ValidateOperationSource(
            "reservation",
            command.ReservationId,
            command.IdempotencyKey,
            command.CorrelationId);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.reservation.release",
            IdempotencyService.HashRequest(new { command.ReservationId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockReservationDto>(lease);
        }

        StockReservation? reservation;
        await using (var context = Context(unitOfWork))
        {
            reservation = await context.StockReservations
                .FromSqlInterpolated(
                    $"""
                     SELECT *
                     FROM inventory.stock_reservations
                     WHERE id = {command.ReservationId}
                       AND tenant_id = {unitOfWork.TenantId}
                     FOR UPDATE
                     """)
                .SingleOrDefaultAsync(cancellationToken);
        }

        if (reservation is null)
        {
            throw new DomainException("INVENTORY_RESERVATION_NOT_FOUND");
        }

        if (reservation.Status == "released")
        {
            var released = ToDto(reservation);
            await IdempotencyService.CompleteAsync(
                unitOfWork,
                lease,
                released,
                200,
                cancellationToken);
            return released;
        }

        var balance = await LockBalanceAsync(
            unitOfWork,
            reservation.WarehouseId,
            reservation.ItemId,
            cancellationToken);
        if (balance is null || balance.Reserved < reservation.Quantity)
        {
            throw new DomainException("INVENTORY_RESERVATION_BALANCE_INVALID");
        }

        await UpdateReservedAsync(
            unitOfWork,
            balance,
            balance.Reserved - reservation.Quantity,
            cancellationToken);
        reservation.Status = "released";
        reservation.ReleasedAt = DateTimeOffset.UtcNow;
        var originalVersion = reservation.Version;
        reservation.Version++;
        await using (var context = Context(unitOfWork))
        {
            context.StockReservations.Update(reservation);
            context.Entry(reservation).Property(x => x.Version).OriginalValue = originalVersion;
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDto(reservation);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "inventory.reservation.released",
            new { reservation = dto },
            command.CorrelationId.Trim(),
            cancellationToken);
        await IdempotencyService.CompleteAsync(
            unitOfWork,
            lease,
            dto,
            200,
            cancellationToken);
        return dto;
    }

    public async Task<StockReservationDto?> GetStockReservationAsync(
        IUnitOfWork unitOfWork,
        Guid reservationId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var reservation = await context.StockReservations
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == reservationId,
                cancellationToken);
        return reservation is null ? null : ToDto(reservation);
    }

    private static UomConversionDto ToDto(UomConversion conversion)
        => new(
            conversion.Id,
            conversion.FromUnitOfMeasureId,
            conversion.ToUnitOfMeasureId,
            conversion.Factor,
            conversion.Version);

    private static StockLotDto ToDto(StockLot lot)
        => new(lot.Id, lot.ItemId, lot.LotNumber, lot.ExpiresOn, lot.Version);

    private static StockReservationDto ToDto(StockReservation reservation)
        => new(
            reservation.Id,
            reservation.WarehouseId,
            reservation.ItemId,
            reservation.Quantity,
            reservation.Status,
            reservation.SourceType,
            reservation.SourceId,
            reservation.SourceLineId == Guid.Empty ? null : reservation.SourceLineId,
            reservation.CreatedAt,
            reservation.ReleasedAt,
            reservation.Version);

    private static decimal NormalizeNonNegative(decimal value, string error)
    {
        if (value < 0m)
        {
            throw new DomainException(error);
        }

        return Money.Round(value, StockValuation.QuantityScale);
    }

    private static async Task EnsureCatalogAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        CancellationToken cancellationToken)
        => await EnsureWarehouseAndItemAsync(unitOfWork, warehouseId, itemId, cancellationToken);

    private static async Task EnsureWarehouseAndItemAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        if (warehouseId != Guid.Empty)
        {
            await EnsureWarehouseAsync(unitOfWork, warehouseId, cancellationToken);
        }

        await using var context = Context(unitOfWork);
        var item = await context.Items
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.Id == itemId)
            .Select(x => new { x.IsService })
            .SingleOrDefaultAsync(cancellationToken);
        if (item is null)
        {
            throw new DomainException("INVENTORY_ITEM_NOT_FOUND");
        }

        if (item.IsService)
        {
            throw new DomainException("INVENTORY_SERVICE_ITEM");
        }
    }

    private static async Task EnsureWarehouseAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var warehouseExists = await context.Warehouses.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.Id == warehouseId
                 && x.IsActive,
            cancellationToken);
        if (!warehouseExists)
        {
            throw new DomainException("INVENTORY_WAREHOUSE_NOT_FOUND");
        }
    }

    private static async Task EnsureLotAsync(
        IUnitOfWork unitOfWork,
        NormalizedMovement movement,
        CancellationToken cancellationToken)
        => await EnsureLotAsync(unitOfWork, movement.ItemId, movement.LotId, cancellationToken);

    private static async Task EnsureLotAsync(
        IUnitOfWork unitOfWork,
        Guid itemId,
        Guid? lotId,
        CancellationToken cancellationToken)
    {
        if (!lotId.HasValue)
        {
            return;
        }

        await using var context = Context(unitOfWork);
        var valid = await context.StockLots.AnyAsync(
            x => x.TenantId == unitOfWork.TenantId
                 && x.Id == lotId.Value
                 && x.ItemId == itemId,
            cancellationToken);
        if (!valid)
        {
            throw new DomainException("INVENTORY_LOT_NOT_FOUND");
        }
    }

    private static async Task<decimal> LotQuantityAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        Guid lotId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        return await context.StockMovements
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.WarehouseId == warehouseId
                        && x.ItemId == itemId
                        && x.LotId == lotId)
            .SumAsync(x => (decimal?)x.Quantity, cancellationToken) ?? 0m;
    }

    private static async Task<LockedBalance?> LockBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        await using var select = new NpgsqlCommand(
            """
            SELECT id, quantity, reserved, average_cost, currency, allow_negative, version
            FROM inventory.stock_balances
            WHERE tenant_id = @tenant
              AND warehouse_id = @warehouse
              AND item_id = @item
            FOR UPDATE
            """,
            unitOfWork.Connection,
            unitOfWork.Transaction);
        select.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
        select.Parameters.AddWithValue("warehouse", warehouseId);
        select.Parameters.AddWithValue("item", itemId);
        await using var reader = await select.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new LockedBalance(
            reader.GetGuid(0),
            reader.GetDecimal(1),
            reader.GetDecimal(2),
            reader.GetDecimal(3),
            reader.GetString(4),
            reader.GetBoolean(5),
            reader.GetInt32(6));
    }

    private static async Task EnsureBalanceRowAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        string currency,
        CancellationToken cancellationToken)
    {
        await using var insert = new NpgsqlCommand(
            """
            INSERT INTO inventory.stock_balances
                (id, tenant_id, warehouse_id, item_id, quantity, reserved,
                 average_cost, currency, allow_negative, version, updated_at)
            VALUES
                (@id, @tenant, @warehouse, @item, 0, 0, 0, @currency, false, 1, now())
            ON CONFLICT (tenant_id, warehouse_id, item_id) DO NOTHING
            """,
            unitOfWork.Connection,
            unitOfWork.Transaction);
        insert.Parameters.AddWithValue("id", Guid.NewGuid());
        insert.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
        insert.Parameters.AddWithValue("warehouse", warehouseId);
        insert.Parameters.AddWithValue("item", itemId);
        insert.Parameters.AddWithValue("currency", currency);
        await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<LockedBalance> UpdateBalanceAsync(
        IUnitOfWork unitOfWork,
        LockedBalance balance,
        decimal quantity,
        decimal averageCost,
        CancellationToken cancellationToken)
    {
        await using var update = new NpgsqlCommand(
            """
            UPDATE inventory.stock_balances
            SET quantity = @quantity,
                average_cost = @average_cost,
                version = version + 1,
                updated_at = now()
            WHERE id = @id
              AND tenant_id = @tenant
              AND version = @version
            """,
            unitOfWork.Connection,
            unitOfWork.Transaction);
        AddNumeric(update, "quantity", quantity);
        AddNumeric(update, "average_cost", averageCost);
        update.Parameters.AddWithValue("id", balance.Id);
        update.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
        update.Parameters.AddWithValue("version", balance.Version);
        if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            throw new DomainException("INVENTORY_STOCK_CONCURRENCY_CONFLICT");
        }

        return balance with
        {
            Quantity = quantity,
            AverageCost = averageCost,
            Version = balance.Version + 1
        };
    }

    private static async Task UpdateReservedAsync(
        IUnitOfWork unitOfWork,
        LockedBalance balance,
        decimal reserved,
        CancellationToken cancellationToken)
    {
        await using var update = new NpgsqlCommand(
            """
            UPDATE inventory.stock_balances
            SET reserved = @reserved,
                version = version + 1,
                updated_at = now()
            WHERE id = @id
              AND tenant_id = @tenant
              AND version = @version
            """,
            unitOfWork.Connection,
            unitOfWork.Transaction);
        AddNumeric(update, "reserved", reserved);
        update.Parameters.AddWithValue("id", balance.Id);
        update.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
        update.Parameters.AddWithValue("version", balance.Version);
        if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
        {
            throw new DomainException("INVENTORY_STOCK_CONCURRENCY_CONFLICT");
        }
    }

    private static async Task<StockMovementDto> InsertMovementAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        Guid? lotId,
        string movementType,
        decimal quantity,
        decimal unitCost,
        decimal totalCost,
        decimal balanceAfter,
        decimal averageCostAfter,
        string currency,
        string sourceType,
        Guid sourceId,
        Guid sourceLineId,
        string correlationId,
        DateOnly businessDate,
        CancellationToken cancellationToken)
    {
        var id = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        await using var insert = new NpgsqlCommand(
            """
            INSERT INTO inventory.stock_movements
                (id, tenant_id, warehouse_id, item_id, movement_type, quantity,
                 unit_cost, total_cost, balance_after, average_cost_after, currency,
                 source_type, source_id, source_line_id, correlation_id,
                 business_date, occurred_at, lot_id)
            VALUES
                (@id, @tenant, @warehouse, @item, @movement_type, @quantity,
                 @unit_cost, @total_cost, @balance_after, @average_cost_after, @currency,
                 @source_type, @source_id, @source_line_id, @correlation_id,
                 @business_date, @occurred_at, @lot_id)
            """,
            unitOfWork.Connection,
            unitOfWork.Transaction);
        insert.Parameters.AddWithValue("id", id);
        insert.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
        insert.Parameters.AddWithValue("warehouse", warehouseId);
        insert.Parameters.AddWithValue("item", itemId);
        insert.Parameters.AddWithValue("movement_type", movementType);
        AddNumeric(insert, "quantity", quantity);
        AddNumeric(insert, "unit_cost", unitCost);
        AddNumeric(insert, "total_cost", totalCost);
        AddNumeric(insert, "balance_after", balanceAfter);
        AddNumeric(insert, "average_cost_after", averageCostAfter);
        insert.Parameters.AddWithValue("currency", currency);
        insert.Parameters.AddWithValue("source_type", sourceType);
        insert.Parameters.AddWithValue("source_id", sourceId);
        insert.Parameters.AddWithValue("source_line_id", sourceLineId);
        insert.Parameters.AddWithValue("correlation_id", correlationId);
        insert.Parameters.AddWithValue("business_date", businessDate);
        insert.Parameters.AddWithValue("occurred_at", occurredAt);
        insert.Parameters.Add(
            new NpgsqlParameter("lot_id", NpgsqlDbType.Uuid)
            {
                Value = lotId.HasValue ? (object)lotId.Value : DBNull.Value
            });
        await insert.ExecuteNonQueryAsync(cancellationToken);
        return new StockMovementDto(
            id,
            warehouseId,
            itemId,
            movementType,
            quantity,
            unitCost,
            totalCost,
            currency,
            balanceAfter,
            averageCostAfter,
            sourceType,
            sourceId,
            sourceLineId == Guid.Empty ? null : sourceLineId,
            correlationId,
            businessDate,
            occurredAt,
            lotId);
    }

    private static async Task LockSourceAsync(
        IUnitOfWork unitOfWork,
        string key,
        CancellationToken cancellationToken)
    {
        await using var sourceLock = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction);
        sourceLock.Parameters.AddWithValue(
            "key",
            $"{unitOfWork.TenantId:D}|{key}");
        await sourceLock.ExecuteScalarAsync(cancellationToken);
    }

    private static void ValidateOperationSource(
        string? sourceType,
        Guid sourceId,
        string? idempotencyKey,
        string? correlationId)
    {
        if (sourceId == Guid.Empty)
        {
            throw new DomainException("INVENTORY_SOURCE_ID_REQUIRED");
        }

        if (string.IsNullOrWhiteSpace(sourceType) || sourceType.Trim().Length > 64)
        {
            throw new DomainException("INVENTORY_SOURCE_TYPE_INVALID");
        }

        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw new DomainException("INVENTORY_IDEMPOTENCY_KEY_REQUIRED");
        }

        if (string.IsNullOrWhiteSpace(correlationId) || correlationId.Trim().Length > 120)
        {
            throw new DomainException("INVENTORY_CORRELATION_ID_INVALID");
        }
    }
}
