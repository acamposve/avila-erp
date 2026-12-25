using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Platform.Migrations
{
    /// <inheritdoc />
    public partial class AddApprovalCurrencyRules : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_approval_rules_tenant_id_type",
                schema: "platform",
                table: "approval_rules");

            migrationBuilder.DropIndex(
                name: "IX_approval_requests_tenant_id_type_entity_id_status",
                schema: "platform",
                table: "approval_requests");

            migrationBuilder.AddColumn<string>(
                name: "currency",
                schema: "platform",
                table: "approval_rules",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "currency",
                schema: "platform",
                table: "approval_requests",
                type: "character varying(3)",
                maxLength: 3,
                nullable: true);

            // DEC-026: existing rules have no currency. Do not guess VES/USD or any
            // default; leave them identified as pending and explicitly inactive until
            // an administrator configures a currency for each approval type.
            migrationBuilder.Sql(
                """
                UPDATE platform.approval_rules
                SET is_active = FALSE
                WHERE currency IS NULL;

                COMMENT ON COLUMN platform.approval_rules.currency IS
                    'ISO 4217 currency of the threshold; the application validates membership against the central catalog. NULL marks a legacy rule pending configuration; it cannot be active and is ignored.';
                COMMENT ON COLUMN platform.approval_rules.required_role IS
                    'Legacy field with no authorization effect. Approval decisions are authorized by administration.approval.manage.';
                COMMENT ON COLUMN platform.approval_requests.currency IS
                    'ISO 4217 currency of the requested amount; the application validates membership against the central catalog. NULL marks a legacy request that cannot satisfy a currency-aware approval check.';
                COMMENT ON TABLE platform.approval_rules IS
                    'Tenant-wide approval rule by type, currency and amount; rules without currency are pending configuration.';
                COMMENT ON TABLE platform.approval_requests IS
                    'Approval request and decision by type and currency; requester must differ from approver.';
                """);

            migrationBuilder.CreateIndex(
                name: "IX_approval_rules_tenant_id_type",
                schema: "platform",
                table: "approval_rules",
                columns: new[] { "tenant_id", "type" },
                unique: true,
                filter: "currency IS NULL");

            migrationBuilder.CreateIndex(
                name: "IX_approval_rules_tenant_id_type_currency",
                schema: "platform",
                table: "approval_rules",
                columns: new[] { "tenant_id", "type", "currency" },
                unique: true,
                filter: "currency IS NOT NULL");

            migrationBuilder.AddCheckConstraint(
                name: "ck_approval_rules_currency",
                schema: "platform",
                table: "approval_rules",
                sql: "(currency IS NULL AND NOT is_active) OR (currency IS NOT NULL AND currency ~ '^[A-Z]{3}$')");

            migrationBuilder.CreateIndex(
                name: "IX_approval_requests_tenant_id_type_entity_id_currency_status",
                schema: "platform",
                table: "approval_requests",
                columns: new[] { "tenant_id", "type", "entity_id", "currency", "status" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_approval_rules_tenant_id_type",
                schema: "platform",
                table: "approval_rules");

            migrationBuilder.DropIndex(
                name: "IX_approval_rules_tenant_id_type_currency",
                schema: "platform",
                table: "approval_rules");

            migrationBuilder.DropCheckConstraint(
                name: "ck_approval_rules_currency",
                schema: "platform",
                table: "approval_rules");

            migrationBuilder.DropIndex(
                name: "IX_approval_requests_tenant_id_type_entity_id_currency_status",
                schema: "platform",
                table: "approval_requests");

            migrationBuilder.DropColumn(
                name: "currency",
                schema: "platform",
                table: "approval_rules");

            migrationBuilder.DropColumn(
                name: "currency",
                schema: "platform",
                table: "approval_requests");

            // Downgrade is intentionally data-preserving: if a tenant/type already
            // has more than one currency rule, recreating the old unique index fails
            // and rolls the downgrade back. Consolidate rules manually first.
            migrationBuilder.CreateIndex(
                name: "IX_approval_rules_tenant_id_type",
                schema: "platform",
                table: "approval_rules",
                columns: new[] { "tenant_id", "type" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_approval_requests_tenant_id_type_entity_id_status",
                schema: "platform",
                table: "approval_requests",
                columns: new[] { "tenant_id", "type", "entity_id", "status" });

            migrationBuilder.Sql(
                """
                COMMENT ON TABLE platform.approval_rules IS
                    'Tenant approval rule by type and amount.';
                COMMENT ON TABLE platform.approval_requests IS
                    'Approval request and decision; requester must differ from approver.';
                """);
        }
    }
}
