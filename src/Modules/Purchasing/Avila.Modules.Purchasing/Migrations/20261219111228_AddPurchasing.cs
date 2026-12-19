using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Purchasing.Migrations
{
    /// <inheritdoc />
    public partial class AddPurchasing : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "purchasing");

            migrationBuilder.CreateTable(
                name: "purchase_returns",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_returns", x => x.id);
                    table.UniqueConstraint("AK_purchase_returns_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_purchase_returns_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_purchase_returns_status", "status IN ('posted')");
                    table.CheckConstraint("ck_purchase_returns_total", "total_cost >= 0");
                });

            migrationBuilder.CreateTable(
                name: "suppliers",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    tax_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    payment_terms = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_suppliers", x => x.id);
                    table.UniqueConstraint("AK_suppliers_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_suppliers_currency", "currency ~ '^[A-Z]{3}$'");
                });

            migrationBuilder.CreateTable(
                name: "purchase_orders",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    order_date = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_snapshot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    requested_by = table.Column<Guid>(type: "uuid", nullable: false),
                    approval_request_id = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_by = table.Column<Guid>(type: "uuid", nullable: true),
                    approved_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_orders", x => x.id);
                    table.UniqueConstraint("AK_purchase_orders_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_purchase_orders_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_purchase_orders_status", "status IN ('pending_approval','approved','rejected','partially_received','received')");
                    table.CheckConstraint("ck_purchase_orders_total", "total = subtotal + tax_total");
                    table.ForeignKey(
                        name: "FK_purchase_orders_suppliers_tenant_id_supplier_id",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipts",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    business_date = table.Column<DateOnly>(type: "date", nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    received_by = table.Column<Guid>(type: "uuid", nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_goods_receipts", x => x.id);
                    table.UniqueConstraint("AK_goods_receipts_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_receipts_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_receipts_status", "status IN ('posted')");
                    table.CheckConstraint("ck_receipts_total", "total_cost >= 0");
                    table.ForeignKey(
                        name: "FK_goods_receipts_purchase_orders_tenant_id_purchase_order_id",
                        columns: x => new { x.tenant_id, x.purchase_order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_order_lines",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_of_measure_id = table.Column<Guid>(type: "uuid", nullable: true),
                    conversion_factor = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    net_unit_cost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    line_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    category_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    received_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    returned_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_order_lines", x => x.id);
                    table.UniqueConstraint("AK_purchase_order_lines_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_po_lines_conversion_factor", "conversion_factor > 0");
                    table.CheckConstraint("ck_po_lines_discount", "discount_amount >= 0");
                    table.CheckConstraint("ck_po_lines_net_unit_cost", "net_unit_cost >= 0");
                    table.CheckConstraint("ck_po_lines_quantity", "quantity > 0");
                    table.CheckConstraint("ck_po_lines_received", "received_quantity >= 0");
                    table.CheckConstraint("ck_po_lines_returned", "returned_quantity >= 0");
                    table.CheckConstraint("ck_po_lines_unit_cost", "unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_purchase_order_lines_purchase_orders_purchase_order_id",
                        column: x => x.purchase_order_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "goods_receipt_lines",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    goods_receipt_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    base_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_of_measure_id = table.Column<Guid>(type: "uuid", nullable: true),
                    conversion_factor = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    base_unit_cost = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    stock_total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    returned_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_goods_receipt_lines", x => x.id);
                    table.UniqueConstraint("AK_goods_receipt_lines_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_receipt_lines_base_quantity", "base_quantity > 0");
                    table.CheckConstraint("ck_receipt_lines_factor", "conversion_factor > 0");
                    table.CheckConstraint("ck_receipt_lines_quantity", "quantity > 0");
                    table.CheckConstraint("ck_receipt_lines_returned", "returned_quantity >= 0");
                    table.CheckConstraint("ck_receipt_lines_unit_cost", "unit_cost >= 0");
                    table.ForeignKey(
                        name: "FK_goods_receipt_lines_goods_receipts_goods_receipt_id",
                        column: x => x.goods_receipt_id,
                        principalSchema: "purchasing",
                        principalTable: "goods_receipts",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_goods_receipt_lines_purchase_order_lines_tenant_id_purchase~",
                        columns: x => new { x.tenant_id, x.purchase_order_line_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_order_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "purchase_return_lines",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_return_id = table.Column<Guid>(type: "uuid", nullable: false),
                    goods_receipt_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    base_quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total_cost = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_purchase_return_lines", x => x.id);
                    table.UniqueConstraint("AK_purchase_return_lines_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_return_lines_base_quantity", "base_quantity > 0");
                    table.CheckConstraint("ck_return_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_purchase_return_lines_goods_receipt_lines_tenant_id_goods_r~",
                        columns: x => new { x.tenant_id, x.goods_receipt_line_id },
                        principalSchema: "purchasing",
                        principalTable: "goods_receipt_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_purchase_return_lines_purchase_returns_purchase_return_id",
                        column: x => x.purchase_return_id,
                        principalSchema: "purchasing",
                        principalTable: "purchase_returns",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_lines_goods_receipt_id",
                schema: "purchasing",
                table: "goods_receipt_lines",
                column: "goods_receipt_id");

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_lines_tenant_id_goods_receipt_id_purchase_ord~",
                schema: "purchasing",
                table: "goods_receipt_lines",
                columns: new[] { "tenant_id", "goods_receipt_id", "purchase_order_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_lines_tenant_id_purchase_order_line_id",
                schema: "purchasing",
                table: "goods_receipt_lines",
                columns: new[] { "tenant_id", "purchase_order_line_id" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_tenant_id_number",
                schema: "purchasing",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_tenant_id_purchase_order_id",
                schema: "purchasing",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_tenant_id_source_type_source_id",
                schema: "purchasing",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_lines_purchase_order_id",
                schema: "purchasing",
                table: "purchase_order_lines",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_lines_tenant_id_purchase_order_id_line_number",
                schema: "purchasing",
                table: "purchase_order_lines",
                columns: new[] { "tenant_id", "purchase_order_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_tenant_id_number",
                schema: "purchasing",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_tenant_id_source_type_source_id",
                schema: "purchasing",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_orders_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_orders",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_purchase_return_id",
                schema: "purchasing",
                table: "purchase_return_lines",
                column: "purchase_return_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_tenant_id_goods_receipt_line_id",
                schema: "purchasing",
                table: "purchase_return_lines",
                columns: new[] { "tenant_id", "goods_receipt_line_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_tenant_id_purchase_return_id_goods_re~",
                schema: "purchasing",
                table: "purchase_return_lines",
                columns: new[] { "tenant_id", "purchase_return_id", "goods_receipt_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_number",
                schema: "purchasing",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_source_type_source_id",
                schema: "purchasing",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_tenant_id_code",
                schema: "purchasing",
                table: "suppliers",
                columns: new[] { "tenant_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_suppliers_tenant_id_tax_id",
                schema: "purchasing",
                table: "suppliers",
                columns: new[] { "tenant_id", "tax_id" },
                unique: true);
        
            migrationBuilder.Sql(
                """
                ALTER TABLE purchasing.suppliers ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.suppliers FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.suppliers
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.purchase_orders ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_orders FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.purchase_orders
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.purchase_order_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_order_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.purchase_order_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.goods_receipts ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.goods_receipts FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.goods_receipts
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.goods_receipt_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.goods_receipt_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.goods_receipt_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.purchase_returns ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_returns FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.purchase_returns
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.purchase_return_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.purchase_return_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.purchase_return_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION purchasing.reject_purchasing_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'purchasing posted documents are append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER goods_receipts_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.goods_receipts
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_purchasing_mutation();
                CREATE TRIGGER purchase_returns_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.purchase_returns
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_purchasing_mutation();
                CREATE TRIGGER purchase_return_lines_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.purchase_return_lines
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_purchasing_mutation();

                COMMENT ON TABLE purchasing.purchase_orders IS
                    'Supplier-scoped purchase orders; content is created once and approval is separate.';
                COMMENT ON TABLE purchasing.goods_receipts IS
                    'Posted goods receipts are immutable; vendor returns compensate them.';
                COMMENT ON TABLE purchasing.purchase_returns IS
                    'Immutable vendor returns; stock and AP effects are compensating movements.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_return_lines",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "goods_receipt_lines",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_returns",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "goods_receipts",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_order_lines",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "purchase_orders",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "suppliers",
                schema: "purchasing");

            migrationBuilder.Sql(
                "DROP FUNCTION IF EXISTS purchasing.reject_purchasing_mutation();");
        }
    }
}
