using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Avila.Modules.Ledger.Migrations
{
    /// <inheritdoc />
    public partial class AddLedgerCore : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "accounting");

            migrationBuilder.CreateTable(
                name: "accounts",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    account_type = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    parent_account_id = table.Column<Guid>(type: "uuid", nullable: true),
                    is_postable = table.Column<bool>(type: "boolean", nullable: false),
                    is_active = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_accounts", x => x.id);
                    table.UniqueConstraint("AK_accounts_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_accounts_type", "account_type IN ('asset','liability','equity','revenue','expense','order')");
                    table.ForeignKey(
                        name: "FK_accounts_accounts_tenant_id_parent_account_id",
                        columns: x => new { x.tenant_id, x.parent_account_id },
                        principalSchema: "accounting",
                        principalTable: "accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "company_settings",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    functional_currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    accounting_enabled = table.Column<bool>(type: "boolean", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_company_settings", x => x.id);
                    table.CheckConstraint("ck_company_settings_currency", "functional_currency ~ '^[A-Z]{3}$'");
                });

            migrationBuilder.CreateTable(
                name: "periods",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    fiscal_year = table.Column<int>(type: "integer", nullable: false),
                    start_date = table.Column<DateOnly>(type: "date", nullable: false),
                    end_date = table.Column<DateOnly>(type: "date", nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_periods", x => x.id);
                    table.UniqueConstraint("AK_periods_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_periods_dates", "end_date >= start_date");
                    table.CheckConstraint("ck_periods_status", "status IN ('open','closed')");
                });

            migrationBuilder.CreateTable(
                name: "journal_entries",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    company_id = table.Column<Guid>(type: "uuid", nullable: false),
                    period_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fiscal_year = table.Column<int>(type: "integer", nullable: false),
                    number = table.Column<string>(type: "character varying(48)", maxLength: 48, nullable: false),
                    entry_date = table.Column<DateOnly>(type: "date", nullable: false),
                    description = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    entry_type = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    status = table.Column<string>(type: "character varying(16)", maxLength: 16, nullable: false),
                    posting_key = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    source_type = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    source_id = table.Column<Guid>(type: "uuid", nullable: false),
                    reverses_entry_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_by = table.Column<Guid>(type: "uuid", nullable: false),
                    correlation_id = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_entries", x => x.id);
                    table.UniqueConstraint("AK_journal_entries_tenant_id_id", x => new { x.tenant_id, x.id });
                    table.CheckConstraint("ck_journal_entries_currency", "currency ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_journal_entries_status", "status IN ('posted')");
                    table.CheckConstraint("ck_journal_entries_type", "entry_type IN ('manual','reversal')");
                    table.ForeignKey(
                        name: "FK_journal_entries_journal_entries_tenant_id_reverses_entry_id",
                        columns: x => new { x.tenant_id, x.reverses_entry_id },
                        principalSchema: "accounting",
                        principalTable: "journal_entries",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_entries_periods_tenant_id_period_id",
                        columns: x => new { x.tenant_id, x.period_id },
                        principalSchema: "accounting",
                        principalTable: "periods",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "journal_lines",
                schema: "accounting",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    tenant_id = table.Column<Guid>(type: "uuid", nullable: false),
                    journal_entry_id = table.Column<Guid>(type: "uuid", nullable: false),
                    account_id = table.Column<Guid>(type: "uuid", nullable: false),
                    debit = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false),
                    credit = table.Column<decimal>(type: "numeric(19,4)", precision: 19, scale: 4, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_journal_lines", x => x.id);
                    table.CheckConstraint("ck_journal_lines_sides", "debit >= 0 AND credit >= 0 AND (debit = 0 OR credit = 0) AND (debit > 0 OR credit > 0)");
                    table.ForeignKey(
                        name: "FK_journal_lines_accounts_tenant_id_account_id",
                        columns: x => new { x.tenant_id, x.account_id },
                        principalSchema: "accounting",
                        principalTable: "accounts",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_journal_lines_journal_entries_tenant_id_journal_entry_id",
                        columns: x => new { x.tenant_id, x.journal_entry_id },
                        principalSchema: "accounting",
                        principalTable: "journal_entries",
                        principalColumns: new[] { "tenant_id", "id" },
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_accounts_tenant_id_company_id_code",
                schema: "accounting",
                table: "accounts",
                columns: new[] { "tenant_id", "company_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_accounts_tenant_id_parent_account_id",
                schema: "accounting",
                table: "accounts",
                columns: new[] { "tenant_id", "parent_account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_company_settings_tenant_id_company_id",
                schema: "accounting",
                table: "company_settings",
                columns: new[] { "tenant_id", "company_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_tenant_id_company_id_fiscal_year_number",
                schema: "accounting",
                table: "journal_entries",
                columns: new[] { "tenant_id", "company_id", "fiscal_year", "number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_tenant_id_period_id",
                schema: "accounting",
                table: "journal_entries",
                columns: new[] { "tenant_id", "period_id" });

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_tenant_id_posting_key",
                schema: "accounting",
                table: "journal_entries",
                columns: new[] { "tenant_id", "posting_key" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_journal_entries_tenant_id_reverses_entry_id",
                schema: "accounting",
                table: "journal_entries",
                columns: new[] { "tenant_id", "reverses_entry_id" },
                unique: true,
                filter: "\"reverses_entry_id\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_tenant_id_account_id",
                schema: "accounting",
                table: "journal_lines",
                columns: new[] { "tenant_id", "account_id" });

            migrationBuilder.CreateIndex(
                name: "IX_journal_lines_tenant_id_journal_entry_id",
                schema: "accounting",
                table: "journal_lines",
                columns: new[] { "tenant_id", "journal_entry_id" });

            migrationBuilder.CreateIndex(
                name: "IX_periods_tenant_id_company_id_start_date",
                schema: "accounting",
                table: "periods",
                columns: new[] { "tenant_id", "company_id", "start_date" },
                unique: true);

            migrationBuilder.Sql(
                """
                ALTER TABLE accounting.company_settings ENABLE ROW LEVEL SECURITY;
                ALTER TABLE accounting.company_settings FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON accounting.company_settings
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE accounting.accounts ENABLE ROW LEVEL SECURITY;
                ALTER TABLE accounting.accounts FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON accounting.accounts
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE accounting.periods ENABLE ROW LEVEL SECURITY;
                ALTER TABLE accounting.periods FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON accounting.periods
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE accounting.journal_entries ENABLE ROW LEVEL SECURITY;
                ALTER TABLE accounting.journal_entries FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON accounting.journal_entries
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                ALTER TABLE accounting.journal_lines ENABLE ROW LEVEL SECURITY;
                ALTER TABLE accounting.journal_lines FORCE ROW LEVEL SECURITY;
                CREATE POLICY tenant_isolation ON accounting.journal_lines
                    USING (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid)
                    WITH CHECK (tenant_id = nullif(current_setting('app.tenant_id', true), '')::uuid);

                CREATE FUNCTION accounting.reject_journal_mutation()
                RETURNS trigger AS $$
                BEGIN
                    RAISE EXCEPTION 'accounting journal history is immutable';
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER journal_entries_immutable
                    BEFORE UPDATE OR DELETE ON accounting.journal_entries
                    FOR EACH ROW EXECUTE FUNCTION accounting.reject_journal_mutation();
                CREATE TRIGGER journal_lines_immutable
                    BEFORE UPDATE OR DELETE ON accounting.journal_lines
                    FOR EACH ROW EXECUTE FUNCTION accounting.reject_journal_mutation();

                CREATE FUNCTION accounting.assert_journal_balanced()
                RETURNS trigger AS $$
                DECLARE
                    line_count integer;
                    total_debit numeric(19,4);
                    total_credit numeric(19,4);
                BEGIN
                    SELECT COUNT(*), COALESCE(SUM(debit), 0), COALESCE(SUM(credit), 0)
                    INTO line_count, total_debit, total_credit
                    FROM accounting.journal_lines
                    WHERE tenant_id = NEW.tenant_id AND journal_entry_id = NEW.id;
                    IF line_count < 2 OR total_debit <= 0 OR total_debit <> total_credit THEN
                        RAISE EXCEPTION 'unbalanced journal entry %', NEW.id;
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE CONSTRAINT TRIGGER journal_entries_balanced
                    AFTER INSERT ON accounting.journal_entries
                    DEFERRABLE INITIALLY DEFERRED
                    FOR EACH ROW EXECUTE FUNCTION accounting.assert_journal_balanced();

                CREATE FUNCTION accounting.validate_journal_line()
                RETURNS trigger AS $$
                DECLARE
                    entry_company uuid;
                    entry_period uuid;
                    period_state text;
                    account_company uuid;
                    account_postable boolean;
                    account_active boolean;
                BEGIN
                    SELECT company_id, period_id INTO entry_company, entry_period
                    FROM accounting.journal_entries
                    WHERE tenant_id = NEW.tenant_id AND id = NEW.journal_entry_id;
                    SELECT status INTO period_state
                    FROM accounting.periods
                    WHERE tenant_id = NEW.tenant_id AND id = entry_period;
                    SELECT company_id, is_postable, is_active
                    INTO account_company, account_postable, account_active
                    FROM accounting.accounts
                    WHERE tenant_id = NEW.tenant_id AND id = NEW.account_id;
                    IF entry_company IS NULL OR account_company IS NULL
                       OR entry_company <> account_company
                       OR account_postable IS NOT TRUE
                       OR account_active IS NOT TRUE THEN
                        RAISE EXCEPTION 'invalid journal line account or company';
                    END IF;
                    IF period_state IS DISTINCT FROM 'open' THEN
                        RAISE EXCEPTION 'journal period is not open';
                    END IF;
                    RETURN NEW;
                END;
                $$ LANGUAGE plpgsql;

                CREATE TRIGGER journal_lines_validate
                    BEFORE INSERT ON accounting.journal_lines
                    FOR EACH ROW EXECUTE FUNCTION accounting.validate_journal_line();
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "company_settings",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "journal_lines",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "accounts",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "journal_entries",
                schema: "accounting");

            migrationBuilder.DropTable(
                name: "periods",
                schema: "accounting");

            migrationBuilder.Sql(
                """
                DROP FUNCTION IF EXISTS accounting.validate_journal_line();
                DROP FUNCTION IF EXISTS accounting.assert_journal_balanced();
                DROP FUNCTION IF EXISTS accounting.reject_journal_mutation();
                """);
        }
    }
}
