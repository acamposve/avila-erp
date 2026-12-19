using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryStockLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddUniqueConstraint(
                name: "AK_warehouses_tenant_id_id",
                schema: "inventory",
                table: "warehouses",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_items_tenant_id_id",
                schema: "inventory",
                table: "items",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "stock_balances",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    reserved = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    average_cost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    allow_negative = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_balances", x => x.id);
                    table.UniqueConstraint("AK_stock_balances_tenant_id_warehouse_id_item_id", x => new { x.tenant_id, x.warehouse_id, x.item_id });
                    table.CheckConstraint("ck_stock_balances_average_cost", "average_cost >= 0");
                    table.CheckConstraint("ck_stock_balances_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_stock_balances_quantity", "quantity >= 0 OR allow_negative");
                    table.CheckConstraint("ck_stock_balances_reserved", "reserved >= 0");
                    table.ForeignKey(
                        name: "FK_stock_balances_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_balances_warehouses_tenant_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_movements",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    movement_type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    balance_after = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    average_cost_after = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_movements", x => x.id);
                    table.CheckConstraint("ck_stock_movements_average_cost", "average_cost_after >= 0");
                    table.CheckConstraint("ck_stock_movements_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_stock_movements_quantity", "quantity <> 0");
                    table.CheckConstraint("ck_stock_movements_total_cost", "total_cost = round(quantity * unit_cost, 4)");
                    table.CheckConstraint("ck_stock_movements_unit_cost", "unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_stock_movements_stock_balances_tenant_id_warehouse_id_item_~",
                        columns: x => new { x.tenant_id, x.warehouse_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "stock_balances",
                        principalColumns: new[] { "tenant_id", "warehouse_id", "item_id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_balances_tenant_id_item_id_warehouse_id",
                schema: "inventory",
                table: "stock_balances",
                columns: new[] { "tenant_id", "item_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_source_type_source_id_source_line~",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "tenant_id", "source_type", "source_id", "source_line_id", "movement_type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_warehouse_id_item_id_business_dat~",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "tenant_id", "warehouse_id", "item_id", "business_date", "occurred_at" });

            migrationBuilder.Sql(
                """
                ALTER TABLE inventory.stock_balances ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_balances FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_balances
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_movements ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_movements FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_movements
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION inventory.reject_stock_movement_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'inventory.stock_movements is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER stock_movements_append_only
                    BEFORE UPDATE OR DELETE ON inventory.stock_movements
                    FOR EACH ROW EXECUTE FUNCTION inventory.reject_stock_movement_mutation();

                COMMENT ON TABLE inventory.stock_balances IS
                    'Tenant-scoped physical/reserved stock and moving average cost.';
                COMMENT ON TABLE inventory.stock_movements IS
                    'Immutable stock ledger; corrections are compensating movements.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "stock_movements",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_balances",
                schema: "inventory");

            migrationBuilder.Sql(
                "DROP FUNCTION IF EXISTS inventory.reject_stock_movement_mutation();");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_warehouses_tenant_id_id",
                schema: "inventory",
                table: "warehouses");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_items_tenant_id_id",
                schema: "inventory",
                table: "items");
        }
    }
}
