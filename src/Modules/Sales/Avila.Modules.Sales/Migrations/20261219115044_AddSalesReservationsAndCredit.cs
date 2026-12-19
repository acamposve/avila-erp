using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Sales.Migrations
{
    /// <inheritdoc />
    public partial class AddSalesReservationsAndCredit : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "tax_point",
                schema: "sales",
                table: "quotes",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tax_validation_status",
                schema: "sales",
                table: "quotes",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "sales",
                table: "quotes",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "warehouse_id",
                schema: "sales",
                table: "quotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category_code",
                schema: "sales",
                table: "quote_lines",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_amount",
                schema: "sales",
                table: "quote_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "line_number",
                schema: "sales",
                table: "quote_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_total",
                schema: "sales",
                table: "quote_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "taxes_json",
                schema: "sales",
                table: "quote_lines",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "tax_point",
                schema: "sales",
                table: "orders",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "tax_snapshot_id",
                schema: "sales",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "tax_validation_status",
                schema: "sales",
                table: "orders",
                type: "character varying(64)",
                maxLength: 64,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<int>(
                name: "version",
                schema: "sales",
                table: "orders",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<Guid>(
                name: "warehouse_id",
                schema: "sales",
                table: "orders",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "category_code",
                schema: "sales",
                table: "order_lines",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "discount_amount",
                schema: "sales",
                table: "order_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<int>(
                name: "line_number",
                schema: "sales",
                table: "order_lines",
                type: "integer",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<decimal>(
                name: "tax_total",
                schema: "sales",
                table: "order_lines",
                type: "numeric(19,4)",
                precision: 19,
                scale: 4,
                nullable: false,
                defaultValue: 0m);

            migrationBuilder.AddColumn<string>(
                name: "taxes_json",
                schema: "sales",
                table: "order_lines",
                type: "text",
                nullable: false,
                defaultValue: "[]");

            migrationBuilder.AddUniqueConstraint(
                name: "AK_orders_tenant_id_id",
                schema: "sales",
                table: "orders",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.AddUniqueConstraint(
                name: "AK_order_lines_tenant_id_id",
                schema: "sales",
                table: "order_lines",
                columns: new[] { "tenant_id", "id" });

            migrationBuilder.CreateTable(
                name: "customer_credit_profiles",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    credit_limit = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_credit_profiles", x => x.id);
                    table.CheckConstraint("ck_customer_credit_profiles_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_customer_credit_profiles_limit", "credit_limit >= 0");
                });

            migrationBuilder.CreateTable(
                name: "order_reservations",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    warehouse_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    released_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_order_reservations", x => x.id);
                    table.CheckConstraint("ck_order_reservations_quantity", "quantity > 0");
                    table.CheckConstraint("ck_order_reservations_status", "status IN ('active','released')");
                    table.ForeignKey(
                        name: "FK_order_reservations_order_lines_tenant_id_order_line_id",
                        columns: x => new { x.tenant_id, x.order_line_id },
                        principalSchema: "sales",
                        principalTable: "order_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_order_reservations_orders_tenant_id_order_id",
                        columns: x => new { x.tenant_id, x.order_id },
                        principalSchema: "sales",
                        principalTable: "orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_orders_tenant_id_quote_id",
                schema: "sales",
                table: "orders",
                columns: new[] { "tenant_id", "quote_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_credit_profiles_tenant_id_company_id_party_id_curr~",
                schema: "sales",
                table: "customer_credit_profiles",
                columns: new[] { "tenant_id", "company_id", "party_id", "currency" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_order_reservations_tenant_id_order_id_status",
                schema: "sales",
                table: "order_reservations",
                columns: new[] { "tenant_id", "order_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_order_reservations_tenant_id_order_line_id",
                schema: "sales",
                table: "order_reservations",
                columns: new[] { "tenant_id", "order_line_id" },
                unique: true);

            migrationBuilder.Sql(
                """
                ALTER TABLE sales.customer_credit_profiles ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.customer_credit_profiles FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON sales.customer_credit_profiles
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE sales.order_reservations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.order_reservations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON sales.order_reservations
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION sales.reject_sales_order_mutation()
                RETURNS trigger AS $$
                BEGIN
                    IF TG_OP = 'DELETE' THEN
                        IF OLD.status IN ('confirmed', 'cancelled') THEN
                            RAISE EXCEPTION 'confirmed sales orders are immutable';
                        END IF;
                        RETURN OLD;
                    END IF;

                    IF OLD.status = 'confirmed' THEN
                        IF NEW.status = 'cancelled' THEN
                            RETURN NEW;
                        END IF;
                        RAISE EXCEPTION 'confirmed sales orders are immutable';
                    END IF;
                    IF OLD.status = 'cancelled' THEN
                        RAISE EXCEPTION 'cancelled sales orders are immutable';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER sales_orders_immutable
                    BEFORE UPDATE OR DELETE ON sales.orders
                    FOR EACH ROW EXECUTE FUNCTION sales.reject_sales_order_mutation();

                CREATE FUNCTION sales.reject_sales_order_line_mutation()
                RETURNS trigger AS $$
                DECLARE
                    parent_status text;
                BEGIN
                    SELECT status INTO parent_status
                    FROM sales.orders
                    WHERE tenant_id = OLD.tenant_id AND id = OLD.order_id;
                    IF parent_status IN ('confirmed', 'cancelled') THEN
                        RAISE EXCEPTION 'confirmed sales order lines are immutable';
                    END IF;
                    RETURN CASE WHEN TG_OP = 'DELETE' THEN OLD ELSE NEW END;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER sales_order_lines_immutable
                    BEFORE UPDATE OR DELETE ON sales.order_lines
                    FOR EACH ROW EXECUTE FUNCTION sales.reject_sales_order_line_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_credit_profiles",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "order_reservations",
                schema: "sales");

            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS sales.reject_sales_order_line_mutation();
                DROP FUNCTION IF EXISTS sales.reject_sales_order_mutation();
                """);

            migrationBuilder.DropUniqueConstraint(
                name: "AK_orders_tenant_id_id",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropIndex(
                name: "IX_orders_tenant_id_quote_id",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropUniqueConstraint(
                name: "AK_order_lines_tenant_id_id",
                schema: "sales",
                table: "order_lines");

            migrationBuilder.DropColumn(
                name: "tax_point",
                schema: "sales",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "tax_validation_status",
                schema: "sales",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "sales",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "warehouse_id",
                schema: "sales",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "category_code",
                schema: "sales",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "discount_amount",
                schema: "sales",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "line_number",
                schema: "sales",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "tax_total",
                schema: "sales",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "taxes_json",
                schema: "sales",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "tax_point",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "tax_snapshot_id",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "tax_validation_status",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "version",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "warehouse_id",
                schema: "sales",
                table: "orders");

            migrationBuilder.DropColumn(
                name: "category_code",
                schema: "sales",
                table: "order_lines");

            migrationBuilder.DropColumn(
                name: "discount_amount",
                schema: "sales",
                table: "order_lines");

            migrationBuilder.DropColumn(
                name: "line_number",
                schema: "sales",
                table: "order_lines");

            migrationBuilder.DropColumn(
                name: "tax_total",
                schema: "sales",
                table: "order_lines");

            migrationBuilder.DropColumn(
                name: "taxes_json",
                schema: "sales",
                table: "order_lines");
        }
    }
}
