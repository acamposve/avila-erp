using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Billing.Migrations
{
    /// <inheritdoc />
    public partial class AddReceivables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "receivable_collections",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    collection_date = table.Column<DateOnly>(type: "date", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    reference = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivable_collections", x => x.id);
                    table.UniqueConstraint("AK_receivable_collections_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_receivable_collections_amount", "amount > 0");
                    table.CheckConstraint("ck_receivable_collections_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_receivable_collections_status", "status IN ('posted')");
                });

            migrationBuilder.CreateTable(
                name: "receivables",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_id = table.Column<Guid>(type: "uuid", nullable: false),
                    invoice_number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    document_date = table.Column<DateOnly>(type: "date", nullable: false),
                    due_date = table.Column<DateOnly>(type: "date", nullable: true),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    original_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    open_amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivables", x => x.id);
                    table.UniqueConstraint("AK_receivables_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_receivables_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_receivables_open", "(original_amount > 0 AND open_amount >= 0 AND open_amount <= original_amount) OR (original_amount < 0 AND open_amount <= 0 AND open_amount >= original_amount)");
                    table.CheckConstraint("ck_receivables_original", "original_amount <> 0");
                    table.CheckConstraint("ck_receivables_status", "status IN ('open','partial','settled')");
                    table.ForeignKey(
                        name: "FK_receivables_invoices_tenant_id_invoice_id",
                        columns: x => new { x.tenant_id, x.invoice_id },
                        principalSchema: "billing",
                        principalTable: "invoices",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receivable_allocations",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    collection_id = table.Column<Guid>(type: "uuid", nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivable_allocations", x => x.id);
                    table.CheckConstraint("ck_receivable_allocations_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_receivable_allocations_receivable_collections_tenant_id_col~",
                        columns: x => new { x.tenant_id, x.collection_id },
                        principalSchema: "billing",
                        principalTable: "receivable_collections",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receivable_allocations_receivables_tenant_id_receivable_id",
                        columns: x => new { x.tenant_id, x.receivable_id },
                        principalSchema: "billing",
                        principalTable: "receivables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receivable_credit_applications",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivable_credit_applications", x => x.id);
                    table.CheckConstraint("ck_receivable_credit_applications_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_receivable_credit_applications_receivables_tenant_id_credit~",
                        columns: x => new { x.tenant_id, x.credit_receivable_id },
                        principalSchema: "billing",
                        principalTable: "receivables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_receivable_credit_applications_receivables_tenant_id_target~",
                        columns: x => new { x.tenant_id, x.target_receivable_id },
                        principalSchema: "billing",
                        principalTable: "receivables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "receivable_event_consumptions",
                schema: "billing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    receivable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_receivable_event_consumptions", x => x.id);
                    table.ForeignKey(
                        name: "FK_receivable_event_consumptions_receivables_tenant_id_receiva~",
                        columns: x => new { x.tenant_id, x.receivable_id },
                        principalSchema: "billing",
                        principalTable: "receivables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_receivable_allocations_tenant_id_collection_id_receivable_id",
                schema: "billing",
                table: "receivable_allocations",
                columns: new[] { "tenant_id", "collection_id", "receivable_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receivable_allocations_tenant_id_receivable_id",
                schema: "billing",
                table: "receivable_allocations",
                columns: new[] { "tenant_id", "receivable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_receivable_collections_tenant_id_source_type_source_id",
                schema: "billing",
                table: "receivable_collections",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receivable_credit_applications_tenant_id_credit_receivable_~",
                schema: "billing",
                table: "receivable_credit_applications",
                columns: new[] { "tenant_id", "credit_receivable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_receivable_credit_applications_tenant_id_target_receivable_~",
                schema: "billing",
                table: "receivable_credit_applications",
                columns: new[] { "tenant_id", "target_receivable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_receivable_event_consumptions_tenant_id_event_id",
                schema: "billing",
                table: "receivable_event_consumptions",
                columns: new[] { "tenant_id", "event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_receivable_event_consumptions_tenant_id_receivable_id",
                schema: "billing",
                table: "receivable_event_consumptions",
                columns: new[] { "tenant_id", "receivable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_receivables_tenant_id_company_id_party_id_status",
                schema: "billing",
                table: "receivables",
                columns: new[] { "tenant_id", "company_id", "party_id", "status" });

            migrationBuilder.CreateIndex(
                name: "IX_receivables_tenant_id_invoice_id",
                schema: "billing",
                table: "receivables",
                columns: new[] { "tenant_id", "invoice_id" });

            migrationBuilder.CreateIndex(
                name: "IX_receivables_tenant_id_source_type_source_id",
                schema: "billing",
                table: "receivables",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.Sql(
                """
                ALTER TABLE billing.receivables ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.receivables FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.receivables
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.receivable_collections ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.receivable_collections FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.receivable_collections
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.receivable_allocations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.receivable_allocations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.receivable_allocations
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.receivable_credit_applications ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.receivable_credit_applications FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.receivable_credit_applications
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE billing.receivable_event_consumptions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE billing.receivable_event_consumptions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON billing.receivable_event_consumptions
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION billing.reject_receivable_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'billing receivable history is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER receivable_collections_append_only
                    BEFORE UPDATE OR DELETE ON billing.receivable_collections
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_receivable_mutation();
                CREATE TRIGGER receivable_allocations_append_only
                    BEFORE UPDATE OR DELETE ON billing.receivable_allocations
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_receivable_mutation();
                CREATE TRIGGER receivable_credit_applications_append_only
                    BEFORE UPDATE OR DELETE ON billing.receivable_credit_applications
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_receivable_mutation();
                CREATE TRIGGER receivable_event_consumptions_append_only
                    BEFORE UPDATE OR DELETE ON billing.receivable_event_consumptions
                    FOR EACH ROW EXECUTE FUNCTION billing.reject_receivable_mutation();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "receivable_allocations",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "receivable_credit_applications",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "receivable_event_consumptions",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "receivable_collections",
                schema: "billing");

            migrationBuilder.DropTable(
                name: "receivables",
                schema: "billing");

            migrationBuilder.Sql(
                "DROP FUNCTION IF EXISTS billing.reject_receivable_mutation();");
        }
    }
}
