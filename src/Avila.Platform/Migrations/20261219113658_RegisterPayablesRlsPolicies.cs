using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterPayablesRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('purchasing', 'payables', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'payable_payments', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'payable_allocations', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'payable_credit_applications', 'tenant_id', 'tenant_isolation', true, now()),
                    ('purchasing', 'payable_event_consumptions', 'tenant_id', 'tenant_isolation', true, now())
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
                      'payables',
                      'payable_payments',
                      'payable_allocations',
                      'payable_credit_applications',
                      'payable_event_consumptions');
                """);
        }
    }
}
