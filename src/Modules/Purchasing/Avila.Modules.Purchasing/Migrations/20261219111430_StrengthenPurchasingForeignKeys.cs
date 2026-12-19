using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Purchasing.Migrations
{
    /// <inheritdoc />
    public partial class StrengthenPurchasingForeignKeys : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_goods_receipt_lines_goods_receipts_goods_receipt_id",
                schema: "purchasing",
                table: "goods_receipt_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_order_lines_purchase_orders_purchase_order_id",
                schema: "purchasing",
                table: "purchase_order_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_return_lines_purchase_returns_purchase_return_id",
                schema: "purchasing",
                table: "purchase_return_lines");

            migrationBuilder.DropIndex(
                name: "IX_purchase_return_lines_purchase_return_id",
                schema: "purchasing",
                table: "purchase_return_lines");

            migrationBuilder.DropIndex(
                name: "IX_purchase_order_lines_purchase_order_id",
                schema: "purchasing",
                table: "purchase_order_lines");

            migrationBuilder.DropIndex(
                name: "IX_goods_receipt_lines_goods_receipt_id",
                schema: "purchasing",
                table: "goods_receipt_lines");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_purchase_order_id",
                schema: "purchasing",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_purchase_returns_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipts_tenant_id_supplier_id",
                schema: "purchasing",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.AddForeignKey(
                name: "FK_goods_receipt_lines_goods_receipts_tenant_id_goods_receipt_~",
                schema: "purchasing",
                table: "goods_receipt_lines",
                columns: new[] { "tenant_id", "goods_receipt_id" },
                principalSchema: "purchasing",
                principalTable: "goods_receipts",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_goods_receipts_suppliers_tenant_id_supplier_id",
                schema: "purchasing",
                table: "goods_receipts",
                columns: new[] { "tenant_id", "supplier_id" },
                principalSchema: "purchasing",
                principalTable: "suppliers",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_order_lines_purchase_orders_tenant_id_purchase_ord~",
                schema: "purchasing",
                table: "purchase_order_lines",
                columns: new[] { "tenant_id", "purchase_order_id" },
                principalSchema: "purchasing",
                principalTable: "purchase_orders",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_return_lines_purchase_returns_tenant_id_purchase_r~",
                schema: "purchasing",
                table: "purchase_return_lines",
                columns: new[] { "tenant_id", "purchase_return_id" },
                principalSchema: "purchasing",
                principalTable: "purchase_returns",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_returns_purchase_orders_tenant_id_purchase_order_id",
                schema: "purchasing",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "purchase_order_id" },
                principalSchema: "purchasing",
                principalTable: "purchase_orders",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_returns_suppliers_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_returns",
                columns: new[] { "tenant_id", "supplier_id" },
                principalSchema: "purchasing",
                principalTable: "suppliers",
                principalColumns: new[] { "tenant_id", "id" },
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_goods_receipt_lines_goods_receipts_tenant_id_goods_receipt_~",
                schema: "purchasing",
                table: "goods_receipt_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_goods_receipts_suppliers_tenant_id_supplier_id",
                schema: "purchasing",
                table: "goods_receipts");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_order_lines_purchase_orders_tenant_id_purchase_ord~",
                schema: "purchasing",
                table: "purchase_order_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_return_lines_purchase_returns_tenant_id_purchase_r~",
                schema: "purchasing",
                table: "purchase_return_lines");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_returns_purchase_orders_tenant_id_purchase_order_id",
                schema: "purchasing",
                table: "purchase_returns");

            migrationBuilder.DropForeignKey(
                name: "FK_purchase_returns_suppliers_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_returns");

            migrationBuilder.DropIndex(
                name: "IX_purchase_returns_tenant_id_purchase_order_id",
                schema: "purchasing",
                table: "purchase_returns");

            migrationBuilder.DropIndex(
                name: "IX_purchase_returns_tenant_id_supplier_id",
                schema: "purchasing",
                table: "purchase_returns");

            migrationBuilder.DropIndex(
                name: "IX_goods_receipts_tenant_id_supplier_id",
                schema: "purchasing",
                table: "goods_receipts");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_return_lines_purchase_return_id",
                schema: "purchasing",
                table: "purchase_return_lines",
                column: "purchase_return_id");

            migrationBuilder.CreateIndex(
                name: "IX_purchase_order_lines_purchase_order_id",
                schema: "purchasing",
                table: "purchase_order_lines",
                column: "purchase_order_id");

            migrationBuilder.CreateIndex(
                name: "IX_goods_receipt_lines_goods_receipt_id",
                schema: "purchasing",
                table: "goods_receipt_lines",
                column: "goods_receipt_id");

            migrationBuilder.AddForeignKey(
                name: "FK_goods_receipt_lines_goods_receipts_goods_receipt_id",
                schema: "purchasing",
                table: "goods_receipt_lines",
                column: "goods_receipt_id",
                principalSchema: "purchasing",
                principalTable: "goods_receipts",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_order_lines_purchase_orders_purchase_order_id",
                schema: "purchasing",
                table: "purchase_order_lines",
                column: "purchase_order_id",
                principalSchema: "purchasing",
                principalTable: "purchase_orders",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_purchase_return_lines_purchase_returns_purchase_return_id",
                schema: "purchasing",
                table: "purchase_return_lines",
                column: "purchase_return_id",
                principalSchema: "purchasing",
                principalTable: "purchase_returns",
                principalColumn: "id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
