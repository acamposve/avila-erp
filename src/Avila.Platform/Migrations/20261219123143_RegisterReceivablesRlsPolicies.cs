using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterReceivablesRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('billing', 'receivables', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'receivable_collections', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'receivable_allocations', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'receivable_credit_applications', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'receivable_event_consumptions', 'tenant_id', 'tenant_isolation', true, now())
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
                      'receivables',
                      'receivable_collections',
                      'receivable_allocations',
                      'receivable_credit_applications',
                      'receivable_event_consumptions');
                """);
        }
    }
}
