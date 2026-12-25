using Avila.Platform.Identity;
using Avila.Platform.Tenancy;

namespace Avila.Modules.Ledger.Contracts;

public static class AccountTypes
{
    public const string Asset = "asset";
    public const string Liability = "liability";
    public const string Equity = "equity";
    public const string Revenue = "revenue";
    public const string Expense = "expense";
    public const string Order = "order";

    public static readonly IReadOnlySet<string> All =
        new HashSet<string>(StringComparer.Ordinal)
        {
            Asset,
            Liability,
            Equity,
            Revenue,
            Expense,
            Order
        };
}

public sealed record ConfigureLedgerCompanyCommand(
    Guid CompanyId,
    string FunctionalCurrency,
    bool AccountingEnabled,
    string IdempotencyKey,
    string CorrelationId);

public sealed record LedgerCompanySettingsDto(
    Guid CompanyId,
    string FunctionalCurrency,
    bool AccountingEnabled,
    int Version);

public sealed record CreateLedgerAccountCommand(
    Guid CompanyId,
    string Code,
    string Name,
    string AccountType,
    Guid? ParentAccountId,
    bool IsPostable,
    string IdempotencyKey,
    string CorrelationId);

public sealed record DeactivateLedgerAccountCommand(
    Guid AccountId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record LedgerAccountDto(
    Guid Id,
    Guid CompanyId,
    string Code,
    string Name,
    string AccountType,
    Guid? ParentAccountId,
    bool IsPostable,
    bool IsActive,
    int Version);

public sealed record OpenAccountingPeriodCommand(
    Guid CompanyId,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    string IdempotencyKey,
    string CorrelationId);

public sealed record CloseAccountingPeriodCommand(
    Guid PeriodId,
    string IdempotencyKey,
    string CorrelationId);

public sealed record ReopenAccountingPeriodCommand(
    Guid PeriodId,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record AccountingPeriodDto(
    Guid Id,
    Guid CompanyId,
    string Name,
    DateOnly StartDate,
    DateOnly EndDate,
    string Status,
    int Version);

public sealed record JournalLineInput(
    Guid AccountId,
    decimal Debit,
    decimal Credit);

public sealed record PostJournalEntryCommand(
    Guid CompanyId,
    DateOnly EntryDate,
    string Description,
    IReadOnlyList<JournalLineInput> Lines,
    string IdempotencyKey,
    string CorrelationId);

public sealed record JournalLineDto(
    Guid Id,
    Guid AccountId,
    string AccountCode,
    string AccountName,
    decimal Debit,
    decimal Credit);

public sealed record JournalEntryDto(
    Guid Id,
    Guid CompanyId,
    Guid PeriodId,
    int FiscalYear,
    string Number,
    DateOnly EntryDate,
    string Description,
    string Currency,
    string EntryType,
    string Status,
    Guid? ReversesEntryId,
    string PostingKey,
    Guid CreatedBy,
    DateTimeOffset CreatedAt,
    IReadOnlyList<JournalLineDto> Lines);

public sealed record ReverseJournalEntryCommand(
    Guid EntryId,
    DateOnly ReversalDate,
    string Reason,
    string IdempotencyKey,
    string CorrelationId);

public sealed record TrialBalanceRowDto(
    Guid AccountId,
    string Code,
    string Name,
    string AccountType,
    decimal Debit,
    decimal Credit,
    decimal Balance);

public interface ILedgerModule
{
    Task<LedgerCompanySettingsDto> ConfigureCompanyAsync(
        IUnitOfWork unitOfWork,
        ConfigureLedgerCompanyCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<LedgerCompanySettingsDto?> GetCompanySettingsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken = default);

    Task<LedgerAccountDto> CreateAccountAsync(
        IUnitOfWork unitOfWork,
        CreateLedgerAccountCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<LedgerAccountDto> DeactivateAccountAsync(
        IUnitOfWork unitOfWork,
        DeactivateLedgerAccountCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<LedgerAccountDto?> GetAccountAsync(
        IUnitOfWork unitOfWork,
        Guid accountId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<LedgerAccountDto>> GetAccountsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken = default);

    Task<AccountingPeriodDto> OpenPeriodAsync(
        IUnitOfWork unitOfWork,
        OpenAccountingPeriodCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<AccountingPeriodDto> ClosePeriodAsync(
        IUnitOfWork unitOfWork,
        CloseAccountingPeriodCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<AccountingPeriodDto> ReopenPeriodAsync(
        IUnitOfWork unitOfWork,
        ReopenAccountingPeriodCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<AccountingPeriodDto?> GetPeriodAsync(
        IUnitOfWork unitOfWork,
        Guid periodId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<AccountingPeriodDto>> GetPeriodsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken = default);

    Task<JournalEntryDto> PostJournalEntryAsync(
        IUnitOfWork unitOfWork,
        PostJournalEntryCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<JournalEntryDto> ReverseJournalEntryAsync(
        IUnitOfWork unitOfWork,
        ReverseJournalEntryCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default);

    Task<JournalEntryDto?> GetJournalEntryAsync(
        IUnitOfWork unitOfWork,
        Guid entryId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TrialBalanceRowDto>> GetTrialBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default);
}
