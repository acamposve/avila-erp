using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Idempotency;
using Avila.Platform.Outbox;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;

namespace Avila.Modules.Inventory;

/// <summary>
/// Inventory stock ledger. The balance row is the aggregate lock
/// (ADR-008): it is locked FOR UPDATE while quantity, average cost and the
/// immutable movement are computed in the caller's transaction.
/// </summary>
internal sealed partial class StockLedgerService
{
    private const string ReceiptOperation = "inventory.stock.receipt";
    private const string IssueOperation = "inventory.stock.issue";

    public async Task<StockMovementDto> ReceiveAsync(
        IUnitOfWork unitOfWork,
        StockReceiptCommand command,
        CancellationToken cancellationToken)
    {
        var normalized = ValidateReceipt(command);
        var operation = ReceiptOperation;
        var requestHash = IdempotencyService.HashRequest(new
        {
            command.WarehouseId,
            command.ItemId,
            command.Quantity,
            command.UnitCost,
            command.Currency,
            command.SourceType,
            command.SourceId,
            command.SourceLineId,
            command.BusinessDate,
            command.LotId
        });
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            operation,
            requestHash,
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockMovementDto>(lease);
        }

        var (movement, wasExisting) = await ApplyAsync(
            unitOfWork,
            normalized,
            cancellationToken);
        await IdempotencyService.CompleteAsync(
            unitOfWork,
            lease,
            movement,
            wasExisting ? 200 : 201,
            cancellationToken);
        return movement;
    }

    public async Task<StockMovementDto> IssueAsync(
        IUnitOfWork unitOfWork,
        StockIssueCommand command,
        CancellationToken cancellationToken)
    {
        var normalized = ValidateIssue(command);
        var operation = IssueOperation;
        var requestHash = IdempotencyService.HashRequest(new
        {
            command.WarehouseId,
            command.ItemId,
            command.Quantity,
            command.SourceType,
            command.SourceId,
            command.SourceLineId,
            command.BusinessDate,
            command.LotId
        });
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            operation,
            requestHash,
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockMovementDto>(lease);
        }

        var (movement, wasExisting) = await ApplyAsync(
            unitOfWork,
            normalized,
            cancellationToken);
        await IdempotencyService.CompleteAsync(
            unitOfWork,
            lease,
            movement,
            wasExisting ? 200 : 201,
            cancellationToken);
        return movement;
    }

    public async Task<StockBalanceDto?> GetBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid warehouseId,
        Guid itemId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var balance = await context.StockBalances
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.WarehouseId == warehouseId
                        && x.ItemId == itemId)
            .Select(x => new StockBalanceDto(
                x.WarehouseId,
                x.ItemId,
                x.Quantity,
                x.Reserved,
                x.Quantity - x.Reserved,
                x.AverageCost,
                x.Currency,
                x.AllowNegative,
                x.Version,
                x.UpdatedAt))
            .SingleOrDefaultAsync(cancellationToken);
        return balance;
    }

    public async Task<KardexDto> GetKardexAsync(
        IUnitOfWork unitOfWork,
        KardexQuery query,
        CancellationToken cancellationToken)
    {
        if (query.WarehouseId == Guid.Empty || query.ItemId == Guid.Empty)
        {
            throw new DomainException("INVENTORY_KARDEX_KEY_REQUIRED");
        }

        if (query.Offset < 0 || query.Limit is < 1 or > 500)
        {
            throw new DomainException("INVENTORY_KARDEX_PAGE_INVALID");
        }

        if (query.From.HasValue && query.To.HasValue && query.To.Value < query.From.Value)
        {
            throw new DomainException("INVENTORY_KARDEX_RANGE_INVALID");
        }

        await using var context = Context(unitOfWork);
        var scoped = context.StockMovements
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.WarehouseId == query.WarehouseId
                        && x.ItemId == query.ItemId);

        decimal openingQuantity = 0m;
        decimal openingAverageCost = 0m;
        if (query.From.HasValue)
        {
            openingQuantity = await scoped
                .Where(x => x.BusinessDate < query.From.Value)
                .SumAsync(x => (decimal?)x.Quantity, cancellationToken) ?? 0m;
            openingAverageCost = await scoped
                .Where(x => x.BusinessDate < query.From.Value)
                .OrderByDescending(x => x.BusinessDate)
                .ThenByDescending(x => x.OccurredAt)
                .ThenByDescending(x => x.Id)
                .Select(x => x.AverageCostAfter)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var from = query.From;
        var to = query.To;
        var lines = await scoped
            .Where(x => (!from.HasValue || x.BusinessDate >= from.Value)
                        && (!to.HasValue || x.BusinessDate <= to.Value))
            .OrderBy(x => x.BusinessDate)
            .ThenBy(x => x.OccurredAt)
            .ThenBy(x => x.Id)
            .Skip(query.Offset)
            .Take(query.Limit)
            .ToListAsync(cancellationToken);

        return new KardexDto(
            query.WarehouseId,
            query.ItemId,
            openingQuantity,
            openingAverageCost,
            lines.Select(ToDto).ToList());
    }

    private static async Task<(StockMovementDto Movement, bool WasExisting)> ApplyAsync(
        IUnitOfWork unitOfWork,
        NormalizedMovement normalized,
        CancellationToken cancellationToken)
    {
        var sourceLineId = normalized.SourceLineId ?? Guid.Empty;
        var sourceKey = string.Join(
            '|',
            unitOfWork.TenantId.ToString("D"),
            normalized.SourceType,
            normalized.SourceId.ToString("D"),
            sourceLineId.ToString("D"),
            normalized.MovementType);

        await using (var sourceLock = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction))
        {
            sourceLock.Parameters.AddWithValue("key", sourceKey);
            await sourceLock.ExecuteScalarAsync(cancellationToken);
        }

        var existing = await FindBySourceAsync(
            unitOfWork,
            normalized,
            sourceLineId,
            cancellationToken);
        if (existing is not null)
        {
            EnsureSourceMatches(existing, normalized);
            return (existing, true);
        }

        await EnsureCatalogAsync(unitOfWork, normalized, cancellationToken);
        await EnsureLotAsync(unitOfWork, normalized, cancellationToken);

        if (normalized.MovementType == "receipt")
        {
            await EnsureBalanceRowAsync(unitOfWork, normalized, cancellationToken);
        }

        var balance = await LockBalanceAsync(unitOfWork, normalized, cancellationToken);
        if (balance is null)
        {
            throw new DomainException("INVENTORY_STOCK_BALANCE_NOT_FOUND");
        }

        if (normalized.MovementType == "receipt"
            && !string.Equals(balance.Currency, normalized.Currency, StringComparison.Ordinal))
        {
            throw new DomainException("INVENTORY_CURRENCY_MISMATCH");
        }

        var quantity = normalized.MovementType == "receipt"
            ? normalized.Quantity
            : -normalized.Quantity;
        decimal newQuantity;
        decimal averageCost;
        decimal unitCost;
        string movementCurrency;

        if (normalized.MovementType == "receipt")
        {
            newQuantity = balance.Quantity + normalized.Quantity;
            unitCost = normalized.UnitCost;
            movementCurrency = normalized.Currency;
            averageCost = StockValuation.WeightedAverage(
                balance.Quantity,
                balance.AverageCost,
                normalized.Quantity,
                normalized.UnitCost);
        }
        else
        {
            var available = balance.Quantity - balance.Reserved;
            if (!balance.AllowNegative && available < normalized.Quantity)
            {
                throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
            }

            newQuantity = balance.Quantity - normalized.Quantity;
            if (!balance.AllowNegative && newQuantity < 0m)
            {
                throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
            }

            if (normalized.LotId.HasValue)
            {
                var lotQuantity = await LotQuantityAsync(
                    unitOfWork,
                    normalized.WarehouseId,
                    normalized.ItemId,
                    normalized.LotId.Value,
                    cancellationToken);
                if (!balance.AllowNegative && lotQuantity < normalized.Quantity)
                {
                    throw new DomainException("INVENTORY_LOT_INSUFFICIENT");
                }
            }

            unitCost = balance.AverageCost;
            averageCost = balance.AverageCost;
            movementCurrency = balance.Currency;
        }

        var totalCost = StockValuation.MovementTotalCost(quantity, unitCost);
        var now = DateTimeOffset.UtcNow;
        var movementId = Guid.NewGuid();

        await using (var update = new NpgsqlCommand(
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
            unitOfWork.Transaction))
        {
            AddNumeric(update, "quantity", newQuantity);
            AddNumeric(update, "average_cost", averageCost);
            update.Parameters.AddWithValue("id", balance.Id);
            update.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
            update.Parameters.AddWithValue("version", balance.Version);
            if (await update.ExecuteNonQueryAsync(cancellationToken) != 1)
            {
                throw new DomainException("INVENTORY_STOCK_CONCURRENCY_CONFLICT");
            }
        }

        await using (var insert = new NpgsqlCommand(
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
            unitOfWork.Transaction))
        {
            insert.Parameters.AddWithValue("id", movementId);
            insert.Parameters.AddWithValue("tenant", unitOfWork.TenantId);
            insert.Parameters.AddWithValue("warehouse", normalized.WarehouseId);
            insert.Parameters.AddWithValue("item", normalized.ItemId);
            insert.Parameters.AddWithValue("movement_type", normalized.MovementType);
            AddNumeric(insert, "quantity", quantity);
            AddNumeric(insert, "unit_cost", unitCost);
            AddNumeric(insert, "total_cost", totalCost);
            AddNumeric(insert, "balance_after", newQuantity);
            AddNumeric(insert, "average_cost_after", averageCost);
            insert.Parameters.AddWithValue("currency", movementCurrency);
            insert.Parameters.AddWithValue("source_type", normalized.SourceType);
            insert.Parameters.AddWithValue("source_id", normalized.SourceId);
            insert.Parameters.AddWithValue("source_line_id", sourceLineId);
            insert.Parameters.AddWithValue("correlation_id", normalized.CorrelationId);
            insert.Parameters.AddWithValue("business_date", normalized.BusinessDate);
            insert.Parameters.AddWithValue("occurred_at", now);
            insert.Parameters.Add(
                new NpgsqlParameter("lot_id", NpgsqlDbType.Uuid)
                {
                    Value = normalized.LotId.HasValue ? (object)normalized.LotId.Value : DBNull.Value
                });
            await insert.ExecuteNonQueryAsync(cancellationToken);
        }

        var movement = new StockMovementDto(
            movementId,
            normalized.WarehouseId,
            normalized.ItemId,
            normalized.MovementType,
            quantity,
            unitCost,
            totalCost,
            movementCurrency,
            newQuantity,
            averageCost,
            normalized.SourceType,
            normalized.SourceId,
            normalized.SourceLineId,
            normalized.CorrelationId,
            normalized.BusinessDate,
            now,
            normalized.LotId);

        var eventType = normalized.MovementType == "receipt"
            ? "inventory.receipt.posted"
            : "inventory.issue.posted";
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            eventType,
            new { movement },
            normalized.CorrelationId,
            cancellationToken);

        return (movement, false);
    }

    private static async Task EnsureCatalogAsync(
        IUnitOfWork unitOfWork,
        NormalizedMovement movement,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var warehouseExists = await context.Warehouses
            .AnyAsync(x => x.TenantId == unitOfWork.TenantId
                           && x.Id == movement.WarehouseId
                           && x.IsActive,
                cancellationToken);
        if (!warehouseExists)
        {
            throw new DomainException("INVENTORY_WAREHOUSE_NOT_FOUND");
        }

        var item = await context.Items
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.Id == movement.ItemId)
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

    private static async Task<StockMovementDto?> FindBySourceAsync(
        IUnitOfWork unitOfWork,
        NormalizedMovement movement,
        Guid sourceLineId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var existing = await context.StockMovements
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == movement.SourceType
                     && x.SourceId == movement.SourceId
                     && x.SourceLineId == sourceLineId
                     && x.MovementType == movement.MovementType,
                cancellationToken);
        return existing is null ? null : ToDto(existing);
    }

    private static void EnsureSourceMatches(
        StockMovementDto existing,
        NormalizedMovement normalized)
    {
        var expectedQuantity = normalized.MovementType == "receipt"
            ? normalized.Quantity
            : -normalized.Quantity;
        if (existing.WarehouseId != normalized.WarehouseId
            || existing.ItemId != normalized.ItemId
            || existing.Quantity != expectedQuantity
            || existing.BusinessDate != normalized.BusinessDate
            || existing.LotId != normalized.LotId
            || (normalized.MovementType == "receipt"
                && (existing.UnitCost != normalized.UnitCost
                    || !string.Equals(existing.Currency, normalized.Currency, StringComparison.Ordinal))))
        {
            throw new DomainException("INVENTORY_SOURCE_ALREADY_POSTED");
        }
    }

    private static async Task EnsureBalanceRowAsync(
        IUnitOfWork unitOfWork,
        NormalizedMovement movement,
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
        insert.Parameters.AddWithValue("warehouse", movement.WarehouseId);
        insert.Parameters.AddWithValue("item", movement.ItemId);
        insert.Parameters.AddWithValue("currency", movement.Currency);
        await insert.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<LockedBalance?> LockBalanceAsync(
        IUnitOfWork unitOfWork,
        NormalizedMovement movement,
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
        select.Parameters.AddWithValue("warehouse", movement.WarehouseId);
        select.Parameters.AddWithValue("item", movement.ItemId);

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

    private static NormalizedMovement ValidateReceipt(StockReceiptCommand command)
    {
        ValidateSource(
            command.WarehouseId,
            command.ItemId,
            command.SourceType,
            command.SourceId,
            command.SourceLineId,
            command.IdempotencyKey,
            command.CorrelationId,
            command.BusinessDate);
        return new NormalizedMovement(
            command.WarehouseId,
            command.ItemId,
            "receipt",
            StockValuation.NormalizeQuantity(command.Quantity),
            StockValuation.NormalizeUnitCost(command.UnitCost),
            StockValuation.NormalizeCurrency(command.Currency),
            command.SourceType.Trim(),
            command.SourceId,
            command.SourceLineId,
            command.CorrelationId.Trim(),
            command.BusinessDate,
            command.LotId);
    }

    private static NormalizedMovement ValidateIssue(StockIssueCommand command)
    {
        ValidateSource(
            command.WarehouseId,
            command.ItemId,
            command.SourceType,
            command.SourceId,
            command.SourceLineId,
            command.IdempotencyKey,
            command.CorrelationId,
            command.BusinessDate);
        return new NormalizedMovement(
            command.WarehouseId,
            command.ItemId,
            "issue",
            StockValuation.NormalizeQuantity(command.Quantity),
            0m,
            string.Empty,
            command.SourceType.Trim(),
            command.SourceId,
            command.SourceLineId,
            command.CorrelationId.Trim(),
            command.BusinessDate,
            command.LotId);
    }

    private static void ValidateSource(
        Guid warehouseId,
        Guid itemId,
        string? sourceType,
        Guid sourceId,
        Guid? sourceLineId,
        string? idempotencyKey,
        string? correlationId,
        DateOnly businessDate)
    {
        if (warehouseId == Guid.Empty || itemId == Guid.Empty || sourceId == Guid.Empty)
        {
            throw new DomainException("INVENTORY_MOVEMENT_KEY_REQUIRED");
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

        if (businessDate == default)
        {
            throw new DomainException("INVENTORY_BUSINESS_DATE_REQUIRED");
        }

        _ = sourceLineId;
    }

    private static void AddNumeric(NpgsqlCommand command, string name, decimal value)
        => command.Parameters.Add(new NpgsqlParameter(name, NpgsqlDbType.Numeric) { Value = value });

    private static StockMovementDto ToDto(StockMovement movement)
        => new(
            movement.Id,
            movement.WarehouseId,
            movement.ItemId,
            movement.MovementType,
            movement.Quantity,
            movement.UnitCost,
            movement.TotalCost,
            movement.Currency,
            movement.BalanceAfter,
            movement.AverageCostAfter,
            movement.SourceType,
            movement.SourceId,
            movement.SourceLineId == Guid.Empty ? null : movement.SourceLineId,
            movement.CorrelationId,
            movement.BusinessDate,
            movement.OccurredAt,
            movement.LotId);

    private static InventoryDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new InventoryDbContext(
            unitOfWork.OptionsFor<InventoryDbContext>("inventory"));
        unitOfWork.Enlist(context);
        return context;
    }

    private sealed record LockedBalance(
        Guid Id,
        decimal Quantity,
        decimal Reserved,
        decimal AverageCost,
        string Currency,
        bool AllowNegative,
        int Version);

    private sealed record NormalizedMovement(
        Guid WarehouseId,
        Guid ItemId,
        string MovementType,
        decimal Quantity,
        decimal UnitCost,
        string Currency,
        string SourceType,
        Guid SourceId,
        Guid? SourceLineId,
        string CorrelationId,
        DateOnly BusinessDate,
        Guid? LotId);
}
