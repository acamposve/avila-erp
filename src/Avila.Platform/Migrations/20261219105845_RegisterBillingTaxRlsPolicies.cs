using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterBillingTaxRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('billing', 'tax_rule_versions', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'tax_snapshots', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'tax_snapshot_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'tax_snapshot_taxes', 'tenant_id', 'tenant_isolation', true, now())
                ON CONFLICT (table_schema, table_name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM platform.rls_policy_registry
                WHERE table_schema = 'billing'
                  AND table_name IN (
                      'tax_rule_versions',
                      'tax_snapshots',
                      'tax_snapshot_lines',
                      'tax_snapshot_taxes');
                """);
        }
    }
}
