using Microsoft.EntityFrameworkCore;

namespace Avila.Modules.Inventory;

public sealed class Item
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal TaxRate { get; set; }
    public bool IsService { get; set; }
    public string? TaxClassificationCode { get; set; }
    public Guid? CategoryId { get; set; }
    public Guid? UnitOfMeasureId { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Category
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? ParentCode { get; set; }
    public int Version { get; set; } = 1;
}

public sealed class Warehouse
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Address { get; set; }
    public bool IsActive { get; set; } = true;
    public int Version { get; set; } = 1;
}

public sealed class UnitOfMeasure
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
}

public sealed class ItemVariant
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid ItemId { get; set; }
    public string Sku { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
}

public sealed class BinLocation
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int Version { get; set; } = 1;
}

public sealed class StockBalance
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ItemId { get; set; }
    public decimal Quantity { get; set; }
    public decimal Reserved { get; set; }
    public decimal AverageCost { get; set; }
    public string Currency { get; set; } = string.Empty;
    public bool AllowNegative { get; set; }
    public int Version { get; set; } = 1;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StockMovement
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public Guid WarehouseId { get; set; }
    public Guid ItemId { get; set; }
    public string MovementType { get; set; } = string.Empty;
    public decimal Quantity { get; set; }
    public decimal UnitCost { get; set; }
    public decimal TotalCost { get; set; }
    public decimal BalanceAfter { get; set; }
    public decimal AverageCostAfter { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string SourceType { get; set; } = string.Empty;
    public Guid SourceId { get; set; }
    public Guid SourceLineId { get; set; }
    public string CorrelationId { get; set; } = string.Empty;
    public DateOnly BusinessDate { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class InventoryDbContext : DbContext
{
    public InventoryDbContext(DbContextOptions<InventoryDbContext> options) : base(options)
    {
        Database.AutoTransactionBehavior = AutoTransactionBehavior.Never;
    }

    public DbSet<Item> Items => Set<Item>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<UnitOfMeasure> UnitOfMeasures => Set<UnitOfMeasure>();
    public DbSet<ItemVariant> ItemVariants => Set<ItemVariant>();
    public DbSet<BinLocation> BinLocations => Set<BinLocation>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Item>(entity =>
        {
            entity.ToTable("items", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.Sku).HasColumnName("sku").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(x => x.UnitPrice).HasColumnName("unit_price").HasPrecision(19, 6);
            entity.Property(x => x.TaxRate).HasColumnName("tax_rate").HasPrecision(9, 6);
            entity.Property(x => x.IsService).HasColumnName("is_service");
            entity.Property(x => x.TaxClassificationCode).HasColumnName("tax_classification_code").HasMaxLength(64);
            entity.Property(x => x.CategoryId).HasColumnName("category_id");
            entity.Property(x => x.UnitOfMeasureId).HasColumnName("unit_of_measure_id");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.ToTable("categories", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(x => x.ParentCode).HasColumnName("parent_code").HasMaxLength(64);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.Name }).IsUnique();
        });

        modelBuilder.Entity<Warehouse>(entity =>
        {
            entity.ToTable("warehouses", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(32);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(x => x.Address).HasColumnName("address").HasMaxLength(500);
            entity.Property(x => x.IsActive).HasColumnName("is_active");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
        });

        modelBuilder.Entity<UnitOfMeasure>(entity =>
        {
            entity.ToTable("unit_of_measures", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(16);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<ItemVariant>(entity =>
        {
            entity.ToTable("item_variants", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Sku).HasColumnName("sku").HasMaxLength(64);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(200);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.Sku }).IsUnique();
        });

        modelBuilder.Entity<BinLocation>(entity =>
        {
            entity.ToTable("bin_locations", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.Code).HasColumnName("code").HasMaxLength(32);
            entity.Property(x => x.Name).HasColumnName("name").HasMaxLength(100);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.WarehouseId, x.Code }).IsUnique();
        });

        modelBuilder.Entity<StockBalance>(entity =>
        {
            entity.ToTable("stock_balances", "inventory", table =>
            {
                table.HasCheckConstraint(
                    "ck_stock_balances_quantity",
                    "quantity >= 0 OR allow_negative");
                table.HasCheckConstraint(
                    "ck_stock_balances_reserved",
                    "reserved >= 0");
                table.HasCheckConstraint(
                    "ck_stock_balances_average_cost",
                    "average_cost >= 0");
                table.HasCheckConstraint(
                    "ck_stock_balances_currency",
                    "currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.Reserved).HasColumnName("reserved").HasPrecision(19, 6);
            entity.Property(x => x.AverageCost).HasColumnName("average_cost").HasPrecision(19, 6);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsFixedLength();
            entity.Property(x => x.AllowNegative).HasColumnName("allow_negative");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.WarehouseId, x.ItemId });
            entity.HasIndex(x => new { x.TenantId, x.ItemId, x.WarehouseId });
            entity.HasOne<Warehouse>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.WarehouseId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Item>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ItemId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockMovement>(entity =>
        {
            entity.ToTable("stock_movements", "inventory", table =>
            {
                table.HasCheckConstraint(
                    "ck_stock_movements_quantity",
                    "quantity <> 0");
                table.HasCheckConstraint(
                    "ck_stock_movements_unit_cost",
                    "unit_cost >= 0");
                table.HasCheckConstraint(
                    "ck_stock_movements_total_cost",
                    "total_cost = round(quantity * unit_cost, 4)");
                table.HasCheckConstraint(
                    "ck_stock_movements_average_cost",
                    "average_cost_after >= 0");
                table.HasCheckConstraint(
                    "ck_stock_movements_currency",
                    "currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.MovementType).HasColumnName("movement_type").HasMaxLength(32);
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 6);
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.Property(x => x.BalanceAfter).HasColumnName("balance_after").HasPrecision(19, 6);
            entity.Property(x => x.AverageCostAfter).HasColumnName("average_cost_after").HasPrecision(19, 6);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsFixedLength();
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.SourceLineId).HasColumnName("source_line_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.BusinessDate).HasColumnName("business_date").HasColumnType("date");
            entity.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId, x.SourceLineId, x.MovementType })
                .IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.WarehouseId, x.ItemId, x.BusinessDate, x.OccurredAt });
            entity.HasOne<StockBalance>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.WarehouseId, x.ItemId })
                .HasPrincipalKey(x => new { x.TenantId, x.WarehouseId, x.ItemId })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
