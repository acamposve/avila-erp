using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class RegisterFiscalBillingRlsPolicies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                INSERT INTO platform.rls_policy_registry
                    (table_schema, table_name, tenant_column, policy_name, is_required, created_at)
                VALUES
                    ('billing', 'invoices', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'invoice_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'credit_notes', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'credit_note_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'debit_notes', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'debit_note_lines', 'tenant_id', 'tenant_isolation', true, now()),
                    ('billing', 'billing_event_consumptions', 'tenant_id', 'tenant_isolation', true, now())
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
                      'invoices',
                      'invoice_lines',
                      'credit_notes',
                      'credit_note_lines',
                      'debit_notes',
                      'debit_note_lines',
                      'billing_event_consumptions');
                """);
        }
    }
}
