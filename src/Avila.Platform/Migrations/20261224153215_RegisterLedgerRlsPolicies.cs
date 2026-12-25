using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterLedgerRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('accounting', 'company_settings', 'tenant_id', 'tenant_isolation', true, now()),
                    ('accounting', 'accounts', 'tenant_id', 'tenant_isolation', true, now()),
                    ('accounting', 'periods', 'tenant_id', 'tenant_isolation', true, now()),
                    ('accounting', 'journal_entries', 'tenant_id', 'tenant_isolation', true, now()),
                    ('accounting', 'journal_lines', 'tenant_id', 'tenant_isolation', true, now())
                ON CONFLICT (table_schema, table_name) DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                DELETE FROM platform.rls_policy_registry
                WHERE table_schema = 'accounting'
                  AND table_name IN ('company_settings', 'accounts', 'periods', 'journal_entries', 'journal_lines');
                """);
        }
    }
}
