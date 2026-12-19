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
    public Guid? LotId { get; set; }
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
    public DbSet<UomConversion> UomConversions => Set<UomConversion>();
    public DbSet<StockLot> StockLots => Set<StockLot>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<ReorderPoint> ReorderPoints => Set<ReorderPoint>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferLine> StockTransferLines => Set<StockTransferLine>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockCount> StockCounts => Set<StockCount>();
    public DbSet<StockCountLine> StockCountLines => Set<StockCountLine>();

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
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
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
            entity.Property(x => x.LotId).HasColumnName("lot_id");
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId, x.SourceLineId, x.MovementType })
                .IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.WarehouseId, x.ItemId, x.BusinessDate, x.OccurredAt });
            entity.HasOne<StockBalance>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.WarehouseId, x.ItemId })
                .HasPrincipalKey(x => new { x.TenantId, x.WarehouseId, x.ItemId })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<StockLot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.LotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UomConversion>(entity =>
        {
            entity.ToTable("uom_conversions", "inventory", table =>
            {
                table.HasCheckConstraint("ck_uom_conversions_factor", "factor > 0");
                table.HasCheckConstraint(
                    "ck_uom_conversions_distinct",
                    "from_unit_of_measure_id <> to_unit_of_measure_id");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.FromUnitOfMeasureId).HasColumnName("from_unit_of_measure_id");
            entity.Property(x => x.ToUnitOfMeasureId).HasColumnName("to_unit_of_measure_id");
            entity.Property(x => x.Factor).HasColumnName("factor").HasPrecision(19, 6);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.FromUnitOfMeasureId, x.ToUnitOfMeasureId })
                .IsUnique();
            entity.HasOne<UnitOfMeasure>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.FromUnitOfMeasureId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<UnitOfMeasure>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ToUnitOfMeasureId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockLot>(entity =>
        {
            entity.ToTable("stock_lots", "inventory");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.LotNumber).HasColumnName("lot_number").HasMaxLength(64);
            entity.Property(x => x.ExpiresOn).HasColumnName("expires_on").HasColumnType("date");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.ItemId, x.LotNumber }).IsUnique();
            entity.HasOne<Item>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ItemId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ReorderPoint>(entity =>
        {
            entity.ToTable("reorder_points", "inventory", table =>
            {
                table.HasCheckConstraint(
                    "ck_reorder_points_minimum",
                    "minimum_quantity >= 0");
                table.HasCheckConstraint(
                    "ck_reorder_points_maximum",
                    "maximum_quantity >= minimum_quantity");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.MinimumQuantity).HasColumnName("minimum_quantity").HasPrecision(19, 6);
            entity.Property(x => x.MaximumQuantity).HasColumnName("maximum_quantity").HasPrecision(19, 6);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at");
            entity.HasIndex(x => new { x.TenantId, x.WarehouseId, x.ItemId }).IsUnique();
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

        modelBuilder.Entity<StockReservation>(entity =>
        {
            entity.ToTable("stock_reservations", "inventory", table =>
            {
                table.HasCheckConstraint("ck_stock_reservations_quantity", "quantity > 0");
                table.HasCheckConstraint(
                    "ck_stock_reservations_status",
                    "status IN ('active','released')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.SourceLineId).HasColumnName("source_line_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.Property(x => x.ReleasedAt).HasColumnName("released_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId, x.SourceLineId }).IsUnique();
            entity.HasIndex(x => new { x.TenantId, x.WarehouseId, x.ItemId, x.Status });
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

        modelBuilder.Entity<StockTransfer>(entity =>
        {
            entity.ToTable("stock_transfers", "inventory", table =>
            {
                table.HasCheckConstraint(
                    "ck_stock_transfers_warehouses",
                    "from_warehouse_id <> to_warehouse_id");
                table.HasCheckConstraint(
                    "ck_stock_transfers_status",
                    "status IN ('posted')");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.FromWarehouseId).HasColumnName("from_warehouse_id");
            entity.Property(x => x.ToWarehouseId).HasColumnName("to_warehouse_id");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.BusinessDate).HasColumnName("business_date").HasColumnType("date");
            entity.Property(x => x.OccurredAt).HasColumnName("occurred_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
            entity.HasOne<Warehouse>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.FromWarehouseId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Warehouse>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ToWarehouseId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockTransferLine>(entity =>
        {
            entity.ToTable("stock_transfer_lines", "inventory", table =>
            {
                table.HasCheckConstraint("ck_stock_transfer_lines_quantity", "quantity > 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.TransferId).HasColumnName("transfer_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.LotId).HasColumnName("lot_id");
            entity.Property(x => x.Quantity).HasColumnName("quantity").HasPrecision(19, 6);
            entity.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 6);
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.Property(x => x.SourceLineId).HasColumnName("source_line_id");
            entity.Property(x => x.FromBalanceAfter).HasColumnName("from_balance_after").HasPrecision(19, 6);
            entity.Property(x => x.ToBalanceAfter).HasColumnName("to_balance_after").HasPrecision(19, 6);
            entity.Property(x => x.ToAverageCostAfter).HasColumnName("to_average_cost_after").HasPrecision(19, 6);
            entity.HasOne<StockTransfer>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.TransferId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Item>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ItemId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<StockLot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.LotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockAdjustment>(entity =>
        {
            entity.ToTable("stock_adjustments", "inventory", table =>
            {
                table.HasCheckConstraint("ck_stock_adjustments_quantity", "quantity_delta <> 0");
                table.HasCheckConstraint("ck_stock_adjustments_unit_cost", "unit_cost >= 0");
                table.HasCheckConstraint("ck_stock_adjustments_total_cost", "total_cost >= 0");
                table.HasCheckConstraint(
                    "ck_stock_adjustments_status",
                    "status IN ('pending','approved','rejected','posted')");
                table.HasCheckConstraint(
                    "ck_stock_adjustments_currency",
                    "currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.LotId).HasColumnName("lot_id");
            entity.Property(x => x.QuantityDelta).HasColumnName("quantity_delta").HasPrecision(19, 6);
            entity.Property(x => x.UnitCost).HasColumnName("unit_cost").HasPrecision(19, 6);
            entity.Property(x => x.TotalCost).HasColumnName("total_cost").HasPrecision(19, 4);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsFixedLength();
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500);
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.ApprovalRequestId).HasColumnName("approval_request_id");
            entity.Property(x => x.RequestedBy).HasColumnName("requested_by");
            entity.Property(x => x.DecidedBy).HasColumnName("decided_by");
            entity.Property(x => x.DecidedAt).HasColumnName("decided_at");
            entity.Property(x => x.PostedAt).HasColumnName("posted_at");
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.BusinessDate).HasColumnName("business_date").HasColumnType("date");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at");
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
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
            entity.HasOne<StockLot>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.LotId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockCount>(entity =>
        {
            entity.ToTable("stock_counts", "inventory", table =>
            {
                table.HasCheckConstraint(
                    "ck_stock_counts_status",
                    "status IN ('open','posted')");
                table.HasCheckConstraint(
                    "ck_stock_counts_currency",
                    "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.WarehouseId).HasColumnName("warehouse_id");
            entity.Property(x => x.Status).HasColumnName("status").HasMaxLength(16);
            entity.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(500);
            entity.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsFixedLength();
            entity.Property(x => x.SourceType).HasColumnName("source_type").HasMaxLength(64);
            entity.Property(x => x.SourceId).HasColumnName("source_id");
            entity.Property(x => x.CorrelationId).HasColumnName("correlation_id").HasMaxLength(120);
            entity.Property(x => x.BusinessDate).HasColumnName("business_date").HasColumnType("date");
            entity.Property(x => x.OpenedAt).HasColumnName("opened_at");
            entity.Property(x => x.PostedAt).HasColumnName("posted_at");
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasAlternateKey(x => new { x.TenantId, x.Id });
            entity.HasIndex(x => new { x.TenantId, x.SourceType, x.SourceId }).IsUnique();
            entity.HasOne<Warehouse>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.WarehouseId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StockCountLine>(entity =>
        {
            entity.ToTable("stock_count_lines", "inventory", table =>
            {
                table.HasCheckConstraint(
                    "ck_stock_count_lines_expected",
                    "expected_quantity >= 0");
                table.HasCheckConstraint(
                    "ck_stock_count_lines_counted",
                    "counted_quantity IS NULL OR counted_quantity >= 0");
            });
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.TenantId).HasColumnName("tenant_id");
            entity.Property(x => x.CountId).HasColumnName("count_id");
            entity.Property(x => x.ItemId).HasColumnName("item_id");
            entity.Property(x => x.ExpectedQuantity).HasColumnName("expected_quantity").HasPrecision(19, 6);
            entity.Property(x => x.CountedQuantity).HasColumnName("counted_quantity").HasPrecision(19, 6);
            entity.Property(x => x.VarianceQuantity).HasColumnName("variance_quantity").HasPrecision(19, 6);
            entity.Property(x => x.Version).HasColumnName("version").IsConcurrencyToken();
            entity.HasIndex(x => new { x.TenantId, x.CountId, x.ItemId }).IsUnique();
            entity.HasOne<StockCount>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.CountId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<Item>()
                .WithMany()
                .HasForeignKey(x => new { x.TenantId, x.ItemId })
                .HasPrincipalKey(x => new { x.TenantId, x.Id })
                .OnDelete(DeleteBehavior.Restrict);
        });
    }
}
