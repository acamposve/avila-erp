using Avila.Modules.Ledger.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;

namespace Avila.Api.Accounting;

public sealed record ConfigureLedgerCompanyRequest(string FunctionalCurrency, bool AccountingEnabled);

public sealed record CreateLedgerAccountRequest(
    Guid CompanyId,
    string Code,
    string Name,
    string AccountType,
    Guid? ParentAccountId,
    bool IsPostable);

public sealed record OpenAccountingPeriodRequest(
    string Name,
    DateOnly StartDate,
    DateOnly EndDate);

public sealed record JournalLineRequest(Guid AccountId, decimal Debit, decimal Credit);

public sealed record PostJournalEntryRequest(
    Guid CompanyId,
    DateOnly EntryDate,
    string Description,
    IReadOnlyList<JournalLineRequest> Lines);

public sealed record ReverseJournalEntryRequest(DateOnly ReversalDate, string Reason);

public sealed record ReopenAccountingPeriodRequest(string Reason);

public static class LedgerEndpoints
{
    public static IEndpointRouteBuilder MapLedgerEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapPut("/api/v1/accounting/companies/{companyId:guid}/settings", ConfigureCompanyAsync);
        app.MapGet("/api/v1/accounting/companies/{companyId:guid}/settings", GetCompanySettingsAsync);
        app.MapPost("/api/v1/accounting/accounts", CreateAccountAsync);
        app.MapPost("/api/v1/accounting/accounts/{accountId:guid}/deactivate", DeactivateAccountAsync);
        app.MapGet("/api/v1/accounting/accounts/{accountId:guid}", GetAccountAsync);
        app.MapGet("/api/v1/accounting/accounts", GetAccountsAsync);
        app.MapPost("/api/v1/accounting/companies/{companyId:guid}/periods", OpenPeriodAsync);
        app.MapPost("/api/v1/accounting/periods/{periodId:guid}/close", ClosePeriodAsync);
        app.MapPost("/api/v1/accounting/periods/{periodId:guid}/reopen", ReopenPeriodAsync);
        app.MapGet("/api/v1/accounting/periods", GetPeriodsAsync);
        app.MapPost("/api/v1/accounting/journal-entries", PostJournalEntryAsync);
        app.MapPost("/api/v1/accounting/journal-entries/{entryId:guid}/reverse", ReverseJournalEntryAsync);
        app.MapGet("/api/v1/accounting/journal-entries/{entryId:guid}", GetJournalEntryAsync);
        app.MapGet("/api/v1/accounting/trial-balance", GetTrialBalanceAsync);
        return app;
    }

    private static async Task<IResult> ConfigureCompanyAsync(
        Guid companyId,
        ConfigureLedgerCompanyRequest request,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ConfigureCompanyAsync(
                Unit(context),
                new ConfigureLedgerCompanyCommand(
                    companyId,
                    request.FunctionalCurrency,
                    request.AccountingEnabled,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_COMPANY_CONFIGURATION_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetCompanySettingsAsync(Guid companyId, HttpContext context, ILedgerModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.AccountingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var settings = await module.GetCompanySettingsAsync(Unit(context), companyId, cancellationToken);
        return settings is null ? Results.NotFound() : Results.Ok(settings);
    }

    private static async Task<IResult> CreateAccountAsync(
        CreateLedgerAccountRequest request,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.CreateAccountAsync(
                Unit(context),
                new CreateLedgerAccountCommand(
                    request.CompanyId,
                    request.Code,
                    request.Name,
                    request.AccountType,
                    request.ParentAccountId,
                    request.IsPostable,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_ACCOUNT_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> DeactivateAccountAsync(
        Guid accountId,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.DeactivateAccountAsync(
                Unit(context),
                new DeactivateLedgerAccountCommand(accountId, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_ACCOUNT_DEACTIVATION_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetAccountAsync(Guid accountId, HttpContext context, ILedgerModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.AccountingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var account = await module.GetAccountAsync(Unit(context), accountId, cancellationToken);
        return account is null ? Results.NotFound() : Results.Ok(account);
    }

    private static async Task<IResult> GetAccountsAsync(Guid companyId, HttpContext context, ILedgerModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.AccountingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var accounts = await module.GetAccountsAsync(Unit(context), companyId, cancellationToken);
        return Results.Ok(accounts);
    }

    private static async Task<IResult> OpenPeriodAsync(
        Guid companyId,
        OpenAccountingPeriodRequest request,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.OpenPeriodAsync(
                Unit(context),
                new OpenAccountingPeriodCommand(
                    companyId,
                    request.Name,
                    request.StartDate,
                    request.EndDate,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_PERIOD_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ClosePeriodAsync(
        Guid periodId,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ClosePeriodAsync(
                Unit(context),
                new CloseAccountingPeriodCommand(periodId, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_PERIOD_CLOSE_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ReopenPeriodAsync(
        Guid periodId,
        ReopenAccountingPeriodRequest request,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingPeriodReopen, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ReopenPeriodAsync(
                Unit(context),
                new ReopenAccountingPeriodCommand(periodId, request.Reason, idempotencyKey, context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Ok(dto);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_PERIOD_REOPEN_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetPeriodsAsync(Guid companyId, HttpContext context, ILedgerModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.AccountingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var periods = await module.GetPeriodsAsync(Unit(context), companyId, cancellationToken);
        return Results.Ok(periods);
    }

    private static async Task<IResult> PostJournalEntryAsync(
        PostJournalEntryRequest request,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.PostJournalEntryAsync(
                Unit(context),
                new PostJournalEntryCommand(
                    request.CompanyId,
                    request.EntryDate,
                    request.Description,
                    request.Lines.Select(x => new JournalLineInput(x.AccountId, x.Debit, x.Credit)).ToList(),
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_JOURNAL_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> ReverseJournalEntryAsync(
        Guid entryId,
        ReverseJournalEntryRequest request,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        var idempotencyKey = IdempotencyKey(context);
        if (idempotencyKey is null) return Results.BadRequest(new { error = "IDEMPOTENCY_KEY_REQUIRED" });
        if (context.Items[typeof(SessionPrincipal)] is not SessionPrincipal principal) return Results.Unauthorized();
        if (!await AllowedAsync(context, authorization, Permissions.AccountingManage, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var dto = await module.ReverseJournalEntryAsync(
                Unit(context),
                new ReverseJournalEntryCommand(
                    entryId,
                    request.ReversalDate,
                    request.Reason,
                    idempotencyKey,
                    context.TraceIdentifier),
                principal,
                cancellationToken);
            return Results.Json(dto, statusCode: StatusCodes.Status201Created);
        }
        catch (IdempotencyConflictException exception) { return Results.Conflict(new { error = exception.Code, message = exception.Message }); }
        catch (AuthorizationException) { return Results.StatusCode(StatusCodes.Status403Forbidden); }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_REVERSAL_REJECTED", message = exception.Message }); }
    }

    private static async Task<IResult> GetJournalEntryAsync(Guid entryId, HttpContext context, ILedgerModule module, AuthorizationService authorization, CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.AccountingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        var entry = await module.GetJournalEntryAsync(Unit(context), entryId, cancellationToken);
        return entry is null ? Results.NotFound() : Results.Ok(entry);
    }

    private static async Task<IResult> GetTrialBalanceAsync(
        Guid companyId,
        DateOnly? fromDate,
        DateOnly? toDate,
        HttpContext context,
        ILedgerModule module,
        AuthorizationService authorization,
        CancellationToken cancellationToken)
    {
        if (!await AllowedAsync(context, authorization, Permissions.AccountingRead, cancellationToken)) return Results.StatusCode(StatusCodes.Status403Forbidden);
        try
        {
            var rows = await module.GetTrialBalanceAsync(
                Unit(context),
                companyId,
                fromDate,
                toDate,
                cancellationToken);
            return Results.Ok(rows);
        }
        catch (DomainException exception) { return Results.Conflict(new { error = "LEDGER_TRIAL_BALANCE_REJECTED", message = exception.Message }); }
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
