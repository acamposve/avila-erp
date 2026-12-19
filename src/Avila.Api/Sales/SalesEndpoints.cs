using Avila.Modules.Billing.Contracts;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Sales;

public sealed record SalesTaxSelectionRequest(string TaxType, string TaxCode);

public sealed record SalesQuoteLineRequest(
    int LineNumber,
    Guid ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<SalesTaxSelectionRequest> Taxes);

public sealed record CreateSalesQuoteRequest(
    Guid CompanyId,
    Guid PartyId,
    Guid WarehouseId,
    string Currency,
    DateTimeOffset TaxPoint,
    IReadOnlyList<SalesQuoteLineRequest> Lines);

public sealed record ConfirmSalesOrderRequest(DateTimeOffset TaxPoint);

public sealed record CancelSalesOrderRequest(string Reason);

public sealed record SetCreditLimitRequest(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    decimal CreditLimit);

public static class SalesEndpoints
{
    public static IEndpointRouteBuilder MapSalesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/sales/quotes", CreateQuoteAsync);
        app.MapPost("/api/v1/sales/quotes/{quoteId:guid}/orders", ConfirmOrderAsync);
        app.MapPost("/api/v1/sales/orders/{orderId:guid}/cancel", CancelOrderAsync);
        app.MapPut("/api/v1/sales/credit-limits", SetCreditLimitAsync);
        app.MapGet("/api/v1/sales/quotes/{quoteId:guid}", GetQuoteAsync);
        app.MapGet("/api/v1/sales/orders/{orderId:guid}", GetOrderAsync);
        app.MapGet("/api/v1/sales/credit-limits", GetCreditLimitAsync);
        return app;
    }

    private static async Task<IResult> CreateQuoteAsync(
        CreateSalesQuoteRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesQuoteCreate, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CreateQuoteAsync(
                Unit(context),
                new CreateSalesQuoteCommand(
                    request.CompanyId,
                    request.PartyId,
                    request.WarehouseId,
                    request.Currency,
                    request.TaxPoint,
                    request.Lines.Select(line => new SalesQuoteLineInput(
                        line.LineNumber,
                        line.ItemId,
                        line.Description,
                        line.Quantity,
                        line.UnitPrice,
                        line.DiscountAmount,
                        line.CategoryCode,
                        line.Taxes.Select(tax => new TaxRuleSelection(tax.TaxType, tax.TaxCode)).ToList())).ToList(),
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_QUOTE_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ConfirmOrderAsync(
        Guid quoteId,
        ConfirmSalesOrderRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesOrderManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ConfirmOrderAsync(
                Unit(context),
                new ConfirmSalesOrderCommand(quoteId, request.TaxPoint, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_ORDER_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> CancelOrderAsync(
        Guid orderId,
        CancelSalesOrderRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesOrderManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CancelOrderAsync(
                Unit(context),
                new CancelSalesOrderCommand(orderId, request.Reason, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_ORDER_CANCEL_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> SetCreditLimitAsync(
        SetCreditLimitRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesCreditManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.SetCreditLimitAsync(
                Unit(context),
                new SetCustomerCreditLimitCommand(
                    request.CompanyId,
                    request.PartyId,
                    request.Currency,
                    request.CreditLimit,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_CREDIT_LIMIT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetQuoteAsync(Guid quoteId, HttpContext context, ISalesOperationsModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.SalesQuoteRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var quote = await module.GetQuoteAsync(Unit(context), quoteId, cancellationToken);
        return quote is null ? Results.NotFound() : Results.Ok(quote);
    }

    private static async Task<IResult> GetOrderAsync(Guid orderId, HttpContext context, ISalesOperationsModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.SalesQuoteRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var order = await module.GetOrderAsync(Unit(context), orderId, cancellationToken);
        return order is null ? Results.NotFound() : Results.Ok(order);
    }

    private static async Task<IResult> GetCreditLimitAsync(
        Guid companyId,
        Guid partyId,
        string currency,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.SalesCreditManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var creditLimit = await module.GetCreditLimitAsync(Unit(context), companyId, partyId, currency, cancellationToken);
            return creditLimit is null ? Results.NotFound() : Results.Ok(creditLimit);
        }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_CREDIT_LIMIT_REJECTED", message = exception.Message }); }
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
