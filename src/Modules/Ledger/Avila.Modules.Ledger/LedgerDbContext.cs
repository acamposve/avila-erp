using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Ledger;

public sealed class LedgerCompanySettings
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public string FunctionalCurrency { get; set; } = "VES";
    public bool AccountingEnabled { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class LedgerAccount
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string AccountType { get; set; } = string.Empty;
    public Guid? ParentAccountId { get; set; }
    public bool IsPostable { get; set; }
    public bool IsActive { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AccountingPeriod
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public string Name { get; set; } = string.Empty;
    public int FiscalYear { get; set; }
    public DateOnly StartDate { get; set; }
    public DateOnly EndDate { get; set; }
    public string Status { get; set; } = "open";
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class JournalEntry
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PeriodId { get; set; }
    public int FiscalYear { get; set; }
    public string Number { get; set; } = string.Empty;
    public DateOnly EntryDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public string EntryType { get; set; } = "manual";
    public string Status { get; set; } = "posted";
    public string PostingKey { get; set; } = string.Empty;
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public Guid? ReversesEntryId { get; set; }
    public Guid CreatedBy { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<JournalLine> Lines { get; set; } = [];
}

public sealed class JournalLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid JournalEntryId { get; set; }
    public Guid AccountId { get; set; }
    public decimal Debit { get; set; }
    public decimal Credit { get; set; }
}

public sealed class LedgerDbContext : DbContext
{
    public LedgerDbContext(DbContextOptions<LedgerDbContext> options) : base(options)
    {
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }

    public DbSet<LedgerCompanySettings> CompanySettings => Set<LedgerCompanySettings>();
    public DbSet<LedgerAccount> Accounts => Set<LedgerAccount>();
    public DbSet<AccountingPeriod> Periods => Set<AccountingPeriod>();
    public DbSet<JournalEntry> JournalEntries => Set<JournalEntry>();
    public DbSet<JournalLine> JournalLines => Set<JournalLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<LedgerCompanySettings>(entity =>
        {
            entity.ToTable("company_settings", "accounting", table =>
            {
                table.HasCheckConstraint("ck_company_settings_currency", "functional_currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.FunctionalCurrency).HasColumnName("functional_currency").HasMaxLength(3);
            entity.Property(x => x.AccountingEnabled).HasColumnName("accounting_enabled");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => new { x.TenantId, x.CompanyId }).IsUnique();
        });

        modelBuilder.Entity<LedgerAccount>(entity =>
        {
            entity.ToTable("accounts", "accounting", table =>
            {
                table.HasCheckConstraint(
                    "ck_accounts_type",
                    "account_type IN ('asset','liability','equity','revenue','expense','order')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(x => x.AccountType).HasColumnName("account_type").HasMaxLength(16);
            entity.Property(x => x.ParentAccountId).HasColumnName("parent_account_id");
            entity.Property(x => x.IsPostable).HasColumnName("is_postable");
            entity.Property(x => x.IsActive).HasColumnName("is_active");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.CompanyId, x.Code }).IsUnique();
            entity.HasOne<LedgerAccount>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ParentAccountId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AccountingPeriod>(entity =>
        {
            entity.ToTable("periods", "accounting", table =>
            {
                table.HasCheckConstraint("ck_periods_dates", "end_date >= start_date");
                table.HasCheckConstraint("ck_periods_status", "status IN ('open','closed')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(120);
            entity.Property(x => x.FiscalYear).HasColumnName("fiscal_year");
            entity.Property(x => x.StartDate).HasColumnName("start_date").HasColumnType("date");
            entity.Property(x => x.EndDate).HasColumnName("end_date").HasColumnType("date");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.CompanyId, x.StartDate }).IsUnique();
        });

        modelBuilder.Entity<JournalEntry>(entity =>
        {
            entity.ToTable("journal_entries", "accounting", table =>
            {
                table.HasCheckConstraint("ck_journal_entries_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_journal_entries_type", "entry_type IN ('manual','reversal')");
                table.HasCheckConstraint("ck_journal_entries_status", "status IN ('posted')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PeriodId).HasColumnName("period_id");
            entity.Property(x => x.FiscalYear).HasColumnName("fiscal_year");
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.EntryDate).HasColumnName("entry_date").HasColumnType("date");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(300);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.EntryType).HasColumnName("entry_type").HasMaxLength(24);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.PostingKey).HasColumnName("posting_key").HasMaxLength(200);
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.ReversesEntryId).HasColumnName("reverses_entry_id");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.PostingKey }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.CompanyId, x.FiscalYear, x.Number }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.ReversesEntryId })
                .IsUnique()
                .HasFilter("\"reverses_entry_id\" IS NOT NULL");
            entity.HasOne<AccountingPeriod>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.PeriodId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JournalEntry>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ReversesEntryId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<JournalLine>(entity =>
        {
            entity.ToTable("journal_lines", "accounting", table =>
            {
                table.HasCheckConstraint(
                    "ck_journal_lines_sides",
                    "debit >= 0 AND credit >= 0 AND (debit = 0 OR credit = 0) AND (debit > 0 OR credit > 0)");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.JournalEntryId).HasColumnName("journal_entry_id");
            entity.Property(x => x.AccountId).HasColumnName("account_id");
            entity.Property(x => x.Debit).HasColumnName("debit").HasPrecision(19, 4);
            entity.Property(x => x.Credit).HasColumnName("credit").HasPrecision(19, 4);
            entity.HasIndex(x => new { x.TenantId, x.JournalEntryId });
            entity.HasOne<JournalEntry>()
                .WithMany(x => x.Lines)
                .HasForeignKey(x => new { x.TenantId, x.JournalEntryId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<LedgerAccount>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.AccountId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
