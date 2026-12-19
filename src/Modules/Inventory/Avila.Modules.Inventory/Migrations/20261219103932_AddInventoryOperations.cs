using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Inventory.Migrations
{
    /// <inheritdoc />
    public partial class AddInventoryOperations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "lot_id",
                schema: "inventory",
                table: "stock_movements",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddUniqueConstraint(
                name: "AK_unit_of_measures_tenant_id_id",
                schema: "inventory",
                table: "unit_of_measures",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "reorder_points",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    minimum_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    maximum_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_reorder_points", x => x.id);
                    table.CheckConstraint("ck_reorder_points_maximum", "maximum_quantity >= minimum_quantity");
                    table.CheckConstraint("ck_reorder_points_minimum", "minimum_quantity >= 0");
                    table.ForeignKey(
                        name: "FK_reorder_points_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_reorder_points_warehouses_tenant_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_counts",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: true),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    opened_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_counts", x => x.id);
                    table.UniqueConstraint("AK_stock_counts_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_stock_counts_currency", "currency IS NULL OR currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_stock_counts_status", "status IN ('open','posted')");
                    table.ForeignKey(
                        name: "FK_stock_counts_warehouses_tenant_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_lots",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    expires_on = table.Column<DateOnly>(type: "date", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_lots", x => x.id);
                    table.UniqueConstraint("AK_stock_lots_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.ForeignKey(
                        name: "FK_stock_lots_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_reservations",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_reservations", x => x.id);
                    table.CheckConstraint("ck_stock_reservations_quantity", "quantity > 0");
                    table.CheckConstraint("ck_stock_reservations_status", "status IN ('active','released')");
                    table.ForeignKey(
                        name: "FK_stock_reservations_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_reservations_warehouses_tenant_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_transfers",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_transfers", x => x.id);
                    table.UniqueConstraint("AK_stock_transfers_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_stock_transfers_status", "status IN ('posted')");
                    table.CheckConstraint("ck_stock_transfers_warehouses", "from_warehouse_id <> to_warehouse_id");
                    table.ForeignKey(
                        name: "FK_stock_transfers_warehouses_tenant_id_from_warehouse_id",
                        columns: x => new { x.tenant_id, x.from_warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfers_warehouses_tenant_id_to_warehouse_id",
                        columns: x => new { x.tenant_id, x.to_warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "uom_conversions",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    from_unit_of_measure_id = table.Column<Guid>(type: "uuid", nullable: false),
                    to_unit_of_measure_id = table.Column<Guid>(type: "uuid", nullable: false),
                    factor = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_uom_conversions", x => x.id);
                    table.CheckConstraint("ck_uom_conversions_distinct", "from_unit_of_measure_id <> to_unit_of_measure_id");
                    table.CheckConstraint("ck_uom_conversions_factor", "factor > 0");
                    table.ForeignKey(
                        name: "FK_uom_conversions_unit_of_measures_tenant_id_from_unit_of_mea~",
                        columns: x => new { x.tenant_id, x.from_unit_of_measure_id },
                        principalSchema: "inventory",
                        principalTable: "unit_of_measures",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_uom_conversions_unit_of_measures_tenant_id_to_unit_of_measu~",
                        columns: x => new { x.tenant_id, x.to_unit_of_measure_id },
                        principalSchema: "inventory",
                        principalTable: "unit_of_measures",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_count_lines",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    count_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    expected_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    counted_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: true),
                    variance_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_count_lines", x => x.id);
                    table.CheckConstraint("ck_stock_count_lines_counted", "counted_quantity IS NULL OR counted_quantity >= 0");
                    table.CheckConstraint("ck_stock_count_lines_expected", "expected_quantity >= 0");
                    table.ForeignKey(
                        name: "FK_stock_count_lines_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_count_lines_stock_counts_tenant_id_count_id",
                        columns: x => new { x.tenant_id, x.count_id },
                        principalSchema: "inventory",
                        principalTable: "stock_counts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_adjustments",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity_delta = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    currency = table.Column<string>(type: "character(3)", fixedLength: true, maxLength: 3, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    approval_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_adjustments", x => x.id);
                    table.CheckConstraint("ck_stock_adjustments_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_stock_adjustments_quantity", "quantity_delta <> 0");
                    table.CheckConstraint("ck_stock_adjustments_status", "status IN ('pending','approved','rejected','posted')");
                    table.CheckConstraint("ck_stock_adjustments_total_cost", "total_cost >= 0");
                    table.CheckConstraint("ck_stock_adjustments_unit_cost", "unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_stock_adjustments_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_adjustments_stock_lots_tenant_id_lot_id",
                        columns: x => new { x.tenant_id, x.lot_id },
                        principalSchema: "inventory",
                        principalTable: "stock_lots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_adjustments_warehouses_tenant_id_warehouse_id",
                        columns: x => new { x.tenant_id, x.warehouse_id },
                        principalSchema: "inventory",
                        principalTable: "warehouses",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "stock_transfer_lines",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    transfer_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    source_line_id = table.Column<Guid>(type: "uuid", nullable: true),
                    from_balance_after = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    to_balance_after = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    to_average_cost_after = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_stock_transfer_lines", x => x.id);
                    table.CheckConstraint("ck_stock_transfer_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_stock_transfer_lines_items_tenant_id_item_id",
                        columns: x => new { x.tenant_id, x.item_id },
                        principalSchema: "inventory",
                        principalTable: "items",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfer_lines_stock_lots_tenant_id_lot_id",
                        columns: x => new { x.tenant_id, x.lot_id },
                        principalSchema: "inventory",
                        principalTable: "stock_lots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_stock_transfer_lines_stock_transfers_tenant_id_transfer_id",
                        columns: x => new { x.tenant_id, x.transfer_id },
                        principalSchema: "inventory",
                        principalTable: "stock_transfers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_stock_movements_tenant_id_lot_id",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "tenant_id", "lot_id" });

            migrationBuilder.CreateIndex(
                name: "IX_reorder_points_tenant_id_item_id",
                schema: "inventory",
                table: "reorder_points",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_reorder_points_tenant_id_warehouse_id_item_id",
                schema: "inventory",
                table: "reorder_points",
                columns: new[] { "tenant_id", "warehouse_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_adjustments_tenant_id_item_id",
                schema: "inventory",
                table: "stock_adjustments",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_adjustments_tenant_id_lot_id",
                schema: "inventory",
                table: "stock_adjustments",
                columns: new[] { "tenant_id", "lot_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_adjustments_tenant_id_source_type_source_id",
                schema: "inventory",
                table: "stock_adjustments",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_adjustments_tenant_id_warehouse_id",
                schema: "inventory",
                table: "stock_adjustments",
                columns: new[] { "tenant_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_lines_tenant_id_count_id_item_id",
                schema: "inventory",
                table: "stock_count_lines",
                columns: new[] { "tenant_id", "count_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_count_lines_tenant_id_item_id",
                schema: "inventory",
                table: "stock_count_lines",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_counts_tenant_id_source_type_source_id",
                schema: "inventory",
                table: "stock_counts",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_counts_tenant_id_warehouse_id",
                schema: "inventory",
                table: "stock_counts",
                columns: new[] { "tenant_id", "warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_lots_tenant_id_item_id_lot_number",
                schema: "inventory",
                table: "stock_lots",
                columns: new[] { "tenant_id", "item_id", "lot_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_reservations_tenant_id_item_id",
                schema: "inventory",
                table: "stock_reservations",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_reservations_tenant_id_source_type_source_id_source_l~",
                schema: "inventory",
                table: "stock_reservations",
                columns: new[] { "tenant_id", "source_type", "source_id", "source_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_reservations_tenant_id_warehouse_id_item_id_status",
                schema: "inventory",
                table: "stock_reservations",
                columns: new[] { "tenant_id", "warehouse_id", "item_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfer_lines_tenant_id_item_id",
                schema: "inventory",
                table: "stock_transfer_lines",
                columns: new[] { "tenant_id", "item_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfer_lines_tenant_id_lot_id",
                schema: "inventory",
                table: "stock_transfer_lines",
                columns: new[] { "tenant_id", "lot_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfer_lines_tenant_id_transfer_id",
                schema: "inventory",
                table: "stock_transfer_lines",
                columns: new[] { "tenant_id", "transfer_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_tenant_id_from_warehouse_id",
                schema: "inventory",
                table: "stock_transfers",
                columns: new[] { "tenant_id", "from_warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_tenant_id_source_type_source_id",
                schema: "inventory",
                table: "stock_transfers",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_stock_transfers_tenant_id_to_warehouse_id",
                schema: "inventory",
                table: "stock_transfers",
                columns: new[] { "tenant_id", "to_warehouse_id" });

            migrationBuilder.CreateIndex(
                name: "IX_uom_conversions_tenant_id_from_unit_of_measure_id_to_unit_o~",
                schema: "inventory",
                table: "uom_conversions",
                columns: new[] { "tenant_id", "from_unit_of_measure_id", "to_unit_of_measure_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_uom_conversions_tenant_id_to_unit_of_measure_id",
                schema: "inventory",
                table: "uom_conversions",
                columns: new[] { "tenant_id", "to_unit_of_measure_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_stock_movements_stock_lots_tenant_id_lot_id",
                schema: "inventory",
                table: "stock_movements",
                columns: new[] { "tenant_id", "lot_id" },
                principalSchema: "inventory",
                principalTable: "stock_lots",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.Sql(
                """
                ALTER TABLE inventory.uom_conversions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.uom_conversions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.uom_conversions
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_lots ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_lots FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_lots
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.reorder_points ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.reorder_points FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.reorder_points
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_reservations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_reservations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_reservations
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_transfers ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_transfers FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_transfers
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_transfer_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_transfer_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_transfer_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_adjustments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_adjustments FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_adjustments
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_counts ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_counts FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_counts
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE inventory.stock_count_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE inventory.stock_count_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON inventory.stock_count_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION inventory.reject_stock_transfer_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'inventory.stock_transfer_rows are append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER stock_transfers_append_only
                    BEFORE UPDATE OR DELETE ON inventory.stock_transfers
                    FOR EACH ROW EXECUTE FUNCTION inventory.reject_stock_transfer_mutation();
                CREATE TRIGGER stock_transfer_lines_append_only
                    BEFORE UPDATE OR DELETE ON inventory.stock_transfer_lines
                    FOR EACH ROW EXECUTE FUNCTION inventory.reject_stock_transfer_mutation();

                CREATE FUNCTION inventory.reject_posted_adjustment_mutation()
                RETURNS trigger AS $$
                BEGIN
                    IF OLD.status = 'posted' THEN
                        RAISE EXCEPTION 'inventory.stock_adjustments posted rows are immutable';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER stock_adjustments_posted_immutable
                    BEFORE UPDATE OR DELETE ON inventory.stock_adjustments
                    FOR EACH ROW EXECUTE FUNCTION inventory.reject_posted_adjustment_mutation();

                CREATE FUNCTION inventory.reject_posted_count_mutation()
                RETURNS trigger AS $$
                BEGIN
                    IF OLD.status = 'posted' THEN
                        RAISE EXCEPTION 'inventory.stock_counts posted rows are immutable';
                    END IF;
                    IF TG_OP = 'DELETE' THEN
                        RETURN OLD;
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER stock_counts_posted_immutable
                    BEFORE UPDATE OR DELETE ON inventory.stock_counts
                    FOR EACH ROW EXECUTE FUNCTION inventory.reject_posted_count_mutation();

                COMMENT ON TABLE inventory.stock_reservations IS
                    'Tenant-scoped reservations; reserved quantity lives on stock_balances.';
                COMMENT ON TABLE inventory.stock_transfers IS
                    'Immutable posted warehouse transfers with append-only lines.';
                COMMENT ON TABLE inventory.stock_adjustments IS
                    'Approved stock adjustments; posted rows are immutable.';
                COMMENT ON TABLE inventory.stock_counts IS
                    'Cycle/physical count snapshots; posted rows are immutable.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_stock_movements_stock_lots_tenant_id_lot_id",
                schema: "inventory",
                table: "stock_movements");

            migrationBuilder.DropTable(
                name: "reorder_points",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_adjustments",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_count_lines",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_reservations",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_transfer_lines",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "uom_conversions",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_counts",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_lots",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "stock_transfers",
                schema: "inventory");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_unit_of_measures_tenant_id_id",
                schema: "inventory",
                table: "unit_of_measures");

            migrationBuilder.DropIndex(
                name: "IX_stock_movements_tenant_id_lot_id",
                schema: "inventory",
                table: "stock_movements");

            migrationBuilder.DropColumn(
                name: "lot_id",
                schema: "inventory",
                table: "stock_movements");

            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS inventory.reject_stock_transfer_mutation();
                DROP FUNCTION IF EXISTS inventory.reject_posted_adjustment_mutation();
                DROP FUNCTION IF EXISTS inventory.reject_posted_count_mutation();
                """);
        }
    }
}
