using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterInventoryOperationsRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('inventory', 'uom_conversions', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_lots', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'reorder_points', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_reservations', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_transfers', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_transfer_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_adjustments', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_counts', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_count_lines', 'tenant_id', 'tenant_isolation', true, now())
                ON CONFLICT (table_schema, table_name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM platform.rls_policy_registry
                WHERE table_schema = 'inventory'
                  AND table_name IN (
                      'uom_conversions',
                      'stock_lots',
                      'reorder_points',
                      'stock_reservations',
                      'stock_transfers',
                      'stock_transfer_lines',
                      'stock_adjustments',
                      'stock_counts',
                      'stock_count_lines');
                """);
        }
    }
}
