using Avila.Modules.Administration.Contracts;
using Avila.Modules.Ledger.Contracts;
using Avila.Platform.Authorization;
using Avila.Platform.Idempotency;
using Avila.Platform.Identity;
using Avila.Platform.Numbering;
using Avila.Platform.Outbox;
using Avila.Platform.Tenancy;
using Avila.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Avila.Modules.Ledger;

public sealed class LedgerModule : ILedgerModule
{
    private readonly IAdministrationModule _administration;

    public LedgerModule(IAdministrationModule administration)
    {
        _administration = administration;
    }

    public async Task<LedgerCompanySettingsDto> ConfigureCompanyAsync(
        IUnitOfWork unitOfWork,
        ConfigureLedgerCompanyCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_COMPANY_CONFIGURATION_INVALID");
        }

        var currency = LedgerMath.NormalizeCurrency(command.FunctionalCurrency);
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.company.configure",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                currency,
                command.AccountingEnabled
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<LedgerCompanySettingsDto>(lease);
        }

        await EnsureCompanyAsync(unitOfWork, command.CompanyId, cancellationToken);
        await LockSourceAsync(unitOfWork, $"company-settings|{command.CompanyId:D}", cancellationToken);
        LedgerCompanySettingsDto dto;
        await using (var context = Context(unitOfWork))
        {
            var settings = await context.CompanySettings
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId && x.CompanyId == command.CompanyId,
                    cancellationToken);
            if (settings is null)
            {
                settings = new LedgerCompanySettings
                {
                    Id = Guid.NewGuid(),
                    TenantId = unitOfWork.TenantId,
                    CompanyId = command.CompanyId,
                    FunctionalCurrency = currency,
                    AccountingEnabled = command.AccountingEnabled
                };
                context.CompanySettings.Add(settings);
            }
            else
            {
                if (!string.Equals(settings.FunctionalCurrency, currency, StringComparison.Ordinal)
                    && await context.JournalEntries.AnyAsync(
                        x => x.TenantId == unitOfWork.TenantId && x.CompanyId == command.CompanyId,
                        cancellationToken))
                {
                    throw new DomainException("LEDGER_FUNCTIONAL_CURRENCY_LOCKED");
                }

                settings.FunctionalCurrency = currency;
                settings.AccountingEnabled = command.AccountingEnabled;
                settings.UpdatedAt = DateTimeOffset.UtcNow;
                settings.Version++;
            }

            await context.SaveChangesAsync(cancellationToken);
            dto = ToSettingsDto(settings);
        }

        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.company.configured",
            "ledger_company_settings",
            dto.CompanyId,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "accounting.company.configured",
            new { settings = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<LedgerCompanySettingsDto?> GetCompanySettingsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var settings = await context.CompanySettings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.CompanyId == companyId,
                cancellationToken);
        return settings is null ? null : ToSettingsDto(settings);
    }

    public async Task<LedgerAccountDto> CreateAccountAsync(
        IUnitOfWork unitOfWork,
        CreateLedgerAccountCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.Code)
            || string.IsNullOrWhiteSpace(command.Name)
            || !AccountTypes.All.Contains(command.AccountType)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_ACCOUNT_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.account.create",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.Code,
                command.Name,
                command.AccountType,
                command.ParentAccountId,
                command.IsPostable
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<LedgerAccountDto>(lease);
        }

        await EnsureCompanyAsync(unitOfWork, command.CompanyId, cancellationToken);
        await LockSourceAsync(
            unitOfWork,
            $"account-code|{command.CompanyId:D}|{command.Code.Trim()}",
            cancellationToken);
        await using var context = Context(unitOfWork);
        var code = command.Code.Trim();
        if (await context.Accounts.AnyAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == command.CompanyId
                     && x.Code == code,
                cancellationToken))
        {
            throw new DomainException("LEDGER_ACCOUNT_CODE_EXISTS");
        }

        if (command.ParentAccountId.HasValue)
        {
            var parent = await context.Accounts
                .AsNoTracking()
                .SingleOrDefaultAsync(
                    x => x.TenantId == unitOfWork.TenantId
                         && x.Id == command.ParentAccountId.Value
                         && x.CompanyId == command.CompanyId,
                    cancellationToken)
                ?? throw new DomainException("LEDGER_PARENT_ACCOUNT_NOT_FOUND");
            if (!parent.IsActive || parent.IsPostable)
            {
                throw new DomainException("LEDGER_PARENT_ACCOUNT_INVALID");
            }
        }

        var account = new LedgerAccount
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            CompanyId = command.CompanyId,
            Code = code,
            Name = command.Name.Trim(),
            AccountType = command.AccountType,
            ParentAccountId = command.ParentAccountId,
            IsPostable = command.IsPostable,
            IsActive = true
        };
        context.Accounts.Add(account);
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToAccountDto(account);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.account.created",
            "ledger_account",
            account.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "accounting.account.created",
            new { account = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<LedgerAccountDto> DeactivateAccountAsync(
        IUnitOfWork unitOfWork,
        DeactivateLedgerAccountCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.AccountId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_ACCOUNT_DEACTIVATION_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.account.deactivate",
            IdempotencyService.HashRequest(new { command.AccountId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<LedgerAccountDto>(lease);
        }

        await LockSourceAsync(unitOfWork, $"ledger-account|{command.AccountId:D}", cancellationToken);
        await using var context = Context(unitOfWork);
        var account = await context.Accounts
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.AccountId,
                cancellationToken)
            ?? throw new DomainException("LEDGER_ACCOUNT_NOT_FOUND");
        if (!account.IsActive)
        {
            var replay = ToAccountDto(account);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, replay, 200, cancellationToken);
            return replay;
        }

        account.IsActive = false;
        account.Version++;
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToAccountDto(account);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.account.deactivated",
            "ledger_account",
            account.Id,
            before: new { IsActive = true },
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "accounting.account.deactivated",
            new { account = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<LedgerAccountDto?> GetAccountAsync(
        IUnitOfWork unitOfWork,
        Guid accountId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var account = await context.Accounts
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == accountId,
                cancellationToken);
        return account is null ? null : ToAccountDto(account);
    }

    public async Task<IReadOnlyList<LedgerAccountDto>> GetAccountsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var accounts = await context.Accounts
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.CompanyId == companyId)
            .OrderBy(x => x.Code)
            .ToListAsync(cancellationToken);
        return accounts.Select(ToAccountDto).ToList();
    }

    public async Task<AccountingPeriodDto> OpenPeriodAsync(
        IUnitOfWork unitOfWork,
        OpenAccountingPeriodCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.Name)
            || command.StartDate == default
            || command.EndDate == default
            || command.EndDate < command.StartDate
            || command.StartDate.Year != command.EndDate.Year
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_PERIOD_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.period.open",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.Name,
                command.StartDate,
                command.EndDate
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<AccountingPeriodDto>(lease);
        }

        await EnsureCompanyAsync(unitOfWork, command.CompanyId, cancellationToken);
        await LockSourceAsync(
            unitOfWork,
            $"period-company|{command.CompanyId:D}",
            cancellationToken);
        await using var context = Context(unitOfWork);
        if (await context.Periods.AnyAsync(
                x => x.TenantId == unitOfWork.TenantId
                     && x.CompanyId == command.CompanyId
                     && x.StartDate <= command.EndDate
                     && x.EndDate >= command.StartDate,
                cancellationToken))
        {
            throw new DomainException("LEDGER_PERIOD_OVERLAPS");
        }

        var period = new AccountingPeriod
        {
            Id = Guid.NewGuid(),
            TenantId = unitOfWork.TenantId,
            CompanyId = command.CompanyId,
            Name = command.Name.Trim(),
            FiscalYear = command.StartDate.Year,
            StartDate = command.StartDate,
            EndDate = command.EndDate,
            Status = "open"
        };
        context.Periods.Add(period);
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToPeriodDto(period);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.period.opened",
            "accounting_period",
            period.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "accounting.period.opened",
            new { period = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<AccountingPeriodDto> ClosePeriodAsync(
        IUnitOfWork unitOfWork,
        CloseAccountingPeriodCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.PeriodId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_PERIOD_CLOSE_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.period.close",
            IdempotencyService.HashRequest(new { command.PeriodId }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<AccountingPeriodDto>(lease);
        }

        await LockSourceAsync(unitOfWork, $"accounting-period|{command.PeriodId:D}", cancellationToken);
        await using var context = Context(unitOfWork);
        var period = await context.Periods
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.PeriodId,
                cancellationToken)
            ?? throw new DomainException("LEDGER_PERIOD_NOT_FOUND");
        if (period.Status == "closed")
        {
            var replay = ToPeriodDto(period);
            await IdempotencyService.CompleteAsync(unitOfWork, lease, replay, 200, cancellationToken);
            return replay;
        }

        period.Status = "closed";
        period.Version++;
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToPeriodDto(period);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.period.closed",
            "accounting_period",
            period.Id,
            before: new { Status = "open" },
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "accounting.period.closed",
            new { period = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<AccountingPeriodDto> ReopenPeriodAsync(
        IUnitOfWork unitOfWork,
        ReopenAccountingPeriodCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.PeriodId == Guid.Empty
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_PERIOD_REOPEN_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingPeriodReopen,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.period.reopen",
            IdempotencyService.HashRequest(new { command.PeriodId, command.Reason }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<AccountingPeriodDto>(lease);
        }

        await LockSourceAsync(unitOfWork, $"accounting-period|{command.PeriodId:D}", cancellationToken);
        await using var context = Context(unitOfWork);
        var period = await context.Periods
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.PeriodId,
                cancellationToken)
            ?? throw new DomainException("LEDGER_PERIOD_NOT_FOUND");
        if (period.Status != "closed")
        {
            throw new DomainException("LEDGER_PERIOD_NOT_CLOSED");
        }

        period.Status = "open";
        period.Version++;
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToPeriodDto(period);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.period.reopened",
            "accounting_period",
            period.Id,
            before: new { Status = "closed" },
            after: new { dto, command.Reason },
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "accounting.period.reopened",
            new { period = dto, reason = command.Reason.Trim() },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 200, cancellationToken);
        return dto;
    }

    public async Task<AccountingPeriodDto?> GetPeriodAsync(
        IUnitOfWork unitOfWork,
        Guid periodId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var period = await context.Periods
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == periodId,
                cancellationToken);
        return period is null ? null : ToPeriodDto(period);
    }

    public async Task<IReadOnlyList<AccountingPeriodDto>> GetPeriodsAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var periods = await context.Periods
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.CompanyId == companyId)
            .OrderBy(x => x.StartDate)
            .ToListAsync(cancellationToken);
        return periods.Select(ToPeriodDto).ToList();
    }

    public async Task<JournalEntryDto> PostJournalEntryAsync(
        IUnitOfWork unitOfWork,
        PostJournalEntryCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.CompanyId == Guid.Empty
            || command.EntryDate == default
            || string.IsNullOrWhiteSpace(command.Description)
            || command.Lines is null
            || command.Lines.Count < 2
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_JOURNAL_ENTRY_INVALID");
        }

        var lines = command.Lines
            .Select(x =>
            {
                var normalized = LedgerMath.NormalizeLine(x.Debit, x.Credit);
                return (x.AccountId, normalized.Debit, normalized.Credit);
            })
            .ToList();
        LedgerMath.EnsureBalanced(lines.Sum(x => x.Debit), lines.Sum(x => x.Credit));
        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.journal.post",
            IdempotencyService.HashRequest(new
            {
                command.CompanyId,
                command.EntryDate,
                command.Description,
                lines
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<JournalEntryDto>(lease);
        }

        await using var context = Context(unitOfWork);
        var settings = await context.CompanySettings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.CompanyId == command.CompanyId,
                cancellationToken)
            ?? throw new DomainException("LEDGER_COMPANY_NOT_CONFIGURED");
        if (!settings.AccountingEnabled)
        {
            throw new DomainException("LEDGER_ACCOUNTING_DISABLED");
        }

        var period = await LockOpenPeriodAsync(
            context,
            unitOfWork,
            command.CompanyId,
            command.EntryDate,
            cancellationToken);
        var accountIds = lines.Select(x => x.AccountId).Distinct().ToList();
        var accounts = await context.Accounts
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.CompanyId == command.CompanyId
                        && accountIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        if (accounts.Count != accountIds.Count)
        {
            throw new DomainException("LEDGER_ACCOUNT_NOT_FOUND");
        }

        foreach (var line in lines)
        {
            var account = accounts[line.AccountId];
            if (!account.IsActive || !account.IsPostable)
            {
                throw new DomainException("LEDGER_ACCOUNT_NOT_POSTABLE");
            }
        }

        var entryId = Guid.NewGuid();
        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(command.CompanyId),
            $"journal_entry_{period.FiscalYear}",
            "JE",
            cancellationToken);
        var entry = new JournalEntry
        {
            Id = entryId,
            TenantId = unitOfWork.TenantId,
            CompanyId = command.CompanyId,
            PeriodId = period.Id,
            FiscalYear = period.FiscalYear,
            Number = number,
            EntryDate = command.EntryDate,
            Description = command.Description.Trim(),
            Currency = settings.FunctionalCurrency,
            EntryType = "manual",
            Status = "posted",
            PostingKey = $"{unitOfWork.TenantId:D}:manual:{entryId:D}:1:original",
            SourceType = "manual",
            SourceId = entryId,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        foreach (var line in lines)
        {
            entry.Lines.Add(new JournalLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                JournalEntryId = entryId,
                AccountId = line.AccountId,
                Debit = line.Debit,
                Credit = line.Credit
            });
        }

        context.JournalEntries.Add(entry);
        await context.SaveChangesAsync(cancellationToken);
        var dto = ToEntryDto(entry, accounts);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.journal.posted",
            "journal_entry",
            entry.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "ledger.journal.posted",
            new { journalEntry = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<JournalEntryDto> ReverseJournalEntryAsync(
        IUnitOfWork unitOfWork,
        ReverseJournalEntryCommand command,
        SessionPrincipal actor,
        CancellationToken cancellationToken = default)
    {
        if (command.EntryId == Guid.Empty
            || command.ReversalDate == default
            || string.IsNullOrWhiteSpace(command.Reason)
            || string.IsNullOrWhiteSpace(command.IdempotencyKey)
            || string.IsNullOrWhiteSpace(command.CorrelationId))
        {
            throw new DomainException("LEDGER_REVERSAL_INVALID");
        }

        await new AuthorizationService().EnsureAllowedAsync(
            unitOfWork,
            actor,
            Permissions.AccountingManage,
            correlationId: command.CorrelationId,
            cancellationToken: cancellationToken);
        var lease = await IdempotencyService.BeginAsync(
            unitOfWork,
            command.IdempotencyKey,
            "accounting.journal.reverse",
            IdempotencyService.HashRequest(new
            {
                command.EntryId,
                command.ReversalDate,
                command.Reason
            }),
            cancellationToken);
        if (lease.IsReplay)
        {
            return IdempotencyService.DeserializeReplay<JournalEntryDto>(lease);
        }

        await LockSourceAsync(unitOfWork, $"journal-entry|{command.EntryId:D}", cancellationToken);
        await using var context = Context(unitOfWork);
        var original = await context.JournalEntries
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == command.EntryId,
                cancellationToken)
            ?? throw new DomainException("LEDGER_JOURNAL_ENTRY_NOT_FOUND");
        if (original.EntryType == "reversal")
        {
            throw new DomainException("LEDGER_REVERSAL_NOT_ALLOWED");
        }

        if (await context.JournalEntries.AnyAsync(
                x => x.TenantId == unitOfWork.TenantId && x.ReversesEntryId == original.Id,
                cancellationToken))
        {
            throw new DomainException("LEDGER_ENTRY_ALREADY_REVERSED");
        }

        var settings = await context.CompanySettings
            .AsNoTracking()
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.CompanyId == original.CompanyId,
                cancellationToken)
            ?? throw new DomainException("LEDGER_COMPANY_NOT_CONFIGURED");
        if (!settings.AccountingEnabled)
        {
            throw new DomainException("LEDGER_ACCOUNTING_DISABLED");
        }

        var period = await LockOpenPeriodAsync(
            context,
            unitOfWork,
            original.CompanyId,
            command.ReversalDate,
            cancellationToken);
        var entryId = Guid.NewGuid();
        var number = await DocumentNumberService.ReserveAsync(
            unitOfWork,
            DocumentScope.Company(original.CompanyId),
            $"journal_entry_{period.FiscalYear}",
            "JE",
            cancellationToken);
        var reversal = new JournalEntry
        {
            Id = entryId,
            TenantId = unitOfWork.TenantId,
            CompanyId = original.CompanyId,
            PeriodId = period.Id,
            FiscalYear = period.FiscalYear,
            Number = number,
            EntryDate = command.ReversalDate,
            Description = $"Reversal of {original.Number}: {command.Reason.Trim()}",
            Currency = original.Currency,
            EntryType = "reversal",
            Status = "posted",
            PostingKey = $"{unitOfWork.TenantId:D}:journal:{original.Id:D}:1:reversal",
            SourceType = "journal",
            SourceId = original.Id,
            ReversesEntryId = original.Id,
            CreatedBy = actor.UserId,
            CorrelationId = command.CorrelationId.Trim()
        };
        foreach (var line in original.Lines)
        {
            reversal.Lines.Add(new JournalLine
            {
                Id = Guid.NewGuid(),
                TenantId = unitOfWork.TenantId,
                JournalEntryId = entryId,
                AccountId = line.AccountId,
                Debit = line.Credit,
                Credit = line.Debit
            });
        }

        context.JournalEntries.Add(reversal);
        await context.SaveChangesAsync(cancellationToken);
        var accountIds = original.Lines.Select(x => x.AccountId).Distinct().ToList();
        var accounts = await context.Accounts
            .Where(x => x.TenantId == unitOfWork.TenantId && accountIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        var dto = ToEntryDto(reversal, accounts);
        await new AuditService().RecordAsync(
            unitOfWork,
            actor,
            "accounting.journal.reversed",
            "journal_entry",
            reversal.Id,
            before: null,
            after: dto,
            command.CorrelationId,
            cancellationToken);
        await new OutboxWriter().EnqueueAsync(
            unitOfWork,
            "ledger.journal.posted",
            new { journalEntry = dto },
            command.CorrelationId,
            cancellationToken);
        await IdempotencyService.CompleteAsync(unitOfWork, lease, dto, 201, cancellationToken);
        return dto;
    }

    public async Task<JournalEntryDto?> GetJournalEntryAsync(
        IUnitOfWork unitOfWork,
        Guid entryId,
        CancellationToken cancellationToken = default)
    {
        await using var context = Context(unitOfWork);
        var entry = await context.JournalEntries
            .AsNoTracking()
            .Include(x => x.Lines)
            .SingleOrDefaultAsync(
                x => x.TenantId == unitOfWork.TenantId && x.Id == entryId,
                cancellationToken);
        if (entry is null)
        {
            return null;
        }

        var accountIds = entry.Lines.Select(x => x.AccountId).Distinct().ToList();
        var accounts = await context.Accounts
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && accountIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return ToEntryDto(entry, accounts);
    }

    public async Task<IReadOnlyList<TrialBalanceRowDto>> GetTrialBalanceAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        DateOnly? fromDate = null,
        DateOnly? toDate = null,
        CancellationToken cancellationToken = default)
    {
        if (fromDate.HasValue && toDate.HasValue && toDate < fromDate)
        {
            throw new DomainException("LEDGER_TRIAL_BALANCE_RANGE_INVALID");
        }

        await using var context = Context(unitOfWork);
        var entryQuery = context.JournalEntries
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && x.CompanyId == companyId);
        if (fromDate.HasValue)
        {
            entryQuery = entryQuery.Where(x => x.EntryDate >= fromDate.Value);
        }

        if (toDate.HasValue)
        {
            entryQuery = entryQuery.Where(x => x.EntryDate <= toDate.Value);
        }

        var entryIds = await entryQuery.Select(x => x.Id).ToListAsync(cancellationToken);
        if (entryIds.Count == 0)
        {
            return [];
        }

        var lines = await context.JournalLines
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && entryIds.Contains(x.JournalEntryId))
            .ToListAsync(cancellationToken);
        var accountIds = lines.Select(x => x.AccountId).Distinct().ToList();
        var accounts = await context.Accounts
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId && accountIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, cancellationToken);
        return lines
            .GroupBy(x => x.AccountId)
            .Select(group =>
            {
                var account = accounts[group.Key];
                var debit = Money.Round(group.Sum(x => x.Debit), LedgerMath.MoneyScale);
                var credit = Money.Round(group.Sum(x => x.Credit), LedgerMath.MoneyScale);
                return new TrialBalanceRowDto(
                    account.Id,
                    account.Code,
                    account.Name,
                    account.AccountType,
                    debit,
                    credit,
                    Money.Round(debit - credit, LedgerMath.MoneyScale));
            })
            .OrderBy(x => x.Code)
            .ToList();
    }

    private static async Task<AccountingPeriod> LockOpenPeriodAsync(
        LedgerDbContext context,
        IUnitOfWork unitOfWork,
        Guid companyId,
        DateOnly entryDate,
        CancellationToken cancellationToken)
    {
        var periodId = await context.Periods
            .AsNoTracking()
            .Where(x => x.TenantId == unitOfWork.TenantId
                        && x.CompanyId == companyId
                        && x.StartDate <= entryDate
                        && x.EndDate >= entryDate)
            .Select(x => (Guid?)x.Id)
            .SingleOrDefaultAsync(cancellationToken)
            ?? throw new DomainException("LEDGER_PERIOD_NOT_FOUND");
        await LockSourceAsync(
            unitOfWork,
            $"accounting-period|{periodId:D}",
            cancellationToken);
        var period = await context.Periods
            .FromSqlInterpolated(
                $"""
                 SELECT *
                 FROM accounting.periods
                 WHERE tenant_id = {unitOfWork.TenantId}
                   AND id = {periodId}
                 FOR UPDATE
                 """)
            .SingleAsync(cancellationToken);
        if (period.Status != "open")
        {
            throw new DomainException("LEDGER_PERIOD_CLOSED");
        }

        return period;
    }

    private async Task EnsureCompanyAsync(
        IUnitOfWork unitOfWork,
        Guid companyId,
        CancellationToken cancellationToken)
    {
        _ = await _administration.GetCompanyAsync(unitOfWork, companyId, cancellationToken)
            ?? throw new DomainException("LEDGER_COMPANY_NOT_FOUND");
    }

    private static LedgerDbContext Context(IUnitOfWork unitOfWork)
    {
        var context = new LedgerDbContext(unitOfWork.OptionsFor<LedgerDbContext>("accounting"));
        unitOfWork.Enlist(context);
        return context;
    }

    private static async Task LockSourceAsync(
        IUnitOfWork unitOfWork,
        string key,
        CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            "SELECT pg_advisory_xact_lock(hashtextextended(@key, 0))",
            unitOfWork.Connection,
            unitOfWork.Transaction);
        command.Parameters.AddWithValue("key", $"{unitOfWork.TenantId:D}|{key}");
        await command.ExecuteScalarAsync(cancellationToken);
    }

    private static LedgerCompanySettingsDto ToSettingsDto(LedgerCompanySettings settings)
        => new(
            settings.CompanyId,
            settings.FunctionalCurrency,
            settings.AccountingEnabled,
            settings.Version);

    private static LedgerAccountDto ToAccountDto(LedgerAccount account)
        => new(
            account.Id,
            account.CompanyId,
            account.Code,
            account.Name,
            account.AccountType,
            account.ParentAccountId,
            account.IsPostable,
            account.IsActive,
            account.Version);

    private static AccountingPeriodDto ToPeriodDto(AccountingPeriod period)
        => new(
            period.Id,
            period.CompanyId,
            period.Name,
            period.StartDate,
            period.EndDate,
            period.Status,
            period.Version);

    private static JournalEntryDto ToEntryDto(
        JournalEntry entry,
        IReadOnlyDictionary<Guid, LedgerAccount> accounts)
        => new(
            entry.Id,
            entry.CompanyId,
            entry.PeriodId,
            entry.FiscalYear,
            entry.Number,
            entry.EntryDate,
            entry.Description,
            entry.Currency,
            entry.EntryType,
            entry.Status,
            entry.ReversesEntryId,
            entry.PostingKey,
            entry.CreatedBy,
            entry.CreatedAt,
            entry.Lines
                .Select(line =>
                {
                    var account = accounts[line.AccountId];
                    return new JournalLineDto(
                        line.Id,
                        line.AccountId,
                        account.Code,
                        account.Name,
                        line.Debit,
                        line.Credit);
                })
                .ToList());
}
