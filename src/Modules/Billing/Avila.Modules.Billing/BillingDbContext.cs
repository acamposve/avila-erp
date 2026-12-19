using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Billing;

public sealed class InvoiceDraft
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid OrderId { get; set; }
    public Guid PartyId { get; set; }
    public string Status { get; set; } = "draft";
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "VES";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<InvoiceDraftLine> Lines { get; set; } = [];
}

public sealed class InvoiceDraftLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid InvoiceDraftId { get; set; }
    public Guid ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class BillingDbContext : DbContext
{
    public BillingDbContext(DbContextOptions<BillingDbContext> options) : base(options)
    {
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }

    public DbSet<InvoiceDraft> InvoiceDrafts => Set<InvoiceDraft>();
    public DbSet<InvoiceDraftLine> InvoiceDraftLines => Set<InvoiceDraftLine>();
    public DbSet<TaxRuleVersion> TaxRuleVersions => Set<TaxRuleVersion>();
    public DbSet<TaxSnapshot> TaxSnapshots => Set<TaxSnapshot>();
    public DbSet<TaxSnapshotLine> TaxSnapshotLines => Set<TaxSnapshotLine>();
    public DbSet<TaxSnapshotTax> TaxSnapshotTaxes => Set<TaxSnapshotTax>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<InvoiceDraft>(entity =>
        {
            entity.ToTable("invoice_drafts", "billing");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.OrderId }).IsUnique();
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => x.InvoiceDraftId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InvoiceDraftLine>(entity =>
        {
            entity.ToTable("invoice_draft_lines", "billing");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.InvoiceDraftId).HasColumnName("invoice_draft_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.TaxRate).HasColumnName("tax_rate").HasPrecision(9, 6);
            entity.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(19, 4);
        });

        modelBuilder.Entity<TaxRuleVersion>(entity =>
        {
            entity.ToTable("tax_rule_versions", "billing", table =>
            {
                table.HasCheckConstraint("ck_tax_rules_rate", "rate >= 0");
                table.HasCheckConstraint(
                    "ck_tax_rules_exempt_rate",
                    "NOT is_exempt OR rate = 0");
                table.HasCheckConstraint(
                    "ck_tax_rules_effective_range",
                    "effective_to IS NULL OR effective_to > effective_from");
                table.HasCheckConstraint(
                    "ck_tax_rules_validation_status",
                    "validation_status IN ('PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE','VERIFICADA')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.TaxType).HasColumnName("tax_type").HasMaxLength(64);
            entity.Property(x => x.TaxCode).HasColumnName("tax_code").HasMaxLength(64);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.Rate).HasColumnName("rate").HasPrecision(9, 6);
            entity.Property(x => x.IsExempt).HasColumnName("is_exempt");
            entity.Property(x => x.LegalSource).HasColumnName("legal_source").HasMaxLength(400);
            entity.Property(x => x.ValidationStatus).HasColumnName("validation_status").HasMaxLength(80);
            entity.Property(x => x.EffectiveFrom).HasColumnName("effective_from");
            entity.Property(x => x.EffectiveTo).HasColumnName("effective_to");
            entity.Property(x => x.VersionNumber).HasColumnName("version_number");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new
            {
                x.TenantId,
                x.TaxType,
                x.TaxCode,
                x.CategoryCode,
                x.VersionNumber
            }).IsUnique();
            entity.HasIndex(x => new
            {
                x.TenantId,
                x.TaxType,
                x.TaxCode,
                x.CategoryCode,
                x.EffectiveFrom
            }).IsUnique();
        });

        modelBuilder.Entity<TaxSnapshot>(entity =>
        {
            entity.ToTable("tax_snapshots", "billing", table =>
            {
                table.HasCheckConstraint(
                    "ck_tax_snapshots_currency",
                    "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_tax_snapshots_subtotal", "subtotal >= 0");
                table.HasCheckConstraint("ck_tax_snapshots_tax_total", "tax_total >= 0");
                table.HasCheckConstraint("ck_tax_snapshots_total", "total = subtotal + tax_total");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.DocumentType).HasColumnName("document_type").HasMaxLength(60);
            entity.Property(x => x.DocumentId).HasColumnName("document_id");
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.TaxPoint).HasColumnName("tax_point");
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.ValidationStatus).HasColumnName("validation_status").HasMaxLength(80);
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.DocumentType, x.DocumentId }).IsUnique();
        });

        modelBuilder.Entity<TaxSnapshotLine>(entity =>
        {
            entity.ToTable("tax_snapshot_lines", "billing", table =>
            {
                table.HasCheckConstraint("ck_tax_snapshot_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_tax_snapshot_lines_unit_price", "unit_price >= 0");
                table.HasCheckConstraint("ck_tax_snapshot_lines_discount", "discount_amount >= 0");
                table.HasCheckConstraint("ck_tax_snapshot_lines_base", "base_amount >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.SnapshotId).HasColumnName("snapshot_id");
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasPrecision(19, 4);
            entity.Property(x => x.BaseAmount).HasColumnName("base_amount").HasPrecision(19, 4);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.SnapshotId, x.LineNumber }).IsUnique();
            entity.HasOne<TaxSnapshot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.SnapshotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TaxSnapshotTax>(entity =>
        {
            entity.ToTable("tax_snapshot_taxes", "billing", table =>
            {
                table.HasCheckConstraint("ck_tax_snapshot_taxes_rate", "rate >= 0");
                table.HasCheckConstraint(
                    "ck_tax_snapshot_taxes_exempt_rate",
                    "NOT is_exempt OR rate = 0");
                table.HasCheckConstraint("ck_tax_snapshot_taxes_base", "taxable_base >= 0");
                table.HasCheckConstraint("ck_tax_snapshot_taxes_amount", "tax_amount >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.SnapshotId).HasColumnName("snapshot_id");
            entity.Property(x => x.LineId).HasColumnName("line_id");
            entity.Property(x => x.TaxType).HasColumnName("tax_type").HasMaxLength(64);
            entity.Property(x => x.TaxCode).HasColumnName("tax_code").HasMaxLength(64);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.RuleVersionId).HasColumnName("rule_version_id");
            entity.Property(x => x.RuleVersionNumber).HasColumnName("rule_version_number");
            entity.Property(x => x.Rate).HasColumnName("rate").HasPrecision(9, 6);
            entity.Property(x => x.IsExempt).HasColumnName("is_exempt");
            entity.Property(x => x.TaxableBase).HasColumnName("taxable_base").HasPrecision(19, 4);
            entity.Property(x => x.TaxAmount).HasColumnName("tax_amount").HasPrecision(19, 4);
            entity.Property(x => x.LegalSource).HasColumnName("legal_source").HasMaxLength(400);
            entity.Property(x => x.ValidationStatus).HasColumnName("validation_status").HasMaxLength(80);
            entity.HasIndex(x => new
            {
                x.TenantId,
                x.SnapshotId,
                x.LineId,
                x.TaxType,
                x.TaxCode
            }).IsUnique();
            entity.HasOne<TaxSnapshotLine>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.LineId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaxRuleVersion>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.RuleVersionId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
