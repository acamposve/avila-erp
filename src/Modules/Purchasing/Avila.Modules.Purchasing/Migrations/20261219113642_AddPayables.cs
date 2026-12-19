using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Purchasing.Migrations
{
    /// <inheritdoc />
    public partial class AddPayables : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "payable_payments",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    payment_date = table.Column<DateOnly>(type: "date", nullable: false),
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
                    table.PrimaryKey("PK_payable_payments", x => x.id);
                    table.UniqueConstraint("AK_payable_payments_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_payable_payments_amount", "amount > 0");
                    table.CheckConstraint("ck_payable_payments_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_payable_payments_status", "status IN ('posted')");
                    table.ForeignKey(
                        name: "FK_payable_payments_suppliers_tenant_id_supplier_id",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payables",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    supplier_id = table.Column<Guid>(type: "uuid", nullable: false),
                    purchase_order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_number = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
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
                    table.PrimaryKey("PK_payables", x => x.id);
                    table.UniqueConstraint("AK_payables_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_payables_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_payables_open", "(original_amount > 0 AND open_amount >= 0 AND open_amount <= original_amount) OR (original_amount < 0 AND open_amount <= 0 AND open_amount >= original_amount)");
                    table.CheckConstraint("ck_payables_original", "original_amount <> 0");
                    table.CheckConstraint("ck_payables_status", "status IN ('open','partial','settled')");
                    table.ForeignKey(
                        name: "FK_payables_purchase_orders_tenant_id_purchase_order_id",
                        columns: x => new { x.tenant_id, x.purchase_order_id },
                        principalSchema: "purchasing",
                        principalTable: "purchase_orders",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payables_suppliers_tenant_id_supplier_id",
                        columns: x => new { x.tenant_id, x.supplier_id },
                        principalSchema: "purchasing",
                        principalTable: "suppliers",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payable_allocations",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payment_id = table.Column<Guid>(type: "uuid", nullable: false),
                    payable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payable_allocations", x => x.id);
                    table.CheckConstraint("ck_payable_allocations_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_payable_allocations_payable_payments_tenant_id_payment_id",
                        columns: x => new { x.tenant_id, x.payment_id },
                        principalSchema: "purchasing",
                        principalTable: "payable_payments",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payable_allocations_payables_tenant_id_payable_id",
                        columns: x => new { x.tenant_id, x.payable_id },
                        principalSchema: "purchasing",
                        principalTable: "payables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payable_credit_applications",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    credit_payable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    target_payable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    amount = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payable_credit_applications", x => x.id);
                    table.CheckConstraint("ck_payable_credit_applications_amount", "amount > 0");
                    table.ForeignKey(
                        name: "FK_payable_credit_applications_payables_tenant_id_credit_payab~",
                        columns: x => new { x.tenant_id, x.credit_payable_id },
                        principalSchema: "purchasing",
                        principalTable: "payables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_payable_credit_applications_payables_tenant_id_target_payab~",
                        columns: x => new { x.tenant_id, x.target_payable_id },
                        principalSchema: "purchasing",
                        principalTable: "payables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "payable_event_consumptions",
                schema: "purchasing",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_id = table.Column<Guid>(type: "uuid", nullable: false),
                    event_type = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    payable_id = table.Column<Guid>(type: "uuid", nullable: false),
                    consumed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_payable_event_consumptions", x => x.id);
                    table.ForeignKey(
                        name: "FK_payable_event_consumptions_payables_tenant_id_payable_id",
                        columns: x => new { x.tenant_id, x.payable_id },
                        principalSchema: "purchasing",
                        principalTable: "payables",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_payable_allocations_tenant_id_payable_id",
                schema: "purchasing",
                table: "payable_allocations",
                columns: new[] { "tenant_id", "payable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payable_allocations_tenant_id_payment_id_payable_id",
                schema: "purchasing",
                table: "payable_allocations",
                columns: new[] { "tenant_id", "payment_id", "payable_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payable_credit_applications_tenant_id_credit_payable_id",
                schema: "purchasing",
                table: "payable_credit_applications",
                columns: new[] { "tenant_id", "credit_payable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payable_credit_applications_tenant_id_target_payable_id",
                schema: "purchasing",
                table: "payable_credit_applications",
                columns: new[] { "tenant_id", "target_payable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payable_event_consumptions_tenant_id_event_id",
                schema: "purchasing",
                table: "payable_event_consumptions",
                columns: new[] { "tenant_id", "event_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payable_event_consumptions_tenant_id_payable_id",
                schema: "purchasing",
                table: "payable_event_consumptions",
                columns: new[] { "tenant_id", "payable_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payable_payments_tenant_id_source_type_source_id",
                schema: "purchasing",
                table: "payable_payments",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payable_payments_tenant_id_supplier_id",
                schema: "purchasing",
                table: "payable_payments",
                columns: new[] { "tenant_id", "supplier_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payables_tenant_id_purchase_order_id",
                schema: "purchasing",
                table: "payables",
                columns: new[] { "tenant_id", "purchase_order_id" });

            migrationBuilder.CreateIndex(
                name: "IX_payables_tenant_id_source_type_source_id",
                schema: "purchasing",
                table: "payables",
                columns: new[] { "tenant_id", "source_type", "source_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payables_tenant_id_supplier_id_status",
                schema: "purchasing",
                table: "payables",
                columns: new[] { "tenant_id", "supplier_id", "status" });

            migrationBuilder.Sql(
                """
                ALTER TABLE purchasing.payables ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.payables FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.payables
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.payable_payments ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.payable_payments FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.payable_payments
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.payable_allocations ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.payable_allocations FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.payable_allocations
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.payable_credit_applications ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.payable_credit_applications FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.payable_credit_applications
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE purchasing.payable_event_consumptions ENABLE ROW LEVEL SECURITY;
                ALTER TABLE purchasing.payable_event_consumptions FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON purchasing.payable_event_consumptions
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION purchasing.reject_payable_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'purchasing payable history is append-only';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER payable_payments_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.payable_payments
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_payable_mutation();
                CREATE TRIGGER payable_allocations_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.payable_allocations
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_payable_mutation();
                CREATE TRIGGER payable_credit_applications_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.payable_credit_applications
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_payable_mutation();
                CREATE TRIGGER payable_event_consumptions_append_only
                    BEFORE UPDATE OR DELETE ON purchasing.payable_event_consumptions
                    FOR EACH ROW EXECUTE FUNCTION purchasing.reject_payable_mutation();

                COMMENT ON TABLE purchasing.payables IS
                    'Signed open-item AP balance; positive is a liability, negative is unapplied credit.';
                COMMENT ON TABLE purchasing.payable_payments IS
                    'Immutable supplier payments fully allocated to open payables.';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "payable_allocations",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "payable_credit_applications",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "payable_event_consumptions",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "payable_payments",
                schema: "purchasing");

            migrationBuilder.DropTable(
                name: "payables",
                schema: "purchasing");

            migrationBuilder.Sql(
                "DROP FUNCTION IF EXISTS purchasing.reject_payable_mutation();");
        }
    }
}
