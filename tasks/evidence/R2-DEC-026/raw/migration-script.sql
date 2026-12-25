The Entity Framework tools version '10.0.3' is older than that of the runtime '10.0.4'. Update the tools for the latest features and bug fixes. See https://aka.ms/AAc1fbw for more information.
START TRANSACTION;
DROP INDEX platform."IX_approval_rules_tenant_id_type";

DROP INDEX platform."IX_approval_requests_tenant_id_type_entity_id_status";

ALTER TABLE platform.approval_rules ADD currency character varying(3);

ALTER TABLE platform.approval_requests ADD currency character varying(3);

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

CREATE UNIQUE INDEX "IX_approval_rules_tenant_id_type" ON platform.approval_rules (tenant_id, type) WHERE currency IS NULL;

CREATE UNIQUE INDEX "IX_approval_rules_tenant_id_type_currency" ON platform.approval_rules (tenant_id, type, currency) WHERE currency IS NOT NULL;

ALTER TABLE platform.approval_rules ADD CONSTRAINT ck_approval_rules_currency CHECK ((currency IS NULL AND NOT is_active) OR (currency IS NOT NULL AND currency ~ '^[A-Z]{3}$'));

CREATE INDEX "IX_approval_requests_tenant_id_type_entity_id_currency_status" ON platform.approval_requests (tenant_id, type, entity_id, currency, status);

INSERT INTO platform.__ef_migrations_history ("MigrationId", "ProductVersion")
VALUES ('20261225185904_AddApprovalCurrencyRules', '10.0.4');

COMMIT;


