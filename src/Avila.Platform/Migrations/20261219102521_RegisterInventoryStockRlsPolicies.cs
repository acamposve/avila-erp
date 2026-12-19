using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterInventoryStockRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('inventory', 'stock_balances', 'tenant_id', 'tenant_isolation', true, now()),
                    ('inventory', 'stock_movements', 'tenant_id', 'tenant_isolation', true, now())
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
                  AND table_name IN ('stock_balances', 'stock_movements');
                """);
        }
    }
}
