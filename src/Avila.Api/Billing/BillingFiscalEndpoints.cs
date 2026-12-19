using Avila.Modules.Billing.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Billing;

public sealed record BillingTaxSelectionRequest(string TaxType, string TaxCode);

public sealed record CreditNoteLineRequest(Guid InvoiceLineId, decimal Quantity);

public sealed record IssueCreditNoteRequest(
    IReadOnlyList<CreditNoteLineRequest> Lines,
    string Reason);

public sealed record DebitNoteLineRequest(
    int LineNumber,
    Guid? ItemId,
    string Description,
    decimal Quantity,
    decimal UnitPrice,
    decimal DiscountAmount,
    string? CategoryCode,
    IReadOnlyList<BillingTaxSelectionRequest> Taxes);

public sealed record IssueDebitNoteRequest(
    string Reason,
    DateTimeOffset TaxPoint,
    IReadOnlyList<DebitNoteLineRequest> Lines);

public static class BillingFiscalEndpoints
{
    public static IEndpointRouteBuilder MapFiscalBillingEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/v1/billing/invoices/from-sales-order-events/{eventId:guid}/issue", IssueInvoiceAsync);
        app.MapPost("/api/v1/billing/invoices/{invoiceId:guid}/credit-notes", IssueCreditNoteAsync);
        app.MapPost("/api/v1/billing/invoices/{invoiceId:guid}/debit-notes", IssueDebitNoteAsync);
        app.MapGet("/api/v1/billing/invoices/{invoiceId:guid}", GetInvoiceAsync);
        app.MapGet("/api/v1/billing/credit-notes/{creditNoteId:guid}", GetCreditNoteAsync);
        app.MapGet("/api/v1/billing/debit-notes/{debitNoteId:guid}", GetDebitNoteAsync);
        return app;
    }

    private static async Task<IResult> IssueInvoiceAsync(
        Guid eventId,
        HttpContext context,
        IFiscalBillingModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.BillingInvoiceManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.IssueInvoiceFromSalesOrderEventAsync(
                Unit(context),
                new ConsumeSalesOrderEventCommand(eventId, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "BILLING_INVOICE_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> IssueCreditNoteAsync(
        Guid invoiceId,
        IssueCreditNoteRequest request,
        HttpContext context,
        IFiscalBillingModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.BillingInvoiceManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.IssueCreditNoteAsync(
                Unit(context),
                new IssueCreditNoteCommand(
                    invoiceId,
                    request.Lines.Select(x => new CreditNoteLineInput(x.InvoiceLineId, x.Quantity)).ToList(),
                    request.Reason,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "BILLING_CREDIT_NOTE_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> IssueDebitNoteAsync(
        Guid invoiceId,
        IssueDebitNoteRequest request,
        HttpContext context,
        IFiscalBillingModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.BillingInvoiceManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.IssueDebitNoteAsync(
                Unit(context),
                new IssueDebitNoteCommand(
                    invoiceId,
                    request.Reason,
                    request.TaxPoint,
                    request.Lines.Select(line => new DebitNoteLineInput(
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
        catch (DomainException exception) { return Results.Conflict(new { error = "BILLING_DEBIT_NOTE_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetInvoiceAsync(Guid invoiceId, HttpContext context, IFiscalBillingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingInvoiceRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var invoice = await module.GetInvoiceAsync(Unit(context), invoiceId, cancellationToken);
        return invoice is null ? Results.NotFound() : Results.Ok(invoice);
    }

    private static async Task<IResult> GetCreditNoteAsync(Guid creditNoteId, HttpContext context, IFiscalBillingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingInvoiceRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var note = await module.GetCreditNoteAsync(Unit(context), creditNoteId, cancellationToken);
        return note is null ? Results.NotFound() : Results.Ok(note);
    }

    private static async Task<IResult> GetDebitNoteAsync(Guid debitNoteId, HttpContext context, IFiscalBillingModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.BillingInvoiceRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var note = await module.GetDebitNoteAsync(Unit(context), debitNoteId, cancellationToken);
        return note is null ? Results.NotFound() : Results.Ok(note);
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
