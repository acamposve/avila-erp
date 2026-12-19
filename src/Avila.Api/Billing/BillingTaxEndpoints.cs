using Avila.Modules.Billing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Billing;

public sealed record PublishTaxRuleRequest(
    string TaxType,
    string TaxCode,
    string? CategoryCode,
    decimal Rate,
    bool IsExempt,
    string LegalSource,
    DateTimeOffset EffectiveFrom,
    DateTimeOffset? EffectiveTo);

public sealed record TaxRuleSelectionRequest(string TaxType, string TaxCode);

public sealed record TaxLineInputRequest(
    int LineNumber,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<TaxRuleSelectionRequest> Taxes);

public sealed record CalculateTaxRequest(
    string Currency,
    DateTimeOffset TaxPoint,
    IReadOnlyList<TaxLineInputRequest> Lines);

public sealed record CreateTaxSnapshotRequest(
    string DocumentType,
    Guid DocumentId,
    string Currency,
    DateTimeOffset TaxPoint,
    IReadOnlyList<TaxLineInputRequest> Lines);

public static class BillingTaxEndpoints
{
    public static IEndpointRouteBuilder MapBillingTaxEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/billing/tax/rules", PublishRuleAsync);
        app.MapGet("/api/v1/billing/tax/rules/effective", GetEffectiveRuleAsync);
        app.MapPost("/api/v1/billing/tax/calculate", CalculateAsync);
        app.MapPost("/api/v1/billing/tax/snapshots", CreateSnapshotAsync);
        app.MapGet(
            "/api/v1/billing/tax/snapshots/{documentType}/{documentId:guid}",
            GetSnapshotAsync);
        return app;
    }

    private static async Task<IResult> PublishRuleAsync(
        PublishTaxRuleRequest request,
        HttpContext context,
        IBillingModule module,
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
                Permissions.BillingTaxManage,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.PublishTaxRuleAsync(
                Unit(context),
                new PublishTaxRuleCommand(
                    request.TaxType,
                    request.TaxCode,
                    request.CategoryCode,
                    request.Rate,
                    request.IsExempt,
                    request.LegalSource,
                    request.EffectiveFrom,
                    request.EffectiveTo,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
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
            return Results.Conflict(new { error = "TAX_RULE_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetEffectiveRuleAsync(
        string taxType,
        string taxCode,
        string? categoryCode,
        DateTimeOffset? at,
        HttpContext context,
        IBillingModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.BillingTaxRead,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var rule = await module.GetEffectiveTaxRuleAsync(
                Unit(context),
                taxType,
                taxCode,
                categoryCode,
                at ?? DateTimeOffset.UtcNow,
                cancellationToken);
            return rule is null ? Results.NotFound() : Results.Ok(rule);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "TAX_RULE_QUERY_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> CalculateAsync(
        CalculateTaxRequest request,
        HttpContext context,
        IBillingModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.BillingTaxRead,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var result = await module.CalculateTaxAsync(
                Unit(context),
                new CalculateTaxCommand(
                    request.Currency,
                    request.TaxPoint,
                    ToLines(request.Lines)),
                cancellationToken);
            return Results.Ok(result);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "TAX_CALCULATION_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> CreateSnapshotAsync(
        CreateTaxSnapshotRequest request,
        HttpContext context,
        IBillingModule module,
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
                Permissions.BillingTaxRead,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var dto = await module.CreateTaxSnapshotAsync(
                Unit(context),
                new CreateTaxSnapshotCommand(
                    request.DocumentType,
                    request.DocumentId,
                    request.Currency,
                    request.TaxPoint,
                    ToLines(request.Lines),
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Created(
                $"/api/v1/billing/tax/snapshots/{dto.DocumentType}/{dto.DocumentId}",
                dto);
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
            return Results.Conflict(new { error = "TAX_SNAPSHOT_REJECTED", message = exception.Message });
        }
    }

    private static async Task<IResult> GetSnapshotAsync(
        string documentType,
        Guid documentId,
        HttpContext context,
        IBillingModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(
                context,
                authorization,
                Permissions.BillingTaxRead,
                cancellationToken))
        {
            return Results.StatusCode(StatusCodes.Status403Forbidden);
        }

        try
        {
            var snapshot = await module.GetTaxSnapshotAsync(
                Unit(context),
                documentType,
                documentId,
                cancellationToken);
            return snapshot is null ? Results.NotFound() : Results.Ok(snapshot);
        }
        catch (DomainException exception)
        {
            return Results.Conflict(new { error = "TAX_SNAPSHOT_QUERY_REJECTED", message = exception.Message });
        }
    }

    private static IReadOnlyList<TaxCalculationLineInput> ToLines(
        IReadOnlyList<TaxLineInputRequest>? lines)
        => lines is null
            ? []
            : lines.Select(line => new TaxCalculationLineInput(
                    line.LineNumber,
                    line.Description,
                    line.Quantity,
                    line.UnitPrice,
                    line.DiscountAmount,
                    line.CategoryCode,
                    line.Taxes?
                        .Select(tax => new TaxRuleSelection(tax.TaxType, tax.TaxCode))
                        .ToList() ?? []))
                .ToList();

    private static async Task<bool> AllowedAsync(
        HttpContext context,
        AuthorizationService authorization,
        string permission,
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
                correlationId: context.TraceIdentifier,
                cancellationToken: cancellationToken);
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

    private static IUnitOfWork Unit(HttpContext context)
        => (IUnitOfWork)context.Items[typeof(IUnitOfWork)]!;
}
