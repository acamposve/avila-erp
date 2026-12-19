using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Purchasing;

public sealed class SupplierProfile
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string TaxId { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public string? PaymentTerms { get; set; }
    public bool IsActive { get; set; } = true;
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class PurchaseOrder
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid SupplierId { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "pending_approval";
    public string Currency { get; set; } = string.Empty;
    public DateTimeOffset OrderDate { get; set; }
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public Guid? TaxSnapshotId { get; set; }
    public Guid RequestedBy { get; set; }
    public Guid? ApprovalRequestId { get; set; }
    public Guid? ApprovedBy { get; set; }
    public DateTimeOffset? ApprovedAt { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Version { get; set; } = 1;
    public List<PurchaseOrderLine> Lines { get; set; } = [];
}

public sealed class PurchaseOrderLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public int LineNumber { get; set; }
    public Guid ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    public decimal ConversionFactor { get; set; } = 1m;
    public decimal UnitCost { get; set; }
    public decimal NetUnitCost { get; set; }
    public decimal DiscountAmount { get; set; }
    public decimal LineTotal { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    public decimal ReceivedQuantity { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class GoodsReceipt
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public Guid SupplierId { get; set; }
    public Guid WarehouseId { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "posted";
    public string Currency { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public decimal TotalCost { get; set; }
    public Guid ReceivedBy { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Version { get; set; } = 1;
    public List<GoodsReceiptLine> Lines { get; set; } = [];
}

public sealed class GoodsReceiptLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid GoodsReceiptId { get; set; }
    public Guid PurchaseOrderLineId { get; set; }
    public Guid ItemId { get; set; }
    public Guid? LotId { get; set; }
    public decimal Quantity { get; set; }
    public decimal BaseQuantity { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    public decimal ConversionFactor { get; set; } = 1m;
    public decimal UnitCost { get; set; }
    public decimal BaseUnitCost { get; set; }
    public decimal TotalCost { get; set; }
    public decimal StockTotalCost { get; set; }
    public decimal ReturnedQuantity { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class PurchaseReturn
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PurchaseOrderId { get; set; }
    public Guid SupplierId { get; set; }
    public Guid WarehouseId { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "posted";
    public string Currency { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public decimal TotalCost { get; set; }
    public Guid RequestedBy { get; set; }
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public int Version { get; set; } = 1;
    public List<PurchaseReturnLine> Lines { get; set; } = [];
}

public sealed class PurchaseReturnLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid PurchaseReturnId { get; set; }
    public Guid GoodsReceiptLineId { get; set; }
    public Guid ItemId { get; set; }
    public Guid? LotId { get; set; }
    public decimal Quantity { get; set; }
    public decimal BaseQuantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
}

public sealed class PurchasingDbContext : DbContext
{
    public PurchasingDbContext(DbContextOptions<PurchasingDbContext> options) : base(options)
    {
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }

    public DbSet<SupplierProfile> Suppliers => Set<SupplierProfile>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<GoodsReceipt> GoodsReceipts => Set<GoodsReceipt>();
    public DbSet<GoodsReceiptLine> GoodsReceiptLines => Set<GoodsReceiptLine>();
    public DbSet<PurchaseReturn> PurchaseReturns => Set<PurchaseReturn>();
    public DbSet<PurchaseReturnLine> PurchaseReturnLines => Set<PurchaseReturnLine>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<SupplierProfile>(entity =>
        {
            entity.ToTable("suppliers", "purchasing", table =>
            {
                table.HasCheckConstraint("ck_suppliers_currency", "currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(x => x.TaxId).HasColumnName("tax_id").HasMaxLength(64);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.PaymentTerms).HasColumnName("payment_terms").HasMaxLength(200);
            entity.Property(x => x.IsActive).HasColumnName("is_active");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.TaxId }).IsUnique();
        });

        modelBuilder.Entity<PurchaseOrder>(entity =>
        {
            entity.ToTable("purchase_orders", "purchasing", table =>
            {
                table.HasCheckConstraint(
                    "ck_purchase_orders_status",
                    "status IN ('pending_approval','approved','rejected','partially_received','received')");
                table.HasCheckConstraint("ck_purchase_orders_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint(
                    "ck_purchase_orders_total",
                    "total = subtotal + tax_total");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.SupplierId).HasColumnName("supplier_id");
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(32);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.OrderDate).HasColumnName("order_date");
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.TaxSnapshotId).HasColumnName("tax_snapshot_id");
            entity.Property(x => x.RequestedBy).HasColumnName("requested_by");
            entity.Property(x => x.ApprovalRequestId).HasColumnName("approval_request_id");
            entity.Property(x => x.ApprovedBy).HasColumnName("approved_by");
            entity.Property(x => x.ApprovedAt).HasColumnName("approved_at");
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
            entity.HasOne<SupplierProfile>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.SupplierId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => new { x.TenantId, x.PurchaseOrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PurchaseOrderLine>(entity =>
        {
            entity.ToTable("purchase_order_lines", "purchasing", table =>
            {
                table.HasCheckConstraint("ck_po_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_po_lines_unit_cost", "unit_cost >= 0");
                table.HasCheckConstraint("ck_po_lines_net_unit_cost", "net_unit_cost >= 0");
                table.HasCheckConstraint("ck_po_lines_conversion_factor", "conversion_factor > 0");
                table.HasCheckConstraint("ck_po_lines_discount", "discount_amount >= 0");
                table.HasCheckConstraint("ck_po_lines_received", "received_quantity >= 0");
                table.HasCheckConstraint("ck_po_lines_returned", "returned_quantity >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitOfMeasureId).HasColumnName("unit_of_measure_id");
            entity.Property(x => x.ConversionFactor).HasColumnName("conversion_factor").HasPrecision(19, 6);
            entity.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 4);
            entity.Property(x => x.NetUnitCost).HasColumnName("net_unit_cost").HasPrecision(19, 6);
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasPrecision(19, 4);
            entity.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(19, 4);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.ReceivedQuantity).HasColumnName("received_quantity").HasPrecision(19, 6);
            entity.Property(x => x.ReturnedQuantity).HasColumnName("returned_quantity").HasPrecision(19, 6);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.PurchaseOrderId, x.LineNumber }).IsUnique();
        });

        modelBuilder.Entity<GoodsReceipt>(entity =>
        {
            entity.ToTable("goods_receipts", "purchasing", table =>
            {
                table.HasCheckConstraint("ck_receipts_status", "status IN ('posted')");
                table.HasCheckConstraint("ck_receipts_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_receipts_total", "total_cost >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            entity.Property(x => x.SupplierId).HasColumnName("supplier_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.BusinessDate).HasColumnName("business_date").HasColumnType("date");
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.Property(x => x.ReceivedBy).HasColumnName("received_by");
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
            entity.HasOne<SupplierProfile>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.SupplierId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<PurchaseOrder>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.PurchaseOrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => new { x.TenantId, x.GoodsReceiptId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<GoodsReceiptLine>(entity =>
        {
            entity.ToTable("goods_receipt_lines", "purchasing", table =>
            {
                table.HasCheckConstraint("ck_receipt_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_receipt_lines_base_quantity", "base_quantity > 0");
                table.HasCheckConstraint("ck_receipt_lines_factor", "conversion_factor > 0");
                table.HasCheckConstraint("ck_receipt_lines_unit_cost", "unit_cost >= 0");
                table.HasCheckConstraint("ck_receipt_lines_returned", "returned_quantity >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.GoodsReceiptId).HasColumnName("goods_receipt_id");
            entity.Property(x => x.PurchaseOrderLineId).HasColumnName("purchase_order_line_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.LotId).HasColumnName("lot_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.BaseQuantity).HasColumnName("base_quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitOfMeasureId).HasColumnName("unit_of_measure_id");
            entity.Property(x => x.ConversionFactor).HasColumnName("conversion_factor").HasPrecision(19, 6);
            entity.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 4);
            entity.Property(x => x.BaseUnitCost).HasColumnName("base_unit_cost").HasPrecision(19, 6);
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.Property(x => x.StockTotalCost).HasColumnName("stock_total_cost").HasPrecision(19, 4);
            entity.Property(x => x.ReturnedQuantity).HasColumnName("returned_quantity").HasPrecision(19, 6);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.GoodsReceiptId, x.PurchaseOrderLineId }).IsUnique();
            entity.HasOne<PurchaseOrderLine>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.PurchaseOrderLineId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PurchaseReturn>(entity =>
        {
            entity.ToTable("purchase_returns", "purchasing", table =>
            {
                table.HasCheckConstraint("ck_purchase_returns_status", "status IN ('posted')");
                table.HasCheckConstraint("ck_purchase_returns_currency", "currency ~ '^[A-Z]{3}$'");
                table.HasCheckConstraint("ck_purchase_returns_total", "total_cost >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id");
            entity.Property(x => x.SupplierId).HasColumnName("supplier_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.BusinessDate).HasColumnName("business_date").HasColumnType("date");
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.Property(x => x.RequestedBy).HasColumnName("requested_by");
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
            entity.HasOne<SupplierProfile>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.SupplierId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<PurchaseOrder>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.PurchaseOrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => new { x.TenantId, x.PurchaseReturnId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PurchaseReturnLine>(entity =>
        {
            entity.ToTable("purchase_return_lines", "purchasing", table =>
            {
                table.HasCheckConstraint("ck_return_lines_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_return_lines_base_quantity", "base_quantity > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.PurchaseReturnId).HasColumnName("purchase_return_id");
            entity.Property(x => x.GoodsReceiptLineId).HasColumnName("goods_receipt_line_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.LotId).HasColumnName("lot_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.BaseQuantity).HasColumnName("base_quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 4);
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.PurchaseReturnId, x.GoodsReceiptLineId }).IsUnique();
            entity.HasOne<GoodsReceiptLine>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.GoodsReceiptLineId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
