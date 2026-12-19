using Avila.Modules.Inventory.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Inventory;

public sealed record ReceiveStockRequest(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    decimal UnitCost,
    string Currency,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    DateOnly BusinessDate,
    Guid? LotId = null);

public sealed record IssueStockRequest(
    Guid WarehouseId,
    Guid ItemId,
    decimal Quantity,
    string SourceType,
    Guid SourceId,
    Guid? SourceLineId,
    DateOnly BusinessDate,
    Guid? LotId = null);

public static class InventoryStockEndpoints
{
    public static IEndpointRouteBuilder MapInventoryStockEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/inventory/stock/receipts", ReceiveAsync);
        app.MapPost("/api/v1/inventory/stock/issues", IssueAsync);
        app.MapGet("/api/v1/inventory/stock/balances", GetBalanceAsync);
        app.MapGet("/api/v1/inventory/stock/kardex", GetKardexAsync);
        return app;
    }

    private static async Task<IResult> ReceiveAsync(
        ReceiveStockRequest request,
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
                request.WarehouseId,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var movement = await module.ReceiveStockAsync(
                Unit(context),
                new StockReceiptCommand(
                    request.WarehouseId,
                    request.ItemId,
                    request.Quantity,
                    request.UnitCost,
                    request.Currency,
                    request.SourceType,
                    request.SourceId,
                    request.SourceLineId,
                    idempotencyKey,
                    context.TraceIdentifier,
                    request.BusinessDate,
                    request.LotId),
                cancellationToken);
            await AuditAsync(context, "inventory.stock.receipt.posted", movement, cancellationToken);
            return Results.Created(KardexLocation(movement), movement);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "STOCK_RECEIPT_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> IssueAsync(
        IssueStockRequest request,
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
                request.WarehouseId,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var movement = await module.IssueStockAsync(
                Unit(context),
                new StockIssueCommand(
                    request.WarehouseId,
                    request.ItemId,
                    request.Quantity,
                    request.SourceType,
                    request.SourceId,
                    request.SourceLineId,
                    idempotencyKey,
                    context.TraceIdentifier,
                    request.BusinessDate,
                    request.LotId),
                cancellationToken);
            await AuditAsync(context, "inventory.stock.issue.posted", movement, cancellationToken);
            return Results.Created(KardexLocation(movement), movement);
        }
        catch (IdempotencyConflictException exception)
        {
            return Results.Conflict(new { error = exception.Code, message = exception.Message });
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "STOCK_ISSUE_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetBalanceAsync(
        Guid warehouseId,
        Guid itemId,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                warehouseId,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var balance = await module.GetStockBalanceAsync(
                Unit(context),
                warehouseId,
                itemId,
                cancellationToken);
            return balance is null
                ? Results.NotFound()
                : Results.Ok(balance);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "STOCK_QUERY_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetKardexAsync(
        Guid warehouseId,
        Guid itemId,
        DateOnly? from,
        DateOnly? to,
        int? offset,
        int? limit,
        HttpContext context,
        IInventoryModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.InventoryStockRead,
                warehouseId,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var kardex = await module.GetKardexAsync(
                Unit(context),
                new KardexQuery(
                    warehouseId,
                    itemId,
                    from,
                    to,
                    offset ?? 0,
                    limit ?? 200),
                cancellationToken);
            return Results.Ok(kardex);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "KARDEX_QUERY_REJECTED", message = exception.Message });
        }
    }

    private static async Task<bool> AllowedAsync(
        HttpContext context,
        AuthorizationService authorization,
        string permission,
        Guid warehouseId,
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
                AccessScopeRef.Warehouse(warehouseId),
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

    private static string KardexLocation(StockMovementDto movement)
        => $"/api/v1/inventory/stock/kardex?warehouseId={movement.WarehouseId}&itemId={movement.ItemId}";

    private static async Task AuditAsync(
        HttpContext context,
        string action,
        StockMovementDto movement,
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
            "stock_movement",
            movement.Id,
            before: null,
            after: movement,
            context.TraceIdentifier,
            cancellationToken);
    }

    private static IUnitOfWork Unit(HttpContext context)
        => (IUnitOfWork)context.Items[typeof(IUnitOfWork)]!;
}
