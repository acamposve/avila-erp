using Avila.Modules.Billing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Billing;

public sealed record ReceivableAllocationRequest(Guid ReceivableId, decimal Amount);

public sealed record RegisterReceivableCollectionRequest(
    Guid CompanyId,
    Guid PartyId,
    string Currency,
    DateOnly CollectionDate,
    decimal Amount,
    string Reference,
    IReadOnlyList<ReceivableAllocationRequest> Allocations,
    string SourceType,
    Guid SourceId);

public sealed record ReceivableCreditAllocationRequest(Guid TargetReceivableId, decimal Amount);

public sealed record ApplyReceivableCreditRequest(
    Guid CreditReceivableId,
    IReadOnlyList<ReceivableCreditAllocationRequest> Allocations,
    string SourceType,
    Guid SourceId);

public static class BillingReceivablesEndpoints
{
    public static IEndpointRouteBuilder MapReceivablesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/billing/receivables/events/{eventId:guid}/consume", ConsumeEventAsync);
        app.MapPost("/api/v1/billing/receivables/collections", RegisterCollectionAsync);
        app.MapPost("/api/v1/billing/receivables/credits/apply", ApplyCreditAsync);
        app.MapGet("/api/v1/billing/receivables/{receivableId:guid}", GetReceivableAsync);
        app.MapGet("/api/v1/billing/receivables/open", GetOpenAsync);
        app.MapGet("/api/v1/billing/receivables/aging", GetAgingAsync);
        app.MapGet("/api/v1/billing/receivables/open-balance", GetOpenBalanceAsync);
        return app;
    }

    private static async Task<IResult> ConsumeEventAsync(
        Guid eventId,
        HttpContext context,
        IReceivablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ConsumeOutboxEventAsync(
                Unit(context),
                new ConsumeReceivableEventCommand(eventId, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "RECEIVABLE_EVENT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> RegisterCollectionAsync(
        RegisterReceivableCollectionRequest request,
        HttpContext context,
        IReceivablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.RegisterCollectionAsync(
                Unit(context),
                new RegisterReceivableCollectionCommand(
                    request.CompanyId,
                    request.PartyId,
                    request.Currency,
                    request.CollectionDate,
                    request.Amount,
                    request.Reference,
                    request.Allocations.Select(x => new ReceivableAllocationInput(x.ReceivableId, x.Amount)).ToList(),
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "RECEIVABLE_COLLECTION_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ApplyCreditAsync(
        ApplyReceivableCreditRequest request,
        HttpContext context,
        IReceivablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ApplyCreditAsync(
                Unit(context),
                new ApplyReceivableCreditCommand(
                    request.CreditReceivableId,
                    request.Allocations.Select(x => new ReceivableCreditAllocationInput(x.TargetReceivableId, x.Amount)).ToList(),
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "RECEIVABLE_CREDIT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetReceivableAsync(Guid receivableId, HttpContext context, IReceivablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var receivable = await module.GetReceivableAsync(Unit(context), receivableId, cancellationToken);
        return receivable is null ? Results.NotFound() : Results.Ok(receivable);
    }

    private static async Task<IResult> GetOpenAsync(Guid? companyId, Guid? partyId, HttpContext context, IReceivablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var rows = await module.GetOpenReceivablesAsync(Unit(context), companyId, partyId, cancellationToken);
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAgingAsync(DateOnly asOfDate, Guid? companyId, Guid? partyId, HttpContext context, IReceivablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var rows = await module.GetAgingAsync(Unit(context), asOfDate, companyId, partyId, cancellationToken);
            return Results.Ok(rows);
        }
        catch (DomainException exception) { return Results.Conflict(new { error = "RECEIVABLE_AGING_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetOpenBalanceAsync(Guid companyId, Guid partyId, string currency, HttpContext context, IReceivablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingReceivablesRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var balance = await module.GetOpenBalanceAsync(Unit(context), companyId, partyId, currency, cancellationToken);
            return Results.Ok(new { companyId, partyId, currency = currency.Trim().ToUpperInvariant(), openBalance = balance });
        }
        catch (DomainException exception) { return Results.Conflict(new { error = "RECEIVABLE_OPEN_BALANCE_REJECTED", message = exception.Message }); }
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
