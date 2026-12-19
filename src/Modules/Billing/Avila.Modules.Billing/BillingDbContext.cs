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


public sealed class Invoice
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public Guid OrderId { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "issued";
    public string Currency { get; set; } = string.Empty;
    public Guid TaxSnapshotId { get; set; }
    public DateTimeOffset TaxPoint { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string TaxValidationStatus { get; set; } = string.Empty;
    public Guid CreatedBy { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<InvoiceLine> Lines { get; set; } = [];
}

public sealed class InvoiceLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid InvoiceId { get; set; }
    public int LineNumber { get; set; }
    public Guid OrderLineId { get; set; }
    public Guid? ReservationId { get; set; }
    public Guid ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CategoryCode { get; set; }
    public decimal BaseAmount { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal TotalAmount { get; set; }
}

public sealed class CreditNote
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public Guid InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "issued";
    public string Currency { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public Guid TaxSnapshotId { get; set; }
    public string TaxValidationStatus { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public Guid CreatedBy { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<CreditNoteLine> Lines { get; set; } = [];
}

public sealed class CreditNoteLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CreditNoteId { get; set; }
    public Guid InvoiceLineId { get; set; }
    public int LineNumber { get; set; }
    public Guid ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal BaseAmount { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal TotalAmount { get; set; }
}

public sealed class DebitNote
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public Guid InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "issued";
    public string Currency { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset TaxPoint { get; set; }
    public Guid TaxSnapshotId { get; set; }
    public string TaxValidationStatus { get; set; } = string.Empty;
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public Guid CreatedBy { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<DebitNoteLine> Lines { get; set; } = [];
}

public sealed class DebitNoteLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid DebitNoteId { get; set; }
    public int LineNumber { get; set; }
    public Guid? ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CategoryCode { get; set; }
    public decimal BaseAmount { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal TotalAmount { get; set; }
}

public sealed class BillingEventConsumption
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public Guid DocumentId { get; set; }
    public string DocumentType { get; set; } = string.Empty;
    public DateTimeOffset ConsumedAt { get; set; } = DateTimeOffset.UtcNow;
}


public sealed class Receivable
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public Guid InvoiceId { get; set; }
    public string InvoiceNumber { get; set; } = string.Empty;
    public Guid? OrderId { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string SourceNumber { get; set; } = string.Empty;
    public Guid? EventId { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateOnly DocumentDate { get; set; }
    public DateOnly? DueDate { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal OriginalAmount { get; set; }
    public decimal OpenAmount { get; set; }
    public string Status { get; set; } = "open";
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReceivableCollection
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public string Currency { get; set; } = string.Empty;
    public DateOnly CollectionDate { get; set; }
    public decimal Amount { get; set; }
    public string Reference { get; set; } = string.Empty;
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public Guid CreatedBy { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public string Status { get; set; } = "posted";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Version { get; set; } = 1;
}

public sealed class ReceivableAllocation
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CollectionId { get; set; }
    public Guid ReceivableId { get; set; }
    public decimal Amount { get; set; }
}

public sealed class ReceivableCreditApplication
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CreditReceivableId { get; set; }
    public Guid TargetReceivableId { get; set; }
    public decimal Amount { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public Guid CreatedBy { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ReceivableEventConsumption
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid EventId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public Guid ReceivableId { get; set; }
    public DateTimeOffset ConsumedAt { get; set; } = DateTimeOffset.UtcNow;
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
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<InvoiceLine> InvoiceLines => Set<InvoiceLine>();
    public DbSet<CreditNote> CreditNotes => Set<CreditNote>();
    public DbSet<CreditNoteLine> CreditNoteLines => Set<CreditNoteLine>();
    public DbSet<DebitNote> DebitNotes => Set<DebitNote>();
    public DbSet<DebitNoteLine> DebitNoteLines => Set<DebitNoteLine>();
    public DbSet<BillingEventConsumption> BillingEventConsumptions => Set<BillingEventConsumption>();
    public DbSet<Receivable> Receivables => Set<Receivable>();
    public DbSet<ReceivableCollection> ReceivableCollections => Set<ReceivableCollection>();
    public DbSet<ReceivableAllocation> ReceivableAllocations => Set<ReceivableAllocation>();
    public DbSet<ReceivableCreditApplication> ReceivableCreditApplications => Set<ReceivableCreditApplication>();
    public DbSet<ReceivableEventConsumption> ReceivableEventConsumptions => Set<ReceivableEventConsumption>();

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

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.ToTable("invoices", "billing", table =>
            {
                table.HasCheckConstraint("ck_invoices_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_invoices_subtotal", "subtotal >= 0");
                table.HasCheckConstraint("ck_invoices_tax_total", "tax_total >= 0");
                table.HasCheckConstraint("ck_invoices_total", "total = subtotal + tax_total");
                table.HasCheckConstraint("ck_invoices_status", "status IN ('issued')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.OrderNumber).HasColumnName("order_number").HasMaxLength(48);
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.TaxSnapshotId).HasColumnName("tax_snapshot_id");
            entity.Property(x => x.TaxPoint).HasColumnName("tax_point");
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.TaxValidationStatus).HasColumnName("tax_validation_status").HasMaxLength(80);
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.OrderId }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasOne<TaxSnapshot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.TaxSnapshotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InvoiceLine>(entity =>
        {
            entity.ToTable("invoice_lines", "billing", table =>
            {
                table.HasCheckConstraint("ck_invoice_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_invoice_lines_amounts", "base_amount >= 0 AND tax_total >= 0 AND total_amount = base_amount + tax_total");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.InvoiceId).HasColumnName("invoice_id");
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.OrderLineId).HasColumnName("order_line_id");
            entity.Property(x => x.ReservationId).HasColumnName("reservation_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasPrecision(19, 4);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.BaseAmount).HasColumnName("base_amount").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.TotalAmount).HasColumnName("total_amount").HasPrecision(19, 4);
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.InvoiceId, x.LineNumber }).IsUnique();
            entity.HasOne<Invoice>()
                .WithMany(x => x.Lines)
                .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CreditNote>(entity =>
        {
            entity.ToTable("credit_notes", "billing", table =>
            {
                table.HasCheckConstraint("ck_credit_notes_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_credit_notes_amounts", "subtotal >= 0 AND tax_total >= 0 AND total = subtotal + tax_total");
                table.HasCheckConstraint("ck_credit_notes_status", "status IN ('issued')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.InvoiceId).HasColumnName("invoice_id");
            entity.Property(x => x.InvoiceNumber).HasColumnName("invoice_number").HasMaxLength(48);
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(300);
            entity.Property(x => x.TaxSnapshotId).HasColumnName("tax_snapshot_id");
            entity.Property(x => x.TaxValidationStatus).HasColumnName("tax_validation_status").HasMaxLength(80);
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasOne<Invoice>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaxSnapshot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.TaxSnapshotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CreditNoteLine>(entity =>
        {
            entity.ToTable("credit_note_lines", "billing", table =>
            {
                table.HasCheckConstraint("ck_credit_note_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_credit_note_lines_amounts", "base_amount >= 0 AND tax_total >= 0 AND total_amount = base_amount + tax_total");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CreditNoteId).HasColumnName("credit_note_id");
            entity.Property(x => x.InvoiceLineId).HasColumnName("invoice_line_id");
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.BaseAmount).HasColumnName("base_amount").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.TotalAmount).HasColumnName("total_amount").HasPrecision(19, 4);
            entity.HasIndex(x => new { x.TenantId, x.CreditNoteId, x.InvoiceLineId }).IsUnique();
            entity.HasOne<CreditNote>()
                .WithMany(x => x.Lines)
                .HasForeignKey(x => new { x.TenantId, x.CreditNoteId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<InvoiceLine>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.InvoiceLineId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DebitNote>(entity =>
        {
            entity.ToTable("debit_notes", "billing", table =>
            {
                table.HasCheckConstraint("ck_debit_notes_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_debit_notes_amounts", "subtotal >= 0 AND tax_total >= 0 AND total = subtotal + tax_total");
                table.HasCheckConstraint("ck_debit_notes_status", "status IN ('issued')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.InvoiceId).HasColumnName("invoice_id");
            entity.Property(x => x.InvoiceNumber).HasColumnName("invoice_number").HasMaxLength(48);
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(300);
            entity.Property(x => x.TaxPoint).HasColumnName("tax_point");
            entity.Property(x => x.TaxSnapshotId).HasColumnName("tax_snapshot_id");
            entity.Property(x => x.TaxValidationStatus).HasColumnName("tax_validation_status").HasMaxLength(80);
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasOne<Invoice>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<TaxSnapshot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.TaxSnapshotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DebitNoteLine>(entity =>
        {
            entity.ToTable("debit_note_lines", "billing", table =>
            {
                table.HasCheckConstraint("ck_debit_note_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_debit_note_lines_amounts", "base_amount >= 0 AND tax_total >= 0 AND total_amount = base_amount + tax_total");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.DebitNoteId).HasColumnName("debit_note_id");
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasPrecision(19, 4);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.BaseAmount).HasColumnName("base_amount").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.TotalAmount).HasColumnName("total_amount").HasPrecision(19, 4);
            entity.HasIndex(x => new { x.TenantId, x.DebitNoteId, x.LineNumber }).IsUnique();
            entity.HasOne<DebitNote>()
                .WithMany(x => x.Lines)
                .HasForeignKey(x => new { x.TenantId, x.DebitNoteId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BillingEventConsumption>(entity =>
        {
            entity.ToTable("billing_event_consumptions", "billing");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.EventId).HasColumnName("event_id");
            entity.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(120);
            entity.Property(x => x.DocumentId).HasColumnName("document_id");
            entity.Property(x => x.DocumentType).HasColumnName("document_type").HasMaxLength(40);
            entity.Property(x => x.ConsumedAt).HasColumnName("consumed_at");
            entity.HasIndex(x => new { x.TenantId, x.EventId }).IsUnique();
        });

        modelBuilder.Entity<Receivable>(entity =>
        {
            entity.ToTable("receivables", "billing", table =>
            {
                table.HasCheckConstraint("ck_receivables_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_receivables_original", "original_amount <> 0");
                table.HasCheckConstraint(
                    "ck_receivables_open",
                    "(original_amount > 0 AND open_amount >= 0 AND open_amount <= original_amount) OR (original_amount < 0 AND open_amount <= 0 AND open_amount >= original_amount)");
                table.HasCheckConstraint("ck_receivables_status", "status IN ('open','partial','settled')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.InvoiceId).HasColumnName("invoice_id");
            entity.Property(x => x.InvoiceNumber).HasColumnName("invoice_number").HasMaxLength(48);
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.SourceNumber).HasColumnName("source_number").HasMaxLength(48);
            entity.Property(x => x.EventId).HasColumnName("event_id");
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.DocumentDate).HasColumnName("document_date").HasColumnType("date");
            entity.Property(x => x.DueDate).HasColumnName("due_date").HasColumnType("date");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(300);
            entity.Property(x => x.OriginalAmount).HasColumnName("original_amount").HasPrecision(19, 4);
            entity.Property(x => x.OpenAmount).HasColumnName("open_amount").HasPrecision(19, 4);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.CompanyId, x.PartyId, x.Status });
            entity.HasIndex(x => new { x.TenantId, x.InvoiceId });
            entity.HasOne<Invoice>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.InvoiceId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReceivableCollection>(entity =>
        {
            entity.ToTable("receivable_collections", "billing", table =>
            {
                table.HasCheckConstraint("ck_receivable_collections_amount", "amount > 0");
                table.HasCheckConstraint("ck_receivable_collections_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_receivable_collections_status", "status IN ('posted')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.CollectionDate).HasColumnName("collection_date").HasColumnType("date");
            entity.Property(x => x.Amount).HasColumnName("amount").HasPrecision(19, 4);
            entity.Property(x => x.Reference).HasColumnName("reference").HasMaxLength(120);
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
        });

        modelBuilder.Entity<ReceivableAllocation>(entity =>
        {
            entity.ToTable("receivable_allocations", "billing", table =>
            {
                table.HasCheckConstraint("ck_receivable_allocations_amount", "amount > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CollectionId).HasColumnName("collection_id");
            entity.Property(x => x.ReceivableId).HasColumnName("receivable_id");
            entity.Property(x => x.Amount).HasColumnName("amount").HasPrecision(19, 4);
            entity.HasIndex(x => new { x.TenantId, x.CollectionId, x.ReceivableId }).IsUnique();
            entity.HasOne<ReceivableCollection>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.CollectionId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Receivable>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ReceivableId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReceivableCreditApplication>(entity =>
        {
            entity.ToTable("receivable_credit_applications", "billing", table =>
            {
                table.HasCheckConstraint("ck_receivable_credit_applications_amount", "amount > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CreditReceivableId).HasColumnName("credit_receivable_id");
            entity.Property(x => x.TargetReceivableId).HasColumnName("target_receivable_id");
            entity.Property(x => x.Amount).HasColumnName("amount").HasPrecision(19, 4);
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CreatedBy).HasColumnName("created_by");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasOne<Receivable>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.CreditReceivableId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Receivable>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.TargetReceivableId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReceivableEventConsumption>(entity =>
        {
            entity.ToTable("receivable_event_consumptions", "billing");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.EventId).HasColumnName("event_id");
            entity.Property(x => x.EventType).HasColumnName("event_type").HasMaxLength(120);
            entity.Property(x => x.ReceivableId).HasColumnName("receivable_id");
            entity.Property(x => x.ConsumedAt).HasColumnName("consumed_at");
            entity.HasIndex(x => new { x.TenantId, x.EventId }).IsUnique();
            entity.HasOne<Receivable>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ReceivableId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
