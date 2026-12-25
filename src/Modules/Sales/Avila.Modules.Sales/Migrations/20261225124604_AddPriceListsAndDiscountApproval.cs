using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Sales.Migrations
{
    /// <inheritdoc />
    public partial class AddPriceListsAndDiscountApproval : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "discount_approval_request_id",
                schema: "sales",
                table: "quotes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                schema: "sales",
                table: "quote_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "price_list_id",
                schema: "sales",
                table: "order_lines",
                type: "uuid",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "price_lists",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    is_base = table.Column<bool>(type: "boolean", nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_price_lists", x => x.id);
                    table.UniqueConstraint("AK_price_lists_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_price_lists_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_price_lists_effective", "effective_to IS NULL OR effective_to > effective_from");
                });

            migrationBuilder.CreateTable(
                name: "customer_price_lists",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_customer_price_lists", x => x.id);
                    table.CheckConstraint("ck_customer_price_lists_currency", "currency ~ '^[A-Z]{3}$'");
                    table.ForeignKey(
                        name: "FK_customer_price_lists_price_lists_tenant_id_price_list_id",
                        columns: x => new { x.tenant_id, x.price_list_id },
                        principalSchema: "sales",
                        principalTable: "price_lists",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "price_list_items",
                schema: "sales",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    price_list_id = table.Column<Guid>(type: "uuid", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_price_list_items", x => x.id);
                    table.CheckConstraint("ck_price_list_items_price", "unit_price >= 0");
                    table.ForeignKey(
                        name: "FK_price_list_items_price_lists_tenant_id_price_list_id",
                        columns: x => new { x.tenant_id, x.price_list_id },
                        principalSchema: "sales",
                        principalTable: "price_lists",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_customer_price_lists_tenant_id_company_id_party_id_currency",
                schema: "sales",
                table: "customer_price_lists",
                columns: new[] { "tenant_id", "company_id", "party_id", "currency" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_customer_price_lists_tenant_id_price_list_id",
                schema: "sales",
                table: "customer_price_lists",
                columns: new[] { "tenant_id", "price_list_id" });

            migrationBuilder.CreateIndex(
                name: "IX_price_list_items_tenant_id_price_list_id_item_id",
                schema: "sales",
                table: "price_list_items",
                columns: new[] { "tenant_id", "price_list_id", "item_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_price_lists_tenant_id_company_id_code",
                schema: "sales",
                table: "price_lists",
                columns: new[] { "tenant_id", "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_price_lists_tenant_id_company_id_currency_is_base",
                schema: "sales",
                table: "price_lists",
                columns: new[] { "tenant_id", "company_id", "currency", "is_base" });

            migrationBuilder.Sql(
                """
                ALTER TABLE sales.price_lists ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.price_lists FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON sales.price_lists
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE sales.price_list_items ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.price_list_items FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON sales.price_list_items
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE sales.customer_price_lists ENABLE ROW LEVEL SECURITY;
                ALTER TABLE sales.customer_price_lists FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON sales.customer_price_lists
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "customer_price_lists",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "price_list_items",
                schema: "sales");

            migrationBuilder.DropTable(
                name: "price_lists",
                schema: "sales");

            migrationBuilder.DropColumn(
                name: "discount_approval_request_id",
                schema: "sales",
                table: "quotes");

            migrationBuilder.DropColumn(
                name: "price_list_id",
                schema: "sales",
                table: "quote_lines");

            migrationBuilder.DropColumn(
                name: "price_list_id",
                schema: "sales",
                table: "order_lines");
        }
    }
}
