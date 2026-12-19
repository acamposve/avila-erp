using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterPurchasingRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('purchasing', 'suppliers', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'purchase_orders', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'purchase_order_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'goods_receipts', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'goods_receipt_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'purchase_returns', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'purchase_return_lines', 'tenant_id', 'tenant_isolation', true, now())
                ON CONFLICT (table_schema, table_name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM platform.rls_policy_registry
                WHERE table_schema = 'purchasing'
                  AND table_name IN (
                      'suppliers',
                      'purchase_orders',
                      'purchase_order_lines',
                      'goods_receipts',
                      'goods_receipt_lines',
                      'purchase_returns',
                      'purchase_return_lines');
                """);
        }
    }
}
