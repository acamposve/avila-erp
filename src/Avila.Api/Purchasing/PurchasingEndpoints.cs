using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Purchasing;

public sealed record CreateSupplierRequest(string Code, string Name, string TaxId, string Currency, string? PaymentTerms = null);
public sealed record PurchaseTaxSelectionRequest(string TaxType, string TaxCode);
public sealed record PurchaseOrderLineRequest(int LineNumber, Guid ItemId, string Description, decimal Quantity, Guid? UnitOfMeasureId, decimal UnitCost, decimal DiscountAmount, string? CategoryCode, IReadOnlyList<PurchaseTaxSelectionRequest> Taxes);
public sealed record CreatePurchaseOrderRequest(Guid CompanyId, Guid SupplierId, string Currency, DateTimeOffset OrderDate, IReadOnlyList<PurchaseOrderLineRequest> Lines, string SourceType, Guid SourceId);
public sealed record DecidePurchaseOrderRequest(bool Approve, string Reason);
public sealed record GoodsReceiptLineRequest(Guid PurchaseOrderLineId, decimal Quantity, Guid? LotId = null);
public sealed record CreateGoodsReceiptRequest(Guid PurchaseOrderId, Guid WarehouseId, DateOnly BusinessDate, IReadOnlyList<GoodsReceiptLineRequest> Lines, string SourceType, Guid SourceId);
public sealed record PurchaseReturnLineRequest(Guid GoodsReceiptLineId, decimal Quantity);
public sealed record CreatePurchaseReturnRequest(Guid PurchaseOrderId, Guid WarehouseId, DateOnly BusinessDate, IReadOnlyList<PurchaseReturnLineRequest> Lines, string SourceType, Guid SourceId);

public static class PurchasingEndpoints
{
    public static IEndpointRouteBuilder MapPurchasingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/purchasing/suppliers", CreateSupplierAsync);
        app.MapPost("/api/v1/purchasing/purchase-orders", CreatePurchaseOrderAsync);
        app.MapPost("/api/v1/purchasing/purchase-orders/{purchaseOrderId}/decide", DecidePurchaseOrderAsync);
        app.MapPost("/api/v1/purchasing/goods-receipts", CreateGoodsReceiptAsync);
        app.MapPost("/api/v1/purchasing/purchase-returns", CreatePurchaseReturnAsync);
        app.MapGet("/api/v1/purchasing/purchase-orders/{purchaseOrderId}", GetPurchaseOrderAsync);
        app.MapGet("/api/v1/purchasing/goods-receipts/{goodsReceiptId}", GetGoodsReceiptAsync);
        app.MapGet("/api/v1/purchasing/purchase-returns/{purchaseReturnId}", GetPurchaseReturnAsync);
        return app;
    }

    private static async Task<IResult> CreateSupplierAsync(CreateSupplierRequest request, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CreateSupplierAsync(Unit(context), new CreateSupplierCommand(request.Code, request.Name, request.TaxId, request.Currency, request.PaymentTerms), cancellationToken);
            if (context.Items[typeof(SessionPrincipal)] is SessionPrincipal principal)
            {
                await new AuditService().RecordAsync(Unit(context), principal, "purchasing.supplier.created", "supplier", dto.Id, null, dto, context.TraceIdentifier, cancellationToken);
            }
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "SUPPLIER_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CreatePurchaseOrderAsync(
                Unit(context),
                new CreatePurchaseOrderCommand(
                    request.CompanyId,
                    request.SupplierId,
                    request.Currency,
                    request.OrderDate,
                    request.Lines.Select(line => new PurchaseOrderLineInput(
                        line.LineNumber, line.ItemId, line.Description, line.Quantity, line.UnitOfMeasureId, line.UnitCost, line.DiscountAmount, line.CategoryCode,
                        line.Taxes.Select(tax => new PurchaseTaxSelection(tax.TaxType, tax.TaxCode)).ToList())).ToList(),
                    request.SourceType, request.SourceId, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Created($"/api/v1/purchasing/purchase-orders/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PURCHASE_ORDER_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> DecidePurchaseOrderAsync(Guid purchaseOrderId, DecidePurchaseOrderRequest request, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AdministrationApprovalManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.DecidePurchaseOrderAsync(Unit(context), new DecidePurchaseOrderCommand(purchaseOrderId, request.Approve, request.Reason, idempotencyKey, context.TraceIdentifier), principal, cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PURCHASE_ORDER_DECISION_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> CreateGoodsReceiptAsync(CreateGoodsReceiptRequest request, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.PostGoodsReceiptAsync(Unit(context), new CreateGoodsReceiptCommand(request.PurchaseOrderId, request.WarehouseId, request.BusinessDate, request.Lines.Select(line => new PurchaseReceiptLineInput(line.PurchaseOrderLineId, line.Quantity, line.LotId)).ToList(), request.SourceType, request.SourceId, idempotencyKey, context.TraceIdentifier), principal, cancellationToken);
            return Results.Created($"/api/v1/purchasing/goods-receipts/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "GOODS_RECEIPT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> CreatePurchaseReturnAsync(CreatePurchaseReturnRequest request, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.PostPurchaseReturnAsync(Unit(context), new CreatePurchaseReturnCommand(request.PurchaseOrderId, request.WarehouseId, request.BusinessDate, request.Lines.Select(line => new PurchaseReturnLineInput(line.GoodsReceiptLineId, line.Quantity)).ToList(), request.SourceType, request.SourceId, idempotencyKey, context.TraceIdentifier), principal, cancellationToken);
            return Results.Created($"/api/v1/purchasing/purchase-returns/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PURCHASE_RETURN_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetPurchaseOrderAsync(Guid purchaseOrderId, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var order = await module.GetPurchaseOrderAsync(Unit(context), purchaseOrderId, cancellationToken);
        return order is null ? Results.NotFound() : Results.Ok(order);
    }

    private static async Task<IResult> GetGoodsReceiptAsync(Guid goodsReceiptId, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var receipt = await module.GetGoodsReceiptAsync(Unit(context), goodsReceiptId, cancellationToken);
        return receipt is null ? Results.NotFound() : Results.Ok(receipt);
    }

    private static async Task<IResult> GetPurchaseReturnAsync(Guid purchaseReturnId, HttpContext context, IPurchasingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var purchaseReturn = await module.GetPurchaseReturnAsync(Unit(context), purchaseReturnId, cancellationToken);
        return purchaseReturn is null ? Results.NotFound() : Results.Ok(purchaseReturn);
    }

    private static async Task<bool> AllowedAsync(HttpContext context, AuthorizationService authorization, string permission, CancellationToken cancellationToken)
    {
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return false;
        try
        {
            await authorization.EnsureAllowedAsync(Unit(context), principal, permission, correlationId: context.TraceIdentifier, cancellationToken: cancellationToken);
            return true;
        }
        catch (AuthorizationException) { return false; }
    }

    private static string? IdempotencyKey(HttpContext context)
    {
        var value = context.Request.Headers["Idempotency-Key"].ToString();
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static IUnitOfWork Unit(HttpContext context)
        => (IUnitOfWork)context.Items[typeof(IUnitOfWork)]!;
}
