using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Inventory;

public sealed record CreateUomConversionRequest(
    Guid FromUnitOfMeasureId,
    Guid ToUnitOfMeasureId,
    decimal Factor);

public sealed record CreateStockLotRequest(
    Guid ItemId,
    string LotNumber,
    DateOnly? ExpiresOn = null);

public sealed record SetReorderPointRequest(
    Guid WarehouseId,
    Guid ItemId,
    decimal MinimumQuantity,
    decimal MaximumQuantity);

public sealed record ReserveStockRequest(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId);

public sealed record TransferLineRequest(
    Guid ItemId,
    decimal Quantity,
    Guid? LotId = null,
    Guid? SourceLineId = null);

public sealed record TransferStockRequest(
    Guid FromWarehouseId,
    Guid ToWarehouseId,
    IReadOnlyList<TransferLineRequest> Lines,
    string SourceType,
    Guid SourceId,
    DateOnly BusinessDate);

public sealed record RequestStockAdjustmentRequest(
    Guid WarehouseId,
    Guid ItemId,
    decimal QuantityDelta,
    decimal? UnitCost,
    string? Currency,
    Guid? LotId,
    string Reason,
    string SourceType,
    Guid SourceId,
    DateOnly BusinessDate);

public sealed record DecideStockAdjustmentRequest(bool Approve, string Reason);

public sealed record OpenStockCountRequest(
    Guid WarehouseId,
    IReadOnlyList<Guid> ItemIds,
    string Reason,
    string SourceType,
    Guid SourceId,
    DateOnly BusinessDate,
    string? Currency = null);

public sealed record RecordStockCountLineRequest(decimal CountedQuantity);

public static class InventoryOperationsEndpoints
{
    public static IEndpointRouteBuilder MapInventoryOperationsEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/inventory/uom-conversions", CreateUomConversionAsync);
        app.MapGet("/api/v1/inventory/uom-conversions/convert", ConvertQuantityAsync);
        app.MapPost("/api/v1/inventory/lots", CreateStockLotAsync);
        app.MapGet("/api/v1/inventory/lots/{lotId}/balance", GetLotBalanceAsync);
        app.MapGet("/api/v1/inventory/lots/expiring", GetExpiringLotsAsync);
        app.MapPut("/api/v1/inventory/reorder-points", SetReorderPointAsync);
        app.MapGet("/api/v1/inventory/reorder-points/low-stock", GetLowStockAsync);
        app.MapPost("/api/v1/inventory/reservations", ReserveStockAsync);
        app.MapPost("/api/v1/inventory/reservations/{reservationId}/release", ReleaseReservationAsync);
        app.MapGet("/api/v1/inventory/reservations/{reservationId}", GetReservationAsync);
        app.MapPost("/api/v1/inventory/transfers", TransferStockAsync);
        app.MapGet("/api/v1/inventory/transfers/{transferId}", GetTransferAsync);
        app.MapPost("/api/v1/inventory/adjustments", RequestAdjustmentAsync);
        app.MapPost("/api/v1/inventory/adjustments/{adjustmentId}/decide", DecideAdjustmentAsync);
        app.MapPost("/api/v1/inventory/adjustments/{adjustmentId}/post", PostAdjustmentAsync);
        app.MapGet("/api/v1/inventory/adjustments/{adjustmentId}", GetAdjustmentAsync);
        app.MapPost("/api/v1/inventory/counts", OpenCountAsync);
        app.MapPost("/api/v1/inventory/counts/{countId}/lines", RecordCountLineAsync);
        app.MapPost("/api/v1/inventory/counts/{countId}/post", PostCountAsync);
        app.MapGet("/api/v1/inventory/counts/{countId}", GetCountAsync);
        return app;
    }

    private static async Task<IResult> CreateUomConversionAsync(
        CreateUomConversionRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                null,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.CreateUomConversionAsync(
                Unit(context),
                new CreateUomConversionCommand(
                    request.FromUnitOfMeasureId,
                    request.ToUnitOfMeasureId,
                    request.Factor),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.uom_conversion.created",
                "uom_conversion",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "UOM_CONVERSION_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> ConvertQuantityAsync(
        Guid fromUnitOfMeasureId,
        Guid toUnitOfMeasureId,
        decimal quantity,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                null,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var converted = await module.ConvertQuantityAsync(
                Unit(context),
                fromUnitOfMeasureId,
                toUnitOfMeasureId,
                quantity,
                cancellationToken);
            return Results.Ok(new { quantity = converted });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "UOM_CONVERSION_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> CreateStockLotAsync(
        CreateStockLotRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                null,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.CreateStockLotAsync(
                Unit(context),
                new CreateStockLotCommand(request.ItemId, request.LotNumber, request.ExpiresOn),
                cancellationToken);
            await AuditAsync(context, "inventory.lot.created", "stock_lot", dto.Id, dto, cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "STOCK_LOT_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetLotBalanceAsync(
        Guid lotId,
        Guid warehouseId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(warehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var balance = await module.GetStockLotBalanceAsync(
            Unit(context),
            warehouseId,
            lotId,
            cancellationToken);
        return balance is null ? Results.NotFound() : Results.Ok(balance);
    }

    private static async Task<IResult> GetExpiringLotsAsync(
        Guid warehouseId,
        DateOnly expiresOnOrBefore,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(warehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var lots = await module.GetExpiringLotsAsync(
            Unit(context),
            warehouseId,
            expiresOnOrBefore,
            cancellationToken);
        return Results.Ok(lots);
    }

    private static async Task<IResult> SetReorderPointAsync(
        SetReorderPointRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(request.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.SetReorderPointAsync(
                Unit(context),
                new SetReorderPointCommand(
                    request.WarehouseId,
                    request.ItemId,
                    request.MinimumQuantity,
                    request.MaximumQuantity),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.reorder_point.set",
                "reorder_point",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "REORDER_POINT_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetLowStockAsync(
        Guid warehouseId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(warehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        var rows = await module.GetLowStockAsync(Unit(context), warehouseId, cancellationToken);
        return Results.Ok(rows);
    }

    private static async Task<IResult> ReserveStockAsync(
        ReserveStockRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(request.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.ReserveStockAsync(
                Unit(context),
                new ReserveStockCommand(
                    request.WarehouseId,
                    request.ItemId,
                    request.Quantity,
                    request.SourceType,
                    request.SourceId,
                    request.SourceLineId,
                    idempotencyKey,
                    context.TraceIdentifier),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.reservation.created",
                "stock_reservation",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Created($"/api/v1/inventory/reservations/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "RESERVATION_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> ReleaseReservationAsync(
        Guid reservationId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        var current = await module.GetStockReservationAsync(
            Unit(context),
            reservationId,
            cancellationToken);
        if (current is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(current.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.ReleaseReservationAsync(
                Unit(context),
                new ReleaseStockReservationCommand(
                    reservationId,
                    idempotencyKey,
                    context.TraceIdentifier),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.reservation.released",
                "stock_reservation",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "RESERVATION_RELEASE_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetReservationAsync(
        Guid reservationId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var reservation = await module.GetStockReservationAsync(
            Unit(context),
            reservationId,
            cancellationToken);
        if (reservation is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(reservation.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        return Results.Ok(reservation);
    }

    private static async Task<IResult> TransferStockAsync(
        TransferStockRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(request.FromWarehouseId),
                cancellationToken)
            || !await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(request.ToWarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.TransferStockAsync(
                Unit(context),
                new TransferStockCommand(
                    request.FromWarehouseId,
                    request.ToWarehouseId,
                    request.Lines
                        .Select(x => new StockTransferLineCommand(
                            x.ItemId,
                            x.Quantity,
                            x.LotId,
                            x.SourceLineId))
                        .ToList(),
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier,
                    request.BusinessDate),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.transfer.posted",
                "stock_transfer",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Created($"/api/v1/inventory/transfers/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "TRANSFER_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetTransferAsync(
        Guid transferId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var transfer = await module.GetStockTransferAsync(
            Unit(context),
            transferId,
            cancellationToken);
        if (transfer is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(transfer.FromWarehouseId),
                cancellationToken)
            || !await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(transfer.ToWarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        return Results.Ok(transfer);
    }

    private static async Task<IResult> RequestAdjustmentAsync(
        RequestStockAdjustmentRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal)
        {
            return Results.Unauthorized();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(request.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.RequestStockAdjustmentAsync(
                Unit(context),
                new RequestStockAdjustmentCommand(
                    request.WarehouseId,
                    request.ItemId,
                    request.QuantityDelta,
                    request.UnitCost,
                    request.Currency,
                    request.LotId,
                    request.Reason,
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier,
                    request.BusinessDate),
                principal,
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.adjustment.requested",
                "stock_adjustment",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (AuthorizationException)
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "ADJUSTMENT_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> DecideAdjustmentAsync(
        Guid adjustmentId,
        DecideStockAdjustmentRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal)
        {
            return Results.Unauthorized();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.AdministrationApprovalManage,
                null,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.DecideStockAdjustmentAsync(
                Unit(context),
                new DecideStockAdjustmentCommand(
                    adjustmentId,
                    request.Approve,
                    request.Reason,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            await AuditAsync(
                context,
                dto.Status == "approved"
                    ? "inventory.adjustment.approved"
                    : "inventory.adjustment.rejected",
                "stock_adjustment",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "ADJUSTMENT_DECISION_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> PostAdjustmentAsync(
        Guid adjustmentId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        var current = await module.GetStockAdjustmentAsync(
            Unit(context),
            adjustmentId,
            cancellationToken);
        if (current is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(current.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.PostStockAdjustmentAsync(
                Unit(context),
                new PostStockAdjustmentCommand(
                    adjustmentId,
                    idempotencyKey,
                    context.TraceIdentifier),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.adjustment.posted",
                "stock_adjustment",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "ADJUSTMENT_POST_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetAdjustmentAsync(
        Guid adjustmentId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var adjustment = await module.GetStockAdjustmentAsync(
            Unit(context),
            adjustmentId,
            cancellationToken);
        if (adjustment is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(adjustment.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        return Results.Ok(adjustment);
    }

    private static async Task<IResult> OpenCountAsync(
        OpenStockCountRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(request.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.OpenStockCountAsync(
                Unit(context),
                new OpenStockCountCommand(
                    request.WarehouseId,
                    request.ItemIds,
                    request.Reason,
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier,
                    request.BusinessDate,
                    request.Currency),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.count.opened",
                "stock_count",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Created($"/api/v1/inventory/counts/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "COUNT_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> RecordCountLineAsync(
        Guid countId,
        Guid itemId,
        RecordStockCountLineRequest request,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        var current = await module.GetStockCountAsync(
            Unit(context),
            countId,
            cancellationToken);
        if (current is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(current.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.RecordStockCountLineAsync(
                Unit(context),
                new RecordStockCountLineCommand(
                    countId,
                    itemId,
                    request.CountedQuantity,
                    idempotencyKey,
                    context.TraceIdentifier),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.count.line_recorded",
                "stock_count",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "COUNT_LINE_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> PostCountAsync(
        Guid countId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null)
        {
            return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        }

        var current = await module.GetStockCountAsync(
            Unit(context),
            countId,
            cancellationToken);
        if (current is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockAdjust,
                AccessScopeRef.Warehouse(current.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.PostStockCountAsync(
                Unit(context),
                new PostStockCountCommand(
                    countId,
                    idempotencyKey,
                    context.TraceIdentifier),
                cancellationToken);
            await AuditAsync(
                context,
                "inventory.count.posted",
                "stock_count",
                dto.Id,
                dto,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "COUNT_POST_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetCountAsync(
        Guid countId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var count = await module.GetStockCountAsync(Unit(context), countId, cancellationToken);
        if (count is null)
        {
            return Results.NotFound();
        }

        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                AccessScopeRef.Warehouse(count.WarehouseId),
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        return Results.Ok(count);
    }

    private static async Task<bool> AllowedAsync(
        HttpContext context,
        AuthorizationService authorization,
        string permission,
        AccessScopeRef? scope,
        CancellationToken cancellationToken)
    {
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal)
        {
            return false;
        }

        try
        {
            await authorization.EnsureAllowedAsync(
                Unit(context),
                principal,
                permission,
                scope,
                context.TraceIdentifier,
                cancellationToken);
            return true;
        }
        catch (AuthorizationException)
        {
            return false;
        }
    }

    private static string? IdempotencyKey(HttpContext context)
    {
        var value = context.Request.Headers["Idempotency-Key"].ToString();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static async Task AuditAsync<T>(
        HttpContext context,
        string action,
        string entityType,
        Guid entityId,
        T after,
        CancellationToken cancellationToken)
    {
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal)
        {
            return;
        }

        await new AuditService().RecordAsync(
            Unit(context),
            principal,
            action,
            entityType,
            entityId,
            before: null,
            after,
            context.TraceIdentifier,
            cancellationToken);
    }

    private static IUnitOfWork Unit(HttpContext context)
        => (IUnitOfWork)context.Items[typeof(IUnitOfWork)]!;
}
