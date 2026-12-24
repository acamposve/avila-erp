using System.Text.Json;
using Avila.Platform.Exporting;
using Avila.Platform.Tenancy;
using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Ledger;

public sealed class LedgerExportContributor : ITenantExportContributor
{
    public string ModuleKey => "ledger";
    public int Order => 50;
    public int SchemaVersion => 1;

    public async Task<TenantExportSection> ExportAsync(
        IUnitOfWork unitOfWork,
        TenantExportContext context,
        CancellationToken cancellationToken = default)
    {
        await using var db = new LedgerDbContext(unitOfWork.OptionsFor<LedgerDbContext>("accounting"));
        unitOfWork.Enlist(db);
        var records = new List<TenantExportRecord>();

        var settings = await db.CompanySettings
            .OrderBy(x => x.CompanyId)
            .ToListAsync(cancellationToken);
        records.AddRange(settings.Select(x => new TenantExportRecord(
            "ledger_company_settings",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.FunctionalCurrency,
                x.AccountingEnabled,
                x.Version
            }))));

        var accounts = await db.Accounts
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.Code)
            .ToListAsync(cancellationToken);
        records.AddRange(accounts.Select(x => new TenantExportRecord(
            "ledger_account",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.Code,
                x.Name,
                x.AccountType,
                x.ParentAccountId,
                x.IsPostable,
                x.IsActive,
                x.Version
            }))));

        var periods = await db.Periods
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.StartDate)
            .ToListAsync(cancellationToken);
        records.AddRange(periods.Select(x => new TenantExportRecord(
            "accounting_period",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.Name,
                x.FiscalYear,
                x.StartDate,
                x.EndDate,
                x.Status,
                x.Version
            }))));

        var entries = await db.JournalEntries
            .OrderBy(x => x.CompanyId)
            .ThenBy(x => x.EntryDate)
            .ThenBy(x => x.Number)
            .ToListAsync(cancellationToken);
        records.AddRange(entries.Select(x => new TenantExportRecord(
            "journal_entry",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.CompanyId,
                x.PeriodId,
                x.FiscalYear,
                x.Number,
                x.EntryDate,
                x.Description,
                x.Currency,
                x.EntryType,
                x.Status,
                x.PostingKey,
                x.SourceType,
                x.SourceId,
                x.ReversesEntryId,
                x.CreatedBy,
                x.CorrelationId,
                x.CreatedAt
            }))));

        var lines = await db.JournalLines
            .OrderBy(x => x.JournalEntryId)
            .ThenBy(x => x.Id)
            .ToListAsync(cancellationToken);
        records.AddRange(lines.Select(x => new TenantExportRecord(
            "journal_line",
            x.Id.ToString("D"),
            JsonSerializer.SerializeToElement(new
            {
                x.JournalEntryId,
                x.AccountId,
                x.Debit,
                x.Credit
            }))));

        return new TenantExportSection(ModuleKey, SchemaVersion, records);
    }
}
