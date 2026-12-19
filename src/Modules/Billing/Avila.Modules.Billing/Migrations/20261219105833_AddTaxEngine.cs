using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddTaxEngine : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "tax_rule_versions",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tax_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    category_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    is_exempt = table.Column<bool>(type: "boolean", nullable: false),
                    legal_source = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    validation_status = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    effective_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    effective_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    version_number = table.Column<int>(type: "integer", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tax_rule_versions", x => x.id);
                    table.UniqueConstraint("AK_tax_rule_versions_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tax_rules_effective_range", "effective_to IS NULL OR effective_to > effective_from");
                    table.CheckConstraint("ck_tax_rules_exempt_rate", "NOT is_exempt OR rate = 0");
                    table.CheckConstraint("ck_tax_rules_rate", "rate >= 0");
                    table.CheckConstraint("ck_tax_rules_validation_status", "validation_status IN ('PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE','VERIFICADA')");
                });

            migrationBuilder.CreateTable(
                name: "tax_snapshots",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    tax_point = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    validation_status = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tax_snapshots", x => x.id);
                    table.UniqueConstraint("AK_tax_snapshots_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tax_snapshots_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_tax_snapshots_subtotal", "subtotal >= 0");
                    table.CheckConstraint("ck_tax_snapshots_tax_total", "tax_total >= 0");
                    table.CheckConstraint("ck_tax_snapshots_total", "total = subtotal + tax_total");
                });

            migrationBuilder.CreateTable(
                name: "tax_snapshot_lines",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    category_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tax_snapshot_lines", x => x.id);
                    table.UniqueConstraint("AK_tax_snapshot_lines_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_tax_snapshot_lines_base", "base_amount >= 0");
                    table.CheckConstraint("ck_tax_snapshot_lines_discount", "discount_amount >= 0");
                    table.CheckConstraint("ck_tax_snapshot_lines_quantity", "quantity > 0");
                    table.CheckConstraint("ck_tax_snapshot_lines_unit_price", "unit_price >= 0");
                    table.ForeignKey(
                        name: "FK_tax_snapshot_lines_tax_snapshots_tenant_id_snapshot_id",
                        columns: x => new { x.tenant_id, x.snapshot_id },
                        principalSchema: "billing",
                        principalTable: "tax_snapshots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "tax_snapshot_taxes",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    tax_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    category_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    rule_version_id = table.Column<Guid>(type: "uuid", nullable: false),
                    rule_version_number = table.Column<int>(type: "integer", nullable: false),
                    rate = table.Column<decimal>(type: "numeric(9,6)", precision: 9, scale: 6, nullable: false),
                    is_exempt = table.Column<bool>(type: "boolean", nullable: false),
                    taxable_base = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    legal_source = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: false),
                    validation_status = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_tax_snapshot_taxes", x => x.id);
                    table.CheckConstraint("ck_tax_snapshot_taxes_amount", "tax_amount >= 0");
                    table.CheckConstraint("ck_tax_snapshot_taxes_base", "taxable_base >= 0");
                    table.CheckConstraint("ck_tax_snapshot_taxes_exempt_rate", "NOT is_exempt OR rate = 0");
                    table.CheckConstraint("ck_tax_snapshot_taxes_rate", "rate >= 0");
                    table.ForeignKey(
                        name: "FK_tax_snapshot_taxes_tax_rule_versions_tenant_id_rule_version~",
                        columns: x => new { x.tenant_id, x.rule_version_id },
                        principalSchema: "billing",
                        principalTable: "tax_rule_versions",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_tax_snapshot_taxes_tax_snapshot_lines_tenant_id_line_id",
                        columns: x => new { x.tenant_id, x.line_id },
                        principalSchema: "billing",
                        principalTable: "tax_snapshot_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_tax_rule_versions_tenant_id_tax_type_tax_code_category_cod~1",
                schema: "billing",
                table: "tax_rule_versions",
                columns: new[] { "tenant_id", "tax_type", "tax_code", "category_code", "version_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tax_rule_versions_tenant_id_tax_type_tax_code_category_code~",
                schema: "billing",
                table: "tax_rule_versions",
                columns: new[] { "tenant_id", "tax_type", "tax_code", "category_code", "effective_from" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tax_snapshot_lines_tenant_id_snapshot_id_line_number",
                schema: "billing",
                table: "tax_snapshot_lines",
                columns: new[] { "tenant_id", "snapshot_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tax_snapshot_taxes_tenant_id_line_id",
                schema: "billing",
                table: "tax_snapshot_taxes",
                columns: new[] { "tenant_id", "line_id" });

            migrationBuilder.CreateIndex(
                name: "IX_tax_snapshot_taxes_tenant_id_rule_version_id",
                schema: "billing",
                table: "tax_snapshot_taxes",
                columns: new[] { "tenant_id", "rule_version_id" });

            migrationBuilder.CreateIndex(
                name: "IX_tax_snapshot_taxes_tenant_id_snapshot_id_line_id_tax_type_t~",
                schema: "billing",
                table: "tax_snapshot_taxes",
                columns: new[] { "tenant_id", "snapshot_id", "line_id", "tax_type", "tax_code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_tax_snapshots_tenant_id_document_type_document_id",
                schema: "billing",
                table: "tax_snapshots",
                columns: new[] { "tenant_id", "document_type", "document_id" },
                unique: true);

            migrationBuilder.Sql(
                """
                ALTER TABLE billing.tax_rule_versions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.tax_rule_versions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.tax_rule_versions
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.tax_snapshots ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.tax_snapshots FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.tax_snapshots
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.tax_snapshot_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.tax_snapshot_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.tax_snapshot_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.tax_snapshot_taxes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.tax_snapshot_taxes FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.tax_snapshot_taxes
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION billing.reject_tax_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'billing.tax rows are append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER tax_rule_versions_append_only
                    BEFORE UPDATE OR DELETE ON billing.tax_rule_versions
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_tax_mutation();
                CREATE TRIGGER tax_snapshots_append_only
                    BEFORE UPDATE OR DELETE ON billing.tax_snapshots
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_tax_mutation();
                CREATE TRIGGER tax_snapshot_lines_append_only
                    BEFORE UPDATE OR DELETE ON billing.tax_snapshot_lines
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_tax_mutation();
                CREATE TRIGGER tax_snapshot_taxes_append_only
                    BEFORE UPDATE OR DELETE ON billing.tax_snapshot_taxes
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_tax_mutation();

                COMMENT ON TABLE billing.tax_rule_versions IS
                    'Immutable tenant-scoped tax rule versions; rates are data, never code defaults.';
                COMMENT ON TABLE billing.tax_snapshots IS
                    'Immutable document-level tax calculation snapshot for downstream documents.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "tax_snapshot_taxes",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "tax_rule_versions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "tax_snapshot_lines",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "tax_snapshots",
                schema: "billing");

            migrationBuilder.Sql(
                "DROP FUNCTION IF EXISTS billing.reject_tax_mutation();");
        }
    }
}
