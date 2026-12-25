using Avila.Modules.Billing.Contracts;
using Avila.Modules.Sales.Contracts;
using Avila.Platform.Approvals;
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

public sealed record CreatePriceListRequest(
    Guid CompanyId,
    string Code,
    string Name,
    string Currency,
    bool IsBase,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo);

public sealed record SetPriceListItemRequest(decimal UnitPrice);

public sealed record AssignCustomerPriceListRequest(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    Guid PriceListId);

public sealed record ConfigureDiscountPolicyRequest(
    decimal ThresholdAmount,
    string RequiredRole);

public sealed record DecideDiscountApprovalRequest(
    bool Approve,
    string Reason);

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
        app.MapPost("/api/v1/sales/price-lists", CreatePriceListAsync);
        app.MapPut("/api/v1/sales/price-lists/{priceListId:guid}/items/{itemId:guid}", SetPriceListItemAsync);
        app.MapPut("/api/v1/sales/customer-price-lists", AssignCustomerPriceListAsync);
        app.MapGet("/api/v1/sales/price-lists/{priceListId:guid}", GetPriceListAsync);
        app.MapGet("/api/v1/sales/customer-price-lists", GetCustomerPriceListAsync);
        app.MapPut("/api/v1/sales/discount-policy", ConfigureDiscountPolicyAsync);
        app.MapPost("/api/v1/sales/quotes/{quoteId:guid}/discount-approval", DecideDiscountApprovalAsync);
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
        if (!await AllowedAsync(context, authorization, Permissions.SalesQuoteCreate, cancellationToken, AccessScopeRef.Company(request.CompanyId))) return Results.StatusCode(StatusCodes.Status403Forbidden);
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
        catch (ApprovalRequiredException exception) { return Results.Conflict(new { error = "SALES_DISCOUNT_APPROVAL_REQUIRED", message = exception.Message }); }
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

    private static async Task<IResult> CreatePriceListAsync(
        CreatePriceListRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesPriceManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CreatePriceListAsync(
                Unit(context),
                new CreatePriceListCommand(
                    request.CompanyId,
                    request.Code,
                    request.Name,
                    request.Currency,
                    request.IsBase,
                    request.EffectiveFrom,
                    request.EffectiveTo,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Created($"/api/v1/sales/price-lists/{dto.Id}", dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_PRICE_LIST_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> SetPriceListItemAsync(
        Guid priceListId,
        Guid itemId,
        SetPriceListItemRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesPriceManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.SetPriceListItemAsync(
                Unit(context),
                new SetPriceListItemCommand(priceListId, itemId, request.UnitPrice, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_PRICE_LIST_ITEM_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> AssignCustomerPriceListAsync(
        AssignCustomerPriceListRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.SalesPriceManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.AssignCustomerPriceListAsync(
                Unit(context),
                new AssignCustomerPriceListCommand(
                    request.CompanyId,
                    request.PartyId,
                    request.Currency,
                    request.PriceListId,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_CUSTOMER_PRICE_LIST_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetPriceListAsync(
        Guid priceListId,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.SalesQuoteRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var dto = await module.GetPriceListAsync(Unit(context), priceListId, cancellationToken);
        return dto is null ? Results.NotFound() : Results.Ok(dto);
    }

    private static async Task<IResult> GetCustomerPriceListAsync(
        Guid companyId,
        Guid partyId,
        string currency,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.SalesQuoteRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.GetCustomerPriceListAsync(Unit(context), companyId, partyId, currency, cancellationToken);
            return dto is null ? Results.NotFound() : Results.Ok(dto);
        }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_CUSTOMER_PRICE_LIST_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ConfigureDiscountPolicyAsync(
        ConfigureDiscountPolicyRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AdministrationApprovalManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ConfigureDiscountPolicyAsync(
                Unit(context),
                new ConfigureDiscountPolicyCommand(request.ThresholdAmount, request.RequiredRole, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_DISCOUNT_POLICY_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> DecideDiscountApprovalAsync(
        Guid quoteId,
        DecideDiscountApprovalRequest request,
        HttpContext context,
        ISalesOperationsModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AdministrationApprovalManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.DecideDiscountApprovalAsync(
                Unit(context),
                new DecideDiscountApprovalCommand(quoteId, request.Approve, request.Reason, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "SALES_DISCOUNT_APPROVAL_REJECTED", message = exception.Message }); }
    }

    private static async Task<bool> AllowedAsync(
        HttpContext context,
        AuthorizationService authorization,
        string permission,
        CancellationToken cancellationToken,
        AccessScopeRef? scope = null)
    {
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return false;
        try
        {
            await authorization.EnsureAllowedAsync(
                Unit(context),
                principal,
                permission,
                scope,
                correlationId: context.TraceIdentifier,
                cancellationToken: cancellationToken);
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
