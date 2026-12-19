using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Sales;

public sealed class Quote
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "draft";
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "VES";
    public Guid? WarehouseId { get; set; }
    public DateTimeOffset? TaxPoint { get; set; }
    public string TaxValidationStatus { get; set; } = "NOT_CALCULATED";
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<QuoteLine> Lines { get; set; } = [];
}

public sealed class QuoteLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid QuoteId { get; set; }
    public Guid ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public int LineNumber { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CategoryCode { get; set; }
    public string TaxesJson { get; set; } = "[]";
    public decimal TaxTotal { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class Order
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public Guid QuoteId { get; set; }
    public string Number { get; set; } = string.Empty;
    public string Status { get; set; } = "confirmed";
    public decimal Subtotal { get; set; }
    public decimal TaxTotal { get; set; }
    public decimal Total { get; set; }
    public string Currency { get; set; } = "VES";
    public Guid? WarehouseId { get; set; }
    public DateTimeOffset? TaxPoint { get; set; }
    public string TaxValidationStatus { get; set; } = "NOT_CALCULATED";
    public Guid? TaxSnapshotId { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<OrderLine> Lines { get; set; } = [];
}

public sealed class OrderLine
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public Guid ItemId { get; set; }
    public string Description { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public int LineNumber { get; set; }
    public decimal DiscountAmount { get; set; }
    public string? CategoryCode { get; set; }
    public string TaxesJson { get; set; } = "[]";
    public decimal TaxTotal { get; set; }
    public decimal LineTotal { get; set; }
}

public sealed class CustomerCreditProfile
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid CompanyId { get; set; }
    public Guid PartyId { get; set; }
    public string Currency { get; set; } = "VES";
    public decimal CreditLimit { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class OrderReservation
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid OrderId { get; set; }
    public Guid OrderLineId { get; set; }
    public Guid ReservationId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ItemId { get; set; }
    public decimal Quantity { get; set; }
    public string Status { get; set; } = "active";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? ReleasedAt { get; set; }
}

public sealed class SalesDbContext : DbContext
{
    public SalesDbContext(DbContextOptions<SalesDbContext> options) : base(options)
    {
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }

    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<CustomerCreditProfile> CustomerCreditProfiles => Set<CustomerCreditProfile>();
    public DbSet<OrderReservation> OrderReservations => Set<OrderReservation>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Quote>(entity =>
        {
            entity.ToTable("quotes", "sales");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.TaxPoint).HasColumnName("tax_point");
            entity.Property(x => x.TaxValidationStatus).HasColumnName("tax_validation_status").HasMaxLength(64);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => x.QuoteId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<QuoteLine>(entity =>
        {
            entity.ToTable("quote_lines", "sales");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.QuoteId).HasColumnName("quote_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.TaxRate).HasColumnName("tax_rate").HasPrecision(9, 6);
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasPrecision(19, 4);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.TaxesJson).HasColumnName("taxes_json").HasDefaultValue("[]");
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(19, 4);
        });

        modelBuilder.Entity<Order>(entity =>
        {
            entity.ToTable("orders", "sales");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.QuoteId).HasColumnName("quote_id");
            entity.Property(x => x.Number).HasColumnName("number").HasMaxLength(48);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(24);
            entity.Property(x => x.Subtotal).HasColumnName("subtotal").HasPrecision(19, 4);
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.Total).HasColumnName("total").HasPrecision(19, 4);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.TaxPoint).HasColumnName("tax_point");
            entity.Property(x => x.TaxValidationStatus).HasColumnName("tax_validation_status").HasMaxLength(64);
            entity.Property(x => x.TaxSnapshotId).HasColumnName("tax_snapshot_id");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.Number }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.QuoteId }).IsUnique();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasMany(x => x.Lines)
                .WithOne()
                .HasForeignKey(x => x.OrderId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<OrderLine>(entity =>
        {
            entity.ToTable("order_lines", "sales");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Description).HasColumnName("description").HasMaxLength(240);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 4);
            entity.Property(x => x.TaxRate).HasColumnName("tax_rate").HasPrecision(9, 6);
            entity.Property(x => x.LineNumber).HasColumnName("line_number");
            entity.Property(x => x.DiscountAmount).HasColumnName("discount_amount").HasPrecision(19, 4);
            entity.Property(x => x.CategoryCode).HasColumnName("category_code").HasMaxLength(64);
            entity.Property(x => x.TaxesJson).HasColumnName("taxes_json").HasDefaultValue("[]");
            entity.Property(x => x.TaxTotal).HasColumnName("tax_total").HasPrecision(19, 4);
            entity.Property(x => x.LineTotal).HasColumnName("line_total").HasPrecision(19, 4);
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
        });

        modelBuilder.Entity<CustomerCreditProfile>(entity =>
        {
            entity.ToTable("customer_credit_profiles", "sales", table =>
            {
                table.HasCheckConstraint("ck_customer_credit_profiles_limit", "credit_limit >= 0");
                table.HasCheckConstraint("ck_customer_credit_profiles_currency", "currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CompanyId).HasColumnName("company_id");
            entity.Property(x => x.PartyId).HasColumnName("party_id");
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3);
            entity.Property(x => x.CreditLimit).HasColumnName("credit_limit").HasPrecision(19, 4);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => new { x.TenantId, x.CompanyId, x.PartyId, x.Currency }).IsUnique();
        });

        modelBuilder.Entity<OrderReservation>(entity =>
        {
            entity.ToTable("order_reservations", "sales", table =>
            {
                table.HasCheckConstraint("ck_order_reservations_quantity", "quantity > 0");
                table.HasCheckConstraint("ck_order_reservations_status", "status IN ('active','released')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.OrderId).HasColumnName("order_id");
            entity.Property(x => x.OrderLineId).HasColumnName("order_line_id");
            entity.Property(x => x.ReservationId).HasColumnName("reservation_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.ReleasedAt).HasColumnName("released_at");
            entity.HasIndex(x => new { x.TenantId, x.OrderLineId }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.OrderId, x.Status });
            entity.HasOne<Order>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.OrderId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<OrderLine>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.OrderLineId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
