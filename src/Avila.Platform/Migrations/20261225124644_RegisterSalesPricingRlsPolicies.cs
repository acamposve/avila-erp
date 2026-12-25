using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterSalesPricingRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('sales', 'price_lists', 'tenant_id', 'tenant_isolation', true, now()),
                    ('sales', 'price_list_items', 'tenant_id', 'tenant_isolation', true, now()),
                    ('sales', 'customer_price_lists', 'tenant_id', 'tenant_isolation', true, now())
                ON CONFLICT (table_schema, table_name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM platform.rls_policy_registry
                WHERE table_schema = 'sales'
                  AND table_name IN ('price_lists', 'price_list_items', 'customer_price_lists');
                """);
        }
    }
}
