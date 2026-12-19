using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddFiscalBilling : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "billing_event_consumptions",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    document_id = table.Column<Guid>(type: "uuid", nullable: false),
                    document_type = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billing_event_consumptions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "invoices",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    tax_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_point = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_validation_status = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoices", x => x.id);
                    table.UniqueConstraint("AK_invoices_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_invoices_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_invoices_status", "status IN ('issued')");
                    table.CheckConstraint("ck_invoices_subtotal", "subtotal >= 0");
                    table.CheckConstraint("ck_invoices_tax_total", "tax_total >= 0");
                    table.CheckConstraint("ck_invoices_total", "total = subtotal + tax_total");
                    table.ForeignKey(
                        name: "FK_invoices_tax_snapshots_tenant_id_tax_snapshot_id",
                        columns: x => new { x.tenant_id, x.tax_snapshot_id },
                        principalSchema: "billing",
                        principalTable: "tax_snapshots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_notes",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    tax_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_validation_status = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credit_notes", x => x.id);
                    table.UniqueConstraint("AK_credit_notes_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_credit_notes_amounts", "subtotal >= 0 AND tax_total >= 0 AND total = subtotal + tax_total");
                    table.CheckConstraint("ck_credit_notes_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_credit_notes_status", "status IN ('issued')");
                    table.ForeignKey(
                        name: "FK_credit_notes_invoices_tenant_id_invoice_id",
                        columns: x => new { x.tenant_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_notes_tax_snapshots_tenant_id_tax_snapshot_id",
                        columns: x => new { x.tenant_id, x.tax_snapshot_id },
                        principalSchema: "billing",
                        principalTable: "tax_snapshots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "debit_notes",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    tax_point = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    tax_snapshot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    tax_validation_status = table.Column<string>(type: "character varying(80)", maxLength: 80, nullable: false),
                    subtotal = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_debit_notes", x => x.id);
                    table.UniqueConstraint("AK_debit_notes_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_debit_notes_amounts", "subtotal >= 0 AND tax_total >= 0 AND total = subtotal + tax_total");
                    table.CheckConstraint("ck_debit_notes_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_debit_notes_status", "status IN ('issued')");
                    table.ForeignKey(
                        name: "FK_debit_notes_invoices_tenant_id_invoice_id",
                        columns: x => new { x.tenant_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_debit_notes_tax_snapshots_tenant_id_tax_snapshot_id",
                        columns: x => new { x.tenant_id, x.tax_snapshot_id },
                        principalSchema: "billing",
                        principalTable: "tax_snapshots",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "invoice_lines",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    order_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reservation_id = table.Column<Guid>(type: "uuid", nullable: true),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    category_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    base_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_invoice_lines", x => x.id);
                    table.UniqueConstraint("AK_invoice_lines_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_invoice_lines_amounts", "base_amount >= 0 AND tax_total >= 0 AND total_amount = base_amount + tax_total");
                    table.CheckConstraint("ck_invoice_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_invoice_lines_invoices_tenant_id_invoice_id",
                        columns: x => new { x.tenant_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "debit_note_lines",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    debit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: true),
                    description = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    discount_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    category_code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    base_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_debit_note_lines", x => x.id);
                    table.CheckConstraint("ck_debit_note_lines_amounts", "base_amount >= 0 AND tax_total >= 0 AND total_amount = base_amount + tax_total");
                    table.CheckConstraint("ck_debit_note_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_debit_note_lines_debit_notes_tenant_id_debit_note_id",
                        columns: x => new { x.tenant_id, x.debit_note_id },
                        principalSchema: "billing",
                        principalTable: "debit_notes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "credit_note_lines",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_note_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_line_id = table.Column<Guid>(type: "uuid", nullable: false),
                    line_number = table.Column<int>(type: "integer", nullable: false),
                    item_id = table.Column<Guid>(type: "uuid", nullable: false),
                    description = table.Column<string>(type: "character varying(240)", maxLength: 240, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(19,6)", precision: 19, scale: 6, nullable: false),
                    unit_price = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    base_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    tax_total = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    total_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_credit_note_lines", x => x.id);
                    table.CheckConstraint("ck_credit_note_lines_amounts", "base_amount >= 0 AND tax_total >= 0 AND total_amount = base_amount + tax_total");
                    table.CheckConstraint("ck_credit_note_lines_quantity", "quantity > 0");
                    table.ForeignKey(
                        name: "FK_credit_note_lines_credit_notes_tenant_id_credit_note_id",
                        columns: x => new { x.tenant_id, x.credit_note_id },
                        principalSchema: "billing",
                        principalTable: "credit_notes",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_credit_note_lines_invoice_lines_tenant_id_invoice_line_id",
                        columns: x => new { x.tenant_id, x.invoice_line_id },
                        principalSchema: "billing",
                        principalTable: "invoice_lines",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_billing_event_consumptions_tenant_id_event_id",
                schema: "billing",
                table: "billing_event_consumptions",
                columns: new[] { "tenant_id", "event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_credit_note_lines_tenant_id_credit_note_id_invoice_line_id",
                schema: "billing",
                table: "credit_note_lines",
                columns: new[] { "tenant_id", "credit_note_id", "invoice_line_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_credit_note_lines_tenant_id_invoice_line_id",
                schema: "billing",
                table: "credit_note_lines",
                columns: new[] { "tenant_id", "invoice_line_id" });

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_tenant_id_invoice_id",
                schema: "billing",
                table: "credit_notes",
                columns: new[] { "tenant_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_tenant_id_number",
                schema: "billing",
                table: "credit_notes",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_credit_notes_tenant_id_tax_snapshot_id",
                schema: "billing",
                table: "credit_notes",
                columns: new[] { "tenant_id", "tax_snapshot_id" });

            migrationBuilder.CreateIndex(
                name: "IX_debit_note_lines_tenant_id_debit_note_id_line_number",
                schema: "billing",
                table: "debit_note_lines",
                columns: new[] { "tenant_id", "debit_note_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_debit_notes_tenant_id_invoice_id",
                schema: "billing",
                table: "debit_notes",
                columns: new[] { "tenant_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "IX_debit_notes_tenant_id_number",
                schema: "billing",
                table: "debit_notes",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_debit_notes_tenant_id_tax_snapshot_id",
                schema: "billing",
                table: "debit_notes",
                columns: new[] { "tenant_id", "tax_snapshot_id" });

            migrationBuilder.CreateIndex(
                name: "IX_invoice_lines_tenant_id_invoice_id_line_number",
                schema: "billing",
                table: "invoice_lines",
                columns: new[] { "tenant_id", "invoice_id", "line_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_tenant_id_number",
                schema: "billing",
                table: "invoices",
                columns: new[] { "tenant_id", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_tenant_id_order_id",
                schema: "billing",
                table: "invoices",
                columns: new[] { "tenant_id", "order_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_invoices_tenant_id_tax_snapshot_id",
                schema: "billing",
                table: "invoices",
                columns: new[] { "tenant_id", "tax_snapshot_id" });

            migrationBuilder.Sql(
                """
                ALTER TABLE billing.invoices ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.invoices FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.invoices
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.invoice_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.invoice_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.invoice_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.credit_notes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.credit_notes FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.credit_notes
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.credit_note_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.credit_note_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.credit_note_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.debit_notes ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.debit_notes FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.debit_notes
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.debit_note_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.debit_note_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.debit_note_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.billing_event_consumptions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.billing_event_consumptions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.billing_event_consumptions
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION billing.reject_fiscal_document_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'billing fiscal documents are immutable';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER invoices_immutable
                    BEFORE UPDATE OR DELETE ON billing.invoices
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                CREATE TRIGGER invoice_lines_immutable
                    BEFORE UPDATE OR DELETE ON billing.invoice_lines
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                CREATE TRIGGER credit_notes_immutable
                    BEFORE UPDATE OR DELETE ON billing.credit_notes
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                CREATE TRIGGER credit_note_lines_immutable
                    BEFORE UPDATE OR DELETE ON billing.credit_note_lines
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                CREATE TRIGGER debit_notes_immutable
                    BEFORE UPDATE OR DELETE ON billing.debit_notes
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                CREATE TRIGGER debit_note_lines_immutable
                    BEFORE UPDATE OR DELETE ON billing.debit_note_lines
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                CREATE TRIGGER billing_event_consumptions_immutable
                    BEFORE UPDATE OR DELETE ON billing.billing_event_consumptions
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_fiscal_document_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "billing_event_consumptions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "credit_note_lines",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "debit_note_lines",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "credit_notes",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "invoice_lines",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "debit_notes",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "invoices",
                schema: "billing");

            migrationBuilder.Sql(
                "DROP FUNCTION IF EXISTS billing.reject_fiscal_document_mutation();");
        }
    }
}
