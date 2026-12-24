using Avila.Modules.Administration;
using Avila.Modules.Administration.Contracts;
using Avila.Modules.Ledger;
using Avila.Modules.Ledger.Contracts;
using Avila.Platform.Exporting;
using Avila.Platform.Identity;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Npgsql;

namespace Avila.ProductionTests;

[Collection("production-postgres")]
public sealed class LedgerTests
{
    private readonly ProductionFixture _fixture;

    public LedgerTests(ProductionFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task Ledger_posts_balanced_entries_reverses_and_blocks_closed_period()
    {
        var tenant = Guid.NewGuid();
        var otherTenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, actor);

        var journalKey = Guid.NewGuid().ToString("N");
        var journalCommand = new PostJournalEntryCommand(
            setup.CompanyId,
            new DateOnly(2026, 2, 10),
            "Manual adjustment",
            [
                new JournalLineInput(setup.AssetAccountId, 100m, 0m),
                new JournalLineInput(setup.RevenueAccountId, 0m, 100m)
            ],
            journalKey,
            "post-journal");
        JournalEntryDto entry;
        await using (var unit = await BeginAsync(tenant))
        {
            entry = await setup.Ledger.PostJournalEntryAsync(unit, journalCommand, actor);
            await unit.CommitAsync();
        }

        Assert.Equal("posted", entry.Status);
        Assert.Equal("manual", entry.EntryType);
        Assert.Equal(2, entry.Lines.Count);
        Assert.Equal(100m, entry.Lines.Sum(x => x.Debit));
        Assert.Equal(100m, entry.Lines.Sum(x => x.Credit));
        Assert.False(string.IsNullOrWhiteSpace(entry.Number));

        await using (var unit = await BeginAsync(tenant))
        {
            var replay = await setup.Ledger.PostJournalEntryAsync(unit, journalCommand, actor);
            Assert.Equal(entry.Id, replay.Id);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var trial = await setup.Ledger.GetTrialBalanceAsync(unit, setup.CompanyId);
            Assert.Equal(2, trial.Count);
            Assert.Equal(100m, trial.Single(x => x.AccountId == setup.AssetAccountId).Debit);
            Assert.Equal(100m, trial.Single(x => x.AccountId == setup.RevenueAccountId).Credit);
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Ledger.PostJournalEntryAsync(
                unit,
                new PostJournalEntryCommand(
                    setup.CompanyId,
                    new DateOnly(2026, 2, 10),
                    "Unbalanced",
                    [
                        new JournalLineInput(setup.AssetAccountId, 100m, 0m),
                        new JournalLineInput(setup.RevenueAccountId, 0m, 90m)
                    ],
                    Guid.NewGuid().ToString("N"),
                    "unbalanced"),
                actor));
        }

        JournalEntryDto reversal;
        await using (var unit = await BeginAsync(tenant))
        {
            reversal = await setup.Ledger.ReverseJournalEntryAsync(
                unit,
                new ReverseJournalEntryCommand(
                    entry.Id,
                    new DateOnly(2026, 2, 11),
                    "Correction",
                    Guid.NewGuid().ToString("N"),
                    "reverse-journal"),
                actor);
            await unit.CommitAsync();
        }

        Assert.Equal("reversal", reversal.EntryType);
        Assert.Equal(entry.Id, reversal.ReversesEntryId);
        Assert.Equal(100m, reversal.Lines.Sum(x => x.Credit));
        Assert.Equal(100m, reversal.Lines.Sum(x => x.Debit));

        await using (var unit = await BeginAsync(tenant))
        {
            var trial = await setup.Ledger.GetTrialBalanceAsync(unit, setup.CompanyId);
            Assert.All(trial, row => Assert.Equal(0m, row.Balance));
        }

        var period = await GetPeriodAsync(setup, tenant);
        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Ledger.ClosePeriodAsync(
                unit,
                new CloseAccountingPeriodCommand(period.Id, Guid.NewGuid().ToString("N"), "close-period"),
                actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await Assert.ThrowsAsync<DomainException>(() => setup.Ledger.PostJournalEntryAsync(
                unit,
                new PostJournalEntryCommand(
                    setup.CompanyId,
                    new DateOnly(2026, 2, 12),
                    "Blocked by closed period",
                    [
                        new JournalLineInput(setup.AssetAccountId, 50m, 0m),
                        new JournalLineInput(setup.RevenueAccountId, 0m, 50m)
                    ],
                    Guid.NewGuid().ToString("N"),
                    "blocked"),
                actor));
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await setup.Ledger.ReopenPeriodAsync(
                unit,
                new ReopenAccountingPeriodCommand(
                    period.Id,
                    "Late adjustment",
                    Guid.NewGuid().ToString("N"),
                    "reopen-period"),
                actor);
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            var later = await setup.Ledger.PostJournalEntryAsync(
                unit,
                new PostJournalEntryCommand(
                    setup.CompanyId,
                    new DateOnly(2026, 2, 12),
                    "After reopen",
                    [
                        new JournalLineInput(setup.AssetAccountId, 50m, 0m),
                        new JournalLineInput(setup.RevenueAccountId, 0m, 50m)
                    ],
                    Guid.NewGuid().ToString("N"),
                    "after-reopen"),
                actor);
            Assert.Equal(50m, later.Lines.Sum(x => x.Debit));
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(otherTenant))
        {
            Assert.Null(await setup.Ledger.GetJournalEntryAsync(unit, entry.Id));
        }

        Assert.Equal(3L, await CountAsync(
            "SELECT COUNT(*) FROM platform.outbox_events WHERE tenant_id = @tenant AND event_type = 'ledger.journal.posted'",
            tenant));
        await using (var unit = await BeginAsync(tenant))
        {
            var export = await new LedgerExportContributor().ExportAsync(
                unit,
                new TenantExportContext(tenant));
            Assert.Contains(export.Records, x => x.Entity == "ledger_account");
            Assert.Contains(export.Records, x => x.Entity == "journal_entry");
            Assert.Contains(export.Records, x => x.Entity == "journal_line");
        }
    }

    [Fact]
    public async Task Direct_sql_cannot_post_unbalanced_journal_or_mutate_posted_entry()
    {
        var tenant = Guid.NewGuid();
        var actor = Owner(tenant);
        var setup = await SetupAsync(tenant, actor);
        var period = await GetPeriodAsync(setup, tenant);

        await using (var unit = await BeginAsync(tenant))
        {
            var entryId = Guid.NewGuid();
            await using (var entry = new NpgsqlCommand(
                """
                INSERT INTO accounting.journal_entries
                    (id, tenant_id, company_id, period_id, fiscal_year, number, entry_date, description, currency,
                     entry_type, status, posting_key, source_type, source_id, created_by, correlation_id, created_at)
                VALUES
                    (@id, @tenant, @company, @period, 2026, @number, '2026-02-10', 'Direct unbalanced', 'VES',
                     'manual', 'posted', @posting_key, 'manual', @id, @user, 'direct', now())
                """,
                unit.Connection,
                unit.Transaction))
            {
                entry.Parameters.AddWithValue("id", entryId);
                entry.Parameters.AddWithValue("tenant", tenant);
                entry.Parameters.AddWithValue("company", setup.CompanyId);
                entry.Parameters.AddWithValue("period", period.Id);
                entry.Parameters.AddWithValue("number", $"DIRECT-{entryId:N}");
                entry.Parameters.AddWithValue("posting_key", $"{tenant:D}:direct:{entryId:D}:1:original");
                entry.Parameters.AddWithValue("user", actor.UserId);
                await entry.ExecuteNonQueryAsync();
            }

            await using (var line = new NpgsqlCommand(
                """
                INSERT INTO accounting.journal_lines (id, tenant_id, journal_entry_id, account_id, debit, credit)
                VALUES (@id, @tenant, @entry, @account, 100, 0)
                """,
                unit.Connection,
                unit.Transaction))
            {
                line.Parameters.AddWithValue("id", Guid.NewGuid());
                line.Parameters.AddWithValue("tenant", tenant);
                line.Parameters.AddWithValue("entry", entryId);
                line.Parameters.AddWithValue("account", setup.AssetAccountId);
                await line.ExecuteNonQueryAsync();
            }

            await Assert.ThrowsAsync<PostgresException>(() => unit.CommitAsync());
        }

        Assert.Equal(0L, await CountAsync(
            "SELECT COUNT(*) FROM accounting.journal_entries WHERE tenant_id = @tenant",
            tenant));

        await using (var unit = await BeginAsync(tenant))
        {
            var entry = await setup.Ledger.PostJournalEntryAsync(
                unit,
                new PostJournalEntryCommand(
                    setup.CompanyId,
                    new DateOnly(2026, 2, 10),
                    "Posted before mutation",
                    [
                        new JournalLineInput(setup.AssetAccountId, 10m, 0m),
                        new JournalLineInput(setup.RevenueAccountId, 0m, 10m)
                    ],
                    Guid.NewGuid().ToString("N"),
                    "mutation"),
                actor);
            await unit.CommitAsync();

            await using var mutationUnit = await BeginAsync(tenant);
            await using var update = new NpgsqlCommand(
                "UPDATE accounting.journal_entries SET description = 'tampered' WHERE tenant_id = @tenant AND id = @entry",
                mutationUnit.Connection,
                mutationUnit.Transaction);
            update.Parameters.AddWithValue("tenant", tenant);
            update.Parameters.AddWithValue("entry", entry.Id);
            await Assert.ThrowsAsync<PostgresException>(() => update.ExecuteNonQueryAsync());
        }
    }

    private async Task<AccountingPeriodDto> GetPeriodAsync(LedgerSetup setup, Guid tenant)
    {
        await using var unit = await BeginAsync(tenant);
        var periods = await setup.Ledger.GetPeriodsAsync(unit, setup.CompanyId);
        return Assert.Single(periods);
    }

    private async Task<LedgerSetup> SetupAsync(Guid tenant, SessionPrincipal actor)
    {
        var administration = new AdministrationModule();
        var ledger = new LedgerModule(administration);
        Guid companyId;
        await using (var unit = await BeginAsync(tenant))
        {
            companyId = (await administration.CreateCompanyAsync(
                unit,
                new CreateCompanyCommand("Ledger Company", $"J-{Guid.NewGuid():N}"[..14], "Caracas", true))).Id;
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await ledger.ConfigureCompanyAsync(
                unit,
                new ConfigureLedgerCompanyCommand(
                    companyId,
                    "VES",
                    true,
                    Guid.NewGuid().ToString("N"),
                    "configure-ledger"),
                actor);
            await unit.CommitAsync();
        }

        Guid assetAccountId;
        Guid revenueAccountId;
        await using (var unit = await BeginAsync(tenant))
        {
            assetAccountId = (await ledger.CreateAccountAsync(
                unit,
                new CreateLedgerAccountCommand(
                    companyId,
                    "1100",
                    "Accounts receivable",
                    AccountTypes.Asset,
                    null,
                    true,
                    Guid.NewGuid().ToString("N"),
                    "create-asset"),
                actor)).Id;
            revenueAccountId = (await ledger.CreateAccountAsync(
                unit,
                new CreateLedgerAccountCommand(
                    companyId,
                    "4100",
                    "Revenue",
                    AccountTypes.Revenue,
                    null,
                    true,
                    Guid.NewGuid().ToString("N"),
                    "create-revenue"),
                actor)).Id;
            await unit.CommitAsync();
        }

        await using (var unit = await BeginAsync(tenant))
        {
            await ledger.OpenPeriodAsync(
                unit,
                new OpenAccountingPeriodCommand(
                    companyId,
                    "February 2026",
                    new DateOnly(2026, 2, 1),
                    new DateOnly(2026, 2, 28),
                    Guid.NewGuid().ToString("N"),
                    "open-period"),
                actor);
            await unit.CommitAsync();
        }

        return new LedgerSetup(administration, ledger, companyId, assetAccountId, revenueAccountId);
    }

    private static SessionPrincipal Owner(Guid tenant)
        => new(Guid.NewGuid(), tenant, "owner@example.test", "owner");

    private Task<IUnitOfWork> BeginAsync(Guid tenant)
        => new TenantUnitOfWorkFactory().BeginAsync(_fixture.AppConnectionString, tenant);

    private async Task<long> CountAsync(string sql, Guid tenant)
    {
        await using var connection = new NpgsqlConnection(_fixture.AdminConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("tenant", tenant);
        return (long)(await command.ExecuteScalarAsync() ?? 0L);
    }

    private sealed record LedgerSetup(
        AdministrationModule Administration,
        LedgerModule Ledger,
        Guid CompanyId,
        Guid AssetAccountId,
        Guid RevenueAccountId);
}
