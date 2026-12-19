using Avila.Modules.Purchasing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Purchasing;

public sealed record CreatePayableAdjustmentRequest(
    Guid SupplierId,
    Guid? PurchaseOrderId,
    string Currency,
    DateOnly DocumentDate,
    DateOnly? DueDate,
    decimal Amount,
    string Reason,
    string SourceType,
    Guid SourceId);

public sealed record PayableAllocationRequest(Guid PayableId, decimal Amount);

public sealed record RegisterPayablePaymentRequest(
    Guid SupplierId,
    string Currency,
    DateOnly PaymentDate,
    decimal Amount,
    string Reference,
    IReadOnlyList<PayableAllocationRequest> Allocations,
    string SourceType,
    Guid SourceId);

public sealed record ApplyPayableCreditRequest(
    Guid CreditPayableId,
    IReadOnlyList<PayableAllocationRequest> Allocations,
    string SourceType,
    Guid SourceId);

public static class PayablesEndpoints
{
    public static IEndpointRouteBuilder MapPayablesEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/purchasing/payables/adjustments", CreateAdjustmentAsync);
        app.MapPost("/api/v1/purchasing/payables/payments", RegisterPaymentAsync);
        app.MapPost("/api/v1/purchasing/payables/credits/apply", ApplyCreditAsync);
        app.MapPost("/api/v1/purchasing/payables/events/{eventId:guid}/consume", ConsumeEventAsync);
        app.MapGet("/api/v1/purchasing/payables/{payableId:guid}", GetPayableAsync);
        app.MapGet("/api/v1/purchasing/payables/open", GetOpenAsync);
        app.MapGet("/api/v1/purchasing/payables/aging", GetAgingAsync);
        return app;
    }

    private static async Task<IResult> CreateAdjustmentAsync(
        CreatePayableAdjustmentRequest request,
        HttpContext context,
        IPayablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CreateAdjustmentAsync(
                Unit(context),
                new CreatePayableAdjustmentCommand(
                    request.SupplierId,
                    request.PurchaseOrderId,
                    request.Currency,
                    request.DocumentDate,
                    request.DueDate,
                    request.Amount,
                    request.Reason,
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PAYABLE_ADJUSTMENT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> RegisterPaymentAsync(
        RegisterPayablePaymentRequest request,
        HttpContext context,
        IPayablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.RegisterPaymentAsync(
                Unit(context),
                new RegisterPayablePaymentCommand(
                    request.SupplierId,
                    request.Currency,
                    request.PaymentDate,
                    request.Amount,
                    request.Reference,
                    request.Allocations.Select(x => new PayableAllocationInput(x.PayableId, x.Amount)).ToList(),
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PAYABLE_PAYMENT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ApplyCreditAsync(
        ApplyPayableCreditRequest request,
        HttpContext context,
        IPayablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ApplyCreditAsync(
                Unit(context),
                new ApplyPayableCreditCommand(
                    request.CreditPayableId,
                    request.Allocations.Select(x => new PayableCreditAllocationInput(x.PayableId, x.Amount)).ToList(),
                    request.SourceType,
                    request.SourceId,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PAYABLE_CREDIT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ConsumeEventAsync(
        Guid eventId,
        HttpContext context,
        IPayablesModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ConsumeOutboxEventAsync(
                Unit(context),
                new ConsumePayableEventCommand(eventId, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (DomainException exception) { return Results.Conflict(new { error = "PAYABLE_EVENT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetPayableAsync(Guid payableId, HttpContext context, IPayablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var payable = await module.GetPayableAsync(Unit(context), payableId, cancellationToken);
        return payable is null ? Results.NotFound() : Results.Ok(payable);
    }

    private static async Task<IResult> GetOpenAsync(Guid? supplierId, HttpContext context, IPayablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var rows = await module.GetOpenPayablesAsync(Unit(context), supplierId, cancellationToken);
        return Results.Ok(rows);
    }

    private static async Task<IResult> GetAgingAsync(DateOnly asOfDate, Guid? supplierId, HttpContext context, IPayablesModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.PurchasingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var rows = await module.GetAgingAsync(Unit(context), asOfDate, supplierId, cancellationToken);
            return Results.Ok(rows);
        }
        catch (DomainException exception) { return Results.Conflict(new { error = "PAYABLE_AGING_REJECTED", message = exception.Message }); }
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
