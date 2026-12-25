using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Approvals;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Outbox;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Inventory;

internal sealed partial class StockLedgerService
{
    private const string AdjustmentApprovalType = ApprovalTypes.InventoryAdjustment;

    public async Task<StockTransferDto> TransferStockAsync(
        IUnitOfWork unitOfWork,
        TransferStockCommand command,
        CancellationToken cancellationToken)
    {
        if (command.FromWarehouseId == Guid.Empty
            || command.ToWarehouseId == Guid.Empty
            || command.FromWarehouseId == command.ToWarehouseId)
        {
            throw new DomainException("INVENTORY_TRANSFER_WAREHOUSE_INVALID");
        }

        if (command.Lines is null || command.Lines.Count == 0 || command.Lines.Count > 200)
        {
            throw new DomainException("INVENTORY_TRANSFER_LINES_INVALID");
        }

        ValidateOperationSource(
            command.SourceType,
            command.SourceId,
            command.IdempotencyKey,
            command.CorrelationId);
        if (command.BusinessDate == default)
        {
            throw new DomainException("INVENTORY_BUSINESS_DATE_REQUIRED");
        }

        var lines = command.Lines
            .Select((line, index) => new NormalizedTransferLine(
                Guid.NewGuid(),
                line.ItemId,
                NormalizePositive(line.Quantity, "INVENTORY_TRANSFER_QUANTITY_INVALID"),
                line.LotId,
                line.SourceLineId,
                index))
            .ToList();
        if (lines.Any(x => x.ItemId == Guid.Empty)
            || lines.Select(x => (x.ItemId, x.LotId)).Distinct().Count() != lines.Count)
        {
            throw new DomainException("INVENTORY_TRANSFER_LINES_INVALID");
        }

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.transfer",
            IdempotencyService.HashRequest(new
            {
                command.FromWarehouseId,
                command.ToWarehouseId,
                command.Lines,
                command.SourceType,
                command.SourceId,
                command.BusinessDate
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockTransferDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"transfer|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindTransferBySourceAsync(unitOfWork, command, cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(
                unitOfWork,
                lease,
                existing,
                200,
                cancellationToken);
            return existing;
        }

        foreach (var line in lines)
        {
            await EnsureWarehouseAndItemAsync(
                unitOfWork,
                command.FromWarehouseId,
                line.ItemId,
                cancellationToken);
            await EnsureWarehouseAndItemAsync(
                unitOfWork,
                command.ToWarehouseId,
                line.ItemId,
                cancellationToken);
            await EnsureLotAsync(unitOfWork, line.ItemId, line.LotId, cancellationToken);
        }

        await using (var context = Context(unitOfWork))
        {
            var itemIds = lines.Select(x => x.ItemId).Distinct().ToList();
            var sourceBalances = await context.StockBalances
                .AsNoTracking()
                .Where(x => x.TenantId == unitOfWork.TenantId
                            && x.WarehouseId == command.FromWarehouseId
                            && itemIds.Contains(x.ItemId))
                .ToDictionaryAsync(x => x.ItemId, cancellationToken);
            foreach (var line in lines)
            {
                if (!sourceBalances.TryGetValue(line.ItemId, out var source))
                {
                    throw new DomainException("INVENTORY_STOCK_BALANCE_NOT_FOUND");
                }

                await EnsureBalanceRowAsync(
                    unitOfWork,
                    command.ToWarehouseId,
                    line.ItemId,
                    source.Currency,
                    cancellationToken);
            }
        }

        var keys = lines
            .SelectMany(line => new[]
            {
                (WarehouseId: command.FromWarehouseId, line.ItemId),
                (WarehouseId: command.ToWarehouseId, line.ItemId)
            })
            .Distinct()
            .OrderBy(x => x.WarehouseId)
            .ThenBy(x => x.ItemId)
            .ToList();
        var locked = new Dictionary<(Guid WarehouseId, Guid ItemId), LockedBalance>();
        foreach (var key in keys)
        {
            var balance = await LockBalanceAsync(
                unitOfWork,
                key.WarehouseId,
                key.ItemId,
                cancellationToken);
            if (balance is null)
            {
                throw new DomainException("INVENTORY_STOCK_BALANCE_NOT_FOUND");
            }

            locked[key] = balance;
        }

        var transferId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        var resultLines = new List<StockTransferLineDto>();
        foreach (var line in lines)
        {
            var fromKey = (command.FromWarehouseId, line.ItemId);
            var toKey = (command.ToWarehouseId, line.ItemId);
            var from = locked[fromKey];
            var to = locked[toKey];
            if (!string.Equals(from.Currency, to.Currency, StringComparison.Ordinal))
            {
                throw new DomainException("INVENTORY_CURRENCY_MISMATCH");
            }

            if (!from.AllowNegative && (from.Quantity - from.Reserved) < line.Quantity)
            {
                throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
            }

            if (line.LotId.HasValue)
            {
                var lotQuantity = await LotQuantityAsync(
                    unitOfWork,
                    command.FromWarehouseId,
                    line.ItemId,
                    line.LotId.Value,
                    cancellationToken);
                if (!from.AllowNegative && lotQuantity < line.Quantity)
                {
                    throw new DomainException("INVENTORY_LOT_INSUFFICIENT");
                }
            }

            var newFromQuantity = from.Quantity - line.Quantity;
            if (!from.AllowNegative && newFromQuantity < 0m)
            {
                throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
            }

            var unitCost = from.AverageCost;
            var totalCost = StockValuation.MovementTotalCost(line.Quantity, unitCost);
            var newToQuantity = to.Quantity + line.Quantity;
            var newToAverage = StockValuation.WeightedAverage(
                to.Quantity,
                to.AverageCost,
                line.Quantity,
                unitCost);

            locked[fromKey] = await UpdateBalanceAsync(
                unitOfWork,
                from,
                newFromQuantity,
                from.AverageCost,
                cancellationToken);
            locked[toKey] = await UpdateBalanceAsync(
                unitOfWork,
                to,
                newToQuantity,
                newToAverage,
                cancellationToken);

            await InsertMovementAsync(
                unitOfWork,
                command.FromWarehouseId,
                line.ItemId,
                line.LotId,
                "transfer_out",
                -line.Quantity,
                unitCost,
                -totalCost,
                newFromQuantity,
                from.AverageCost,
                from.Currency,
                "transfer",
                transferId,
                line.Id,
                command.CorrelationId.Trim(),
                command.BusinessDate,
                cancellationToken);
            await InsertMovementAsync(
                unitOfWork,
                command.ToWarehouseId,
                line.ItemId,
                line.LotId,
                "transfer_in",
                line.Quantity,
                unitCost,
                totalCost,
                newToQuantity,
                newToAverage,
                to.Currency,
                "transfer",
                transferId,
                line.Id,
                command.CorrelationId.Trim(),
                command.BusinessDate,
                cancellationToken);

            resultLines.Add(new StockTransferLineDto(
                line.Id,
                line.ItemId,
                line.LotId,
                line.Quantity,
                unitCost,
                totalCost,
                line.SourceLineId,
                newFromQuantity,
                newToQuantity,
                newToAverage));
        }

        var transfer = new StockTransfer
        {
            Id = transferId,
            TenantId = unitOfWork.TenantId,
            FromWarehouseId = command.FromWarehouseId,
            ToWarehouseId = command.ToWarehouseId,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CorrelationId = command.CorrelationId.Trim(),
            BusinessDate = command.BusinessDate,
            OccurredAt = occurredAt
        };
        await using (var context = Context(unitOfWork))
        {
            context.StockTransfers.Add(transfer);
            context.StockTransferLines.AddRange(lines.Select(line => new StockTransferLine
            {
                Id = line.Id,
                TenantId = unitOfWork.TenantId,
                TransferId = transferId,
                ItemId = line.ItemId,
                LotId = line.LotId,
                Quantity = line.Quantity,
                UnitCost = resultLines.Single(x => x.Id == line.Id).UnitCost,
                TotalCost = resultLines.Single(x => x.Id == line.Id).TotalCost,
                SourceLineId = line.SourceLineId,
                FromBalanceAfter = resultLines.Single(x => x.Id == line.Id).FromBalanceAfter,
                ToBalanceAfter = resultLines.Single(x => x.Id == line.Id).ToBalanceAfter,
                ToAverageCostAfter = resultLines.Single(x => x.Id == line.Id).ToAverageCostAfter
            }));
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDto(transfer, resultLines);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "inventory.transfer.completed",
            new { transfer = dto },
            command.CorrelationId.Trim(),
            cancellationToken);
        await IdempotencyService.CompleteAsync(
            unitOfWork,
            lease,
            dto,
            201,
            cancellationToken);
        return dto;
    }

    public async Task<StockTransferDto?> GetStockTransferAsync(
        IUnitOfWork unitOfWork,
        Guid transferId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var transfer = await context.StockTransfers
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == transferId,
                cancellationToken);
        if (transfer is null)
        {
            return null;
        }

        var lines = await context.StockTransferLines
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.TransferId == transferId)
            .ToListAsync(cancellationToken);
        return ToDto(
            transfer,
            lines.Select(x => new StockTransferLineDto(
                x.Id,
                x.ItemId,
                x.LotId,
                x.Quantity,
                x.UnitCost,
                x.TotalCost,
                x.SourceLineId,
                x.FromBalanceAfter,
                x.ToBalanceAfter,
                x.ToAverageCostAfter)).ToList());
    }

    public async Task<StockAdjustmentDto> RequestStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        RequestStockAdjustmentCommand command,
        SessionPrincipal requestedBy,
        CancellationToken cancellationToken)
    {
        if (command.QuantityDelta == 0m)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_QUANTITY_INVALID");
        }

        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_REASON_REQUIRED");
        }

        ValidateOperationSource(
            command.SourceType,
            command.SourceId,
            command.IdempotencyKey,
            command.CorrelationId);
        if (command.BusinessDate == default)
        {
            throw new DomainException("INVENTORY_BUSINESS_DATE_REQUIRED");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            requestedBy,
            Permissions.InventoryStockAdjust,
            AccessScopeRef.Warehouse(command.WarehouseId),
            command.CorrelationId,
            cancellationToken);

        var quantityDelta = Money.Round(command.QuantityDelta, StockValuation.QuantityScale);
        if (quantityDelta == 0m)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_QUANTITY_INVALID");
        }

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.adjustment.request",
            IdempotencyService.HashRequest(new
            {
                command.WarehouseId,
                command.ItemId,
                command.QuantityDelta,
                command.UnitCost,
                command.Currency,
                command.LotId,
                command.Reason,
                command.SourceType,
                command.SourceId,
                command.BusinessDate
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockAdjustmentDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"adjustment|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindAdjustmentBySourceAsync(unitOfWork, command, cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        await EnsureWarehouseAndItemAsync(
            unitOfWork,
            command.WarehouseId,
            command.ItemId,
            cancellationToken);
        await EnsureLotAsync(unitOfWork, command.ItemId, command.LotId, cancellationToken);

        decimal unitCost;
        string currency;
        if (quantityDelta > 0m)
        {
            if (!command.UnitCost.HasValue || string.IsNullOrWhiteSpace(command.Currency))
            {
                throw new DomainException("INVENTORY_ADJUSTMENT_COST_REQUIRED");
            }

            unitCost = StockValuation.NormalizeUnitCost(command.UnitCost.Value);
            currency = StockValuation.NormalizeCurrency(command.Currency);
        }
        else
        {
            await using var context = Context(unitOfWork);
            var balance = await context.StockBalances
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.WarehouseId == command.WarehouseId
                         && x.ItemId == command.ItemId,
                    cancellationToken);
            if (balance is null || balance.Quantity + quantityDelta < 0m)
            {
                throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
            }

            unitCost = balance.AverageCost;
            currency = balance.Currency;
        }

        var totalCost = StockValuation.MovementTotalCost(Math.Abs(quantityDelta), unitCost);
        var adjustment = new StockAdjustment
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            WarehouseId = command.WarehouseId,
            ItemId = command.ItemId,
            LotId = command.LotId,
            QuantityDelta = quantityDelta,
            UnitCost = unitCost,
            TotalCost = totalCost,
            Currency = currency,
            Reason = command.Reason.Trim(),
            RequestedBy = requestedBy.UserId,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CorrelationId = command.CorrelationId.Trim(),
            BusinessDate = command.BusinessDate
        };
        var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
        // DEC-026: rules are matched by adjustment currency. Absence of a rule
        // preserves Inventory's existing opt-in approval semantics.
        var evaluation = await approvals.EvaluateAsync(
            unitOfWork,
            AdjustmentApprovalType,
            totalCost,
            currency,
            cancellationToken);
        if (evaluation == ApprovalEvaluation.Required)
        {
            adjustment.ApprovalRequestId = await approvals.RequestAsync(
                unitOfWork,
                requestedBy,
                AdjustmentApprovalType,
                adjustment.Id,
                totalCost,
                currency,
                adjustment.Reason,
                cancellationToken);
        }
        else
        {
            adjustment.Status = "approved";
        }

        await using (var context = Context(unitOfWork))
        {
            context.StockAdjustments.Add(adjustment);
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDto(adjustment);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<StockAdjustmentDto> DecideStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        DecideStockAdjustmentCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_DECISION_REASON_REQUIRED");
        }

        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.adjustment.decide",
            IdempotencyService.HashRequest(new
            {
                command.AdjustmentId,
                command.Approve,
                command.Reason
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockAdjustmentDto>(lease);
        }

        StockAdjustment? adjustment;
        await using (var context = Context(unitOfWork))
        {
            adjustment = await context.StockAdjustments
                .FromSqlInterpolated(
                    $"""
                     SELECT *
                     FROM inventory.stock_adjustments
                     WHERE id = {command.AdjustmentId}
                       AND tenant_id = {unitOfWork.TenantId}
                     FOR UPDATE
                     """)
                .SingleOrDefaultAsync(cancellationToken);
        }

        if (adjustment is null)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_NOT_FOUND");
        }

        if (adjustment.Status != "pending" || !adjustment.ApprovalRequestId.HasValue)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_NOT_PENDING");
        }

        var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
        await approvals.DecideAsync(
            unitOfWork,
            actor,
            adjustment.ApprovalRequestId.Value,
            command.Approve,
            command.Reason.Trim(),
            cancellationToken);
        adjustment.Status = command.Approve ? "approved" : "rejected";
        adjustment.DecidedBy = actor.UserId;
        adjustment.DecidedAt = DateTimeOffset.UtcNow;
        var decisionVersion = adjustment.Version;
        adjustment.Version++;
        await using (var context = Context(unitOfWork))
        {
            context.StockAdjustments.Update(adjustment);
            context.Entry(adjustment).Property(x => x.Version).OriginalValue = decisionVersion;
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDto(adjustment);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<StockAdjustmentDto> PostStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        PostStockAdjustmentCommand command,
        CancellationToken cancellationToken)
    {
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.adjustment.post",
            IdempotencyService.HashRequest(new { command.AdjustmentId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockAdjustmentDto>(lease);
        }

        StockAdjustment? adjustment;
        await using (var context = Context(unitOfWork))
        {
            adjustment = await context.StockAdjustments
                .FromSqlInterpolated(
                    $"""
                     SELECT *
                     FROM inventory.stock_adjustments
                     WHERE id = {command.AdjustmentId}
                       AND tenant_id = {unitOfWork.TenantId}
                     FOR UPDATE
                     """)
                .SingleOrDefaultAsync(cancellationToken);
        }

        if (adjustment is null)
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_NOT_FOUND");
        }

        if (adjustment.Status == "posted")
        {
            var posted = ToDto(adjustment);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, posted, 200, cancellationToken);
            return posted;
        }

        if (adjustment.Status != "approved")
        {
            throw new DomainException("INVENTORY_ADJUSTMENT_NOT_APPROVED");
        }

        if (adjustment.ApprovalRequestId.HasValue)
        {
            var approvals = new ApprovalService(new AuthorizationService(), new AuditService());
            await approvals.EnsureApprovedAsync(
                unitOfWork,
                AdjustmentApprovalType,
                adjustment.Id,
                adjustment.TotalCost,
                adjustment.Currency,
                cancellationToken);
        }

        await EnsureWarehouseAndItemAsync(
            unitOfWork,
            adjustment.WarehouseId,
            adjustment.ItemId,
            cancellationToken);
        await EnsureLotAsync(unitOfWork, adjustment.ItemId, adjustment.LotId, cancellationToken);

        if (adjustment.QuantityDelta > 0m)
        {
            await EnsureBalanceRowAsync(
                unitOfWork,
                adjustment.WarehouseId,
                adjustment.ItemId,
                adjustment.Currency,
                cancellationToken);
        }

        var balance = await LockBalanceAsync(
            unitOfWork,
            adjustment.WarehouseId,
            adjustment.ItemId,
            cancellationToken);
        if (balance is null)
        {
            throw new DomainException("INVENTORY_STOCK_BALANCE_NOT_FOUND");
        }

        if (!string.Equals(balance.Currency, adjustment.Currency, StringComparison.Ordinal))
        {
            throw new DomainException("INVENTORY_CURRENCY_MISMATCH");
        }

        decimal newQuantity;
        decimal newAverage;
        string movementType;
        if (adjustment.QuantityDelta > 0m)
        {
            newQuantity = balance.Quantity + adjustment.QuantityDelta;
            newAverage = StockValuation.WeightedAverage(
                balance.Quantity,
                balance.AverageCost,
                adjustment.QuantityDelta,
                adjustment.UnitCost);
            movementType = "adjustment_in";
        }
        else
        {
            var issueQuantity = Math.Abs(adjustment.QuantityDelta);
            if (!balance.AllowNegative
                && (balance.Quantity - balance.Reserved) < issueQuantity)
            {
                throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
            }

            if (adjustment.LotId.HasValue)
            {
                var lotQuantity = await LotQuantityAsync(
                    unitOfWork,
                    adjustment.WarehouseId,
                    adjustment.ItemId,
                    adjustment.LotId.Value,
                    cancellationToken);
                if (!balance.AllowNegative && lotQuantity < issueQuantity)
                {
                    throw new DomainException("INVENTORY_LOT_INSUFFICIENT");
                }
            }

            newQuantity = balance.Quantity + adjustment.QuantityDelta;
            newAverage = balance.AverageCost;
            movementType = "adjustment_out";
        }

        var totalCost = StockValuation.MovementTotalCost(adjustment.QuantityDelta, adjustment.UnitCost);
        await UpdateBalanceAsync(
            unitOfWork,
            balance,
            newQuantity,
            newAverage,
            cancellationToken);
        await InsertMovementAsync(
            unitOfWork,
            adjustment.WarehouseId,
            adjustment.ItemId,
            adjustment.LotId,
            movementType,
            adjustment.QuantityDelta,
            adjustment.UnitCost,
            totalCost,
            newQuantity,
            newAverage,
            adjustment.Currency,
            "adjustment",
            adjustment.Id,
            Guid.Empty,
            adjustment.CorrelationId,
            adjustment.BusinessDate,
            cancellationToken);
        adjustment.Status = "posted";
        adjustment.PostedAt = DateTimeOffset.UtcNow;
        var postVersion = adjustment.Version;
        adjustment.Version++;
        await using (var context = Context(unitOfWork))
        {
            context.StockAdjustments.Update(adjustment);
            context.Entry(adjustment).Property(x => x.Version).OriginalValue = postVersion;
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDto(adjustment);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "inventory.stock.adjusted",
            new { adjustment = dto },
            adjustment.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<StockAdjustmentDto?> GetStockAdjustmentAsync(
        IUnitOfWork unitOfWork,
        Guid adjustmentId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var adjustment = await context.StockAdjustments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == adjustmentId,
                cancellationToken);
        return adjustment is null ? null : ToDto(adjustment);
    }

    public async Task<StockCountDto> OpenStockCountAsync(
        IUnitOfWork unitOfWork,
        OpenStockCountCommand command,
        CancellationToken cancellationToken)
    {
        if (command.ItemIds is null || command.ItemIds.Count == 0)
        {
            throw new DomainException("INVENTORY_COUNT_LINES_INVALID");
        }

        var itemIds = command.ItemIds.Distinct().ToList();
        if (itemIds.Count != command.ItemIds.Count || itemIds.Any(x => x == Guid.Empty))
        {
            throw new DomainException("INVENTORY_COUNT_LINES_INVALID");
        }

        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length > 500)
        {
            throw new DomainException("INVENTORY_COUNT_REASON_REQUIRED");
        }

        ValidateOperationSource(
            command.SourceType,
            command.SourceId,
            command.IdempotencyKey,
            command.CorrelationId);
        if (command.BusinessDate == default)
        {
            throw new DomainException("INVENTORY_BUSINESS_DATE_REQUIRED");
        }

        var currency = command.Currency is null
            ? null
            : StockValuation.NormalizeCurrency(command.Currency);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.count.open",
            IdempotencyService.HashRequest(new
            {
                command.WarehouseId,
                command.ItemIds,
                command.Reason,
                command.SourceType,
                command.SourceId,
                command.BusinessDate,
                command.Currency
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockCountDto>(lease);
        }

        await LockSourceAsync(
            unitOfWork,
            $"count|{command.SourceType.Trim()}|{command.SourceId:D}",
            cancellationToken);
        var existing = await FindCountBySourceAsync(unitOfWork, command, cancellationToken);
        if (existing is not null)
        {
            await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
            return existing;
        }

        await EnsureWarehouseAsync(
            unitOfWork,
            command.WarehouseId,
            cancellationToken);
        foreach (var itemId in itemIds)
        {
            await EnsureWarehouseAndItemAsync(
                unitOfWork,
                command.WarehouseId,
                itemId,
                cancellationToken);
        }

        var countId = Guid.NewGuid();
        var count = new StockCount
        {
            Id = countId,
            TenantId = unitOfWork.TenantId,
            WarehouseId = command.WarehouseId,
            Reason = command.Reason.Trim(),
            Currency = currency,
            SourceType = command.SourceType.Trim(),
            SourceId = command.SourceId,
            CorrelationId = command.CorrelationId.Trim(),
            BusinessDate = command.BusinessDate
        };
        var lines = new List<StockCountLine>();
        await using (var context = Context(unitOfWork))
        {
            var balances = await context.StockBalances
                .AsNoTracking()
                .Where(x => x.TenantId == unitOfWork.TenantId
                            && x.WarehouseId == command.WarehouseId
                            && itemIds.Contains(x.ItemId))
                .ToDictionaryAsync(x => x.ItemId, cancellationToken);
            foreach (var itemId in itemIds)
            {
                balances.TryGetValue(itemId, out var balance);
                lines.Add(new StockCountLine
                {
                    Id = Guid.NewGuid(),
                    TenantId = unitOfWork.TenantId,
                    CountId = countId,
                    ItemId = itemId,
                    ExpectedQuantity = balance?.Quantity ?? 0m
                });
            }

            context.StockCounts.Add(count);
            context.StockCountLines.AddRange(lines);
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = ToDto(count, lines);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<StockCountDto> RecordStockCountLineAsync(
        IUnitOfWork unitOfWork,
        RecordStockCountLineCommand command,
        CancellationToken cancellationToken)
    {
        var counted = NormalizeNonNegative(
            command.CountedQuantity,
            "INVENTORY_COUNT_QUANTITY_INVALID");
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.count.record",
            IdempotencyService.HashRequest(new
            {
                command.CountId,
                command.ItemId,
                command.CountedQuantity
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockCountDto>(lease);
        }

        StockCount? count;
        StockCountLine? line;
        await using (var context = Context(unitOfWork))
        {
            count = await context.StockCounts
                .FromSqlInterpolated(
                    $"""
                     SELECT *
                     FROM inventory.stock_counts
                     WHERE id = {command.CountId}
                       AND tenant_id = {unitOfWork.TenantId}
                     FOR UPDATE
                     """)
                .SingleOrDefaultAsync(cancellationToken);
            if (count is null)
            {
                throw new DomainException("INVENTORY_COUNT_NOT_FOUND");
            }

            if (count.Status != "open")
            {
                throw new DomainException("INVENTORY_COUNT_NOT_OPEN");
            }

            line = await context.StockCountLines
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.CountId == command.CountId
                         && x.ItemId == command.ItemId,
                    cancellationToken);
            if (line is null)
            {
                throw new DomainException("INVENTORY_COUNT_LINE_NOT_FOUND");
            }

            line.CountedQuantity = counted;
            line.VarianceQuantity = counted - line.ExpectedQuantity;
            line.Version++;
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = await LoadCountDtoAsync(unitOfWork, command.CountId, cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<StockCountDto> PostStockCountAsync(
        IUnitOfWork unitOfWork,
        PostStockCountCommand command,
        CancellationToken cancellationToken)
    {
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "inventory.count.post",
            IdempotencyService.HashRequest(new { command.CountId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<StockCountDto>(lease);
        }

        StockCount? count;
        List<StockCountLine> lines;
        await using (var context = Context(unitOfWork))
        {
            count = await context.StockCounts
                .FromSqlInterpolated(
                    $"""
                     SELECT *
                     FROM inventory.stock_counts
                     WHERE id = {command.CountId}
                       AND tenant_id = {unitOfWork.TenantId}
                     FOR UPDATE
                     """)
                .SingleOrDefaultAsync(cancellationToken);
            if (count is null)
            {
                throw new DomainException("INVENTORY_COUNT_NOT_FOUND");
            }

            if (count.Status == "posted")
            {
                var existing = await LoadCountDtoAsync(unitOfWork, count.Id, cancellationToken);
                await IdempotencyService.CompleteAsync(unitOfWork, lease, existing, 200, cancellationToken);
                return existing;
            }

            if (count.Status != "open")
            {
                throw new DomainException("INVENTORY_COUNT_NOT_OPEN");
            }

            lines = await context.StockCountLines
                .Where(x => x.TenantId == unitOfWork.TenantId && x.CountId == count.Id)
                .OrderBy(x => x.ItemId)
                .ToListAsync(cancellationToken);
        }

        if (lines.Any(x => !x.CountedQuantity.HasValue))
        {
            throw new DomainException("INVENTORY_COUNT_INCOMPLETE");
        }

        foreach (var line in lines)
        {
            await EnsureWarehouseAndItemAsync(
                unitOfWork,
                count.WarehouseId,
                line.ItemId,
                cancellationToken);
        }

        var locked = new Dictionary<Guid, LockedBalance>();
        foreach (var line in lines.OrderBy(x => x.ItemId))
        {
            var itemId = line.ItemId;
            var variance = line.CountedQuantity!.Value - line.ExpectedQuantity;
            var balance = await LockBalanceAsync(
                unitOfWork,
                count.WarehouseId,
                itemId,
                cancellationToken);
            if (balance is null)
            {
                if (line.ExpectedQuantity != 0m)
                {
                    throw new DomainException("INVENTORY_COUNT_STALE");
                }

                if (variance == 0m)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(count.Currency))
                {
                    throw new DomainException("INVENTORY_COUNT_CURRENCY_REQUIRED");
                }

                await EnsureBalanceRowAsync(
                    unitOfWork,
                    count.WarehouseId,
                    itemId,
                    count.Currency,
                    cancellationToken);
                balance = await LockBalanceAsync(
                    unitOfWork,
                    count.WarehouseId,
                    itemId,
                    cancellationToken);
            }

            if (balance is null || balance.Quantity != line.ExpectedQuantity)
            {
                throw new DomainException("INVENTORY_COUNT_STALE");
            }

            locked[itemId] = balance;
        }

        var occurredAt = DateTimeOffset.UtcNow;
        foreach (var line in lines)
        {
            var variance = line.CountedQuantity!.Value - line.ExpectedQuantity;
            if (variance == 0m)
            {
                continue;
            }

            var balance = locked[line.ItemId];
            if (variance < 0m)
            {
                var issueQuantity = Math.Abs(variance);
                if (!balance.AllowNegative
                    && (balance.Quantity - balance.Reserved) < issueQuantity)
                {
                    throw new DomainException("INVENTORY_STOCK_INSUFFICIENT");
                }
            }

            var unitCost = balance.AverageCost;
            var newQuantity = balance.Quantity + variance;
            var newAverage = variance > 0m
                ? StockValuation.WeightedAverage(
                    balance.Quantity,
                    balance.AverageCost,
                    variance,
                    unitCost)
                : balance.AverageCost;
            await UpdateBalanceAsync(
                unitOfWork,
                balance,
                newQuantity,
                newAverage,
                cancellationToken);
            await InsertMovementAsync(
                unitOfWork,
                count.WarehouseId,
                line.ItemId,
                null,
                variance > 0m ? "count_in" : "count_out",
                variance,
                unitCost,
                StockValuation.MovementTotalCost(variance, unitCost),
                newQuantity,
                newAverage,
                balance.Currency,
                "count",
                count.Id,
                line.Id,
                count.CorrelationId,
                count.BusinessDate,
                cancellationToken);
        }

        count.Status = "posted";
        count.PostedAt = occurredAt;
        var countVersion = count.Version;
        count.Version++;
        await using (var context = Context(unitOfWork))
        {
            context.StockCounts.Update(count);
            context.Entry(count).Property(x => x.Version).OriginalValue = countVersion;
            await context.SaveChangesAsync(cancellationToken);
        }

        var dto = await LoadCountDtoAsync(unitOfWork, count.Id, cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "inventory.count.posted",
            new { count = dto },
            count.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<StockCountDto?> GetStockCountAsync(
        IUnitOfWork unitOfWork,
        Guid countId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var exists = await context.StockCounts
            .AnyAsync(x => x.TenantId == unitOfWork.TenantId && x.Id == countId, cancellationToken);
        return exists
            ? await LoadCountDtoAsync(unitOfWork, countId, cancellationToken)
            : null;
    }

    private static async Task<StockTransferDto?> FindTransferBySourceAsync(
        IUnitOfWork unitOfWork,
        TransferStockCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var transfer = await context.StockTransfers
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == command.SourceType.Trim()
                     && x.SourceId == command.SourceId,
                cancellationToken);
        if (transfer is null)
        {
            return null;
        }

        var lines = await context.StockTransferLines
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.TransferId == transfer.Id)
            .ToListAsync(cancellationToken);
        return ToDto(
            transfer,
            lines.Select(x => new StockTransferLineDto(
                x.Id,
                x.ItemId,
                x.LotId,
                x.Quantity,
                x.UnitCost,
                x.TotalCost,
                x.SourceLineId,
                x.FromBalanceAfter,
                x.ToBalanceAfter,
                x.ToAverageCostAfter)).ToList());
    }

    private static async Task<StockAdjustmentDto?> FindAdjustmentBySourceAsync(
        IUnitOfWork unitOfWork,
        RequestStockAdjustmentCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var adjustment = await context.StockAdjustments
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == command.SourceType.Trim()
                     && x.SourceId == command.SourceId,
                cancellationToken);
        return adjustment is null ? null : ToDto(adjustment);
    }

    private static async Task<StockCountDto?> FindCountBySourceAsync(
        IUnitOfWork unitOfWork,
        OpenStockCountCommand command,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var count = await context.StockCounts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.SourceType == command.SourceType.Trim()
                     && x.SourceId == command.SourceId,
                cancellationToken);
        if (count is null)
        {
            return null;
        }

        var lines = await context.StockCountLines
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.CountId == count.Id)
            .OrderBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        return ToDto(count, lines);
    }

    private static async Task<StockCountDto> LoadCountDtoAsync(
        IUnitOfWork unitOfWork,
        Guid countId,
        CancellationToken cancellationToken)
    {
        await using var context = Context(unitOfWork);
        var count = await context.StockCounts
            .AsNoTracking()
            .SingleAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == countId,
                cancellationToken);
        var lines = await context.StockCountLines
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.CountId == countId)
            .OrderBy(x => x.ItemId)
            .ToListAsync(cancellationToken);
        return ToDto(count, lines);
    }

    private static StockTransferDto ToDto(
        StockTransfer transfer,
        IReadOnlyList<StockTransferLineDto> lines)
        => new(
            transfer.Id,
            transfer.FromWarehouseId,
            transfer.ToWarehouseId,
            transfer.Status,
            lines.OrderBy(x => x.Id).ToList(),
            transfer.SourceType,
            transfer.SourceId,
            transfer.CorrelationId,
            transfer.BusinessDate,
            transfer.OccurredAt,
            transfer.Version);

    private static StockAdjustmentDto ToDto(StockAdjustment adjustment)
        => new(
            adjustment.Id,
            adjustment.WarehouseId,
            adjustment.ItemId,
            adjustment.LotId,
            adjustment.QuantityDelta,
            adjustment.UnitCost,
            adjustment.TotalCost,
            adjustment.Currency,
            adjustment.Reason,
            adjustment.Status,
            adjustment.ApprovalRequestId,
            adjustment.RequestedBy,
            adjustment.DecidedBy,
            adjustment.DecidedAt,
            adjustment.PostedAt,
            adjustment.SourceType,
            adjustment.SourceId,
            adjustment.CorrelationId,
            adjustment.BusinessDate,
            adjustment.Version);

    private static StockCountDto ToDto(StockCount count, IReadOnlyList<StockCountLine> lines)
        => new(
            count.Id,
            count.WarehouseId,
            count.Status,
            count.Reason,
            lines.OrderBy(x => x.ItemId).Select(x => new StockCountLineDto(
                x.Id,
                x.ItemId,
                x.ExpectedQuantity,
                x.CountedQuantity,
                x.VarianceQuantity,
                x.Version)).ToList(),
            count.SourceType,
            count.SourceId,
            count.CorrelationId,
            count.BusinessDate,
            count.OpenedAt,
            count.PostedAt,
            count.Version);

    private static decimal NormalizePositive(decimal value, string error)
    {
        var normalized = Money.Round(value, StockValuation.QuantityScale);
        if (normalized <= 0m)
        {
            throw new DomainException(error);
        }

        return normalized;
    }

    private sealed record NormalizedTransferLine(
        Guid Id,
        Guid ItemId,
        decimal Quantity,
        Guid? LotId,
        Guid? SourceLineId,
        int Index);
}
