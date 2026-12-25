# R2-DEC-026 — Verification

## Cobertura de DEC-026

| Requisito | Evidencia | Resultado |
|---|---|---|
| Regla configurada para VES | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `SalesR2HttpTests.Sales_pricing_and_discount_approval_endpoints_work_for_scoped_member` | pass |
| Regla configurada para USD | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx` | pass |
| Umbrales independientes para ambas monedas | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `ApprovalRuleAdministrationTests.Administrator_configures_all_types_per_currency_and_audits_changes` | pass |
| Comparación de importes en la moneda correspondiente | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `ConfigurationApprovalTests.Approval_request_must_match_currency_and_amount` | pass |
| Ausencia de regla para una moneda | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote`; `SalesPricingTests.Rule_for_another_currency_does_not_authorize_discounted_quote`; `ConfigurationApprovalTests.Approval_without_currency_rule_reports_missing_and_does_not_require_approval` | pass |
| Cotización sin descuento cuando no existe regla | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote` | pass |
| Descuento que requiere aprobación cuando no existe regla | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote` | pass; falla cerrado |
| Solicitud, aprobación y rechazo de descuentos | `SalesPricingTests.Discount_above_threshold_requires_approval_and_blocks_confirmation`; `SalesPricingTests.Rejected_discount_approval_still_blocks_confirmation` | pass |
| Prevención de autoaprobación | `ConfigurationApprovalTests.Missing_approval_blocks_operation_and_segregation_is_enforced` | pass |
| Aislamiento entre tenants | `ConfigurationApprovalTests.Currency_thresholds_are_independent_and_tenant_scoped`; `ApprovalRuleAdministrationTests.Configuration_is_tenant_scoped` | pass |
| Idempotencia del registro y de la configuración | `ApprovalRuleAdministrationTests.Rule_configuration_is_idempotent_and_changes_the_request_hash`; `SalesPricingTests.Discount_policy_configuration_is_idempotent_per_currency`; replay de cotización/confirmación en `SalesR2HttpTests` | pass |
| Compatibilidad con reglas existentes y su configuración | `ConfigurationApprovalTests.Legacy_rule_without_currency_is_pending_and_ignored`; `ApprovalRuleAdministrationTests.Legacy_rule_without_currency_is_listed_as_pending_and_not_activated`; `ApprovalRuleMigrationTests.Legacy_rules_without_currency_are_deactivated_and_never_activated_silently` | pass |
| Reglas históricas sin moneda inactivas | Las mismas pruebas de legado; la regla conserva `currency IS NULL` e `is_active = false` | pass |
| Restricciones de persistencia | `ConfigurationApprovalTests.Rule_without_currency_cannot_be_active`; `Duplicate_currency_rule_is_rejected_by_database` | pass |
| Configuración para Ventas, Compras e Inventario | `ApprovalRuleAdministrationTests.Administrator_configures_all_types_per_currency_and_audits_changes`; `ApprovalRuleAdministrationHttpTests`; `PurchasingTests` e `InventoryOperationsTests` usan la vía central | pass |
| Configuración independiente de VES y USD | `ApprovalRuleAdministrationTests.Administrator_configures_all_types_per_currency_and_audits_changes`; `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx` | pass |
| Rechazo de monedas inexistentes | `CurrencyCodeTests`; `ApprovalRuleAdministrationTests.Unknown_currency_type_or_threshold_is_rejected`; `ApprovalRuleAdministrationHttpTests`; normalizadores de todos los módulos con `ABC` | pass |
| Protección RBAC de la configuración | `ApprovalRuleAdministrationTests.Member_cannot_configure_or_read_rules_while_admin_role_can`; `ApprovalRuleAdministrationHttpTests` | pass |
| Auditoría de cambios | `ApprovalRuleAdministrationTests.Administrator_configures_all_types_per_currency_and_audits_changes` (before/after y correlación); HTTP action count | pass |
| Operaciones sin descuento o sin necesidad de aprobación | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote`; `PayablesTests.Receipt_and_return_events_create_idempotent_open_items` crea orden sin regla | pass |
| Operaciones que requieren aprobación sin regla | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote` | pass; falla cerrado |
| Ausencia de conversiones FX | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `SalesPricingTests.Rule_for_another_currency_does_not_authorize_discounted_quote`; el catálogo no contiene tasas | pass |
| Compras e inventario pasan la moneda del documento | `PurchasingTests`; `InventoryOperationsTests` | pass |

## Verificación de migración

- migración: `20261225185904_AddApprovalCurrencyRules`;
- `has-pending-model-changes`: sin cambios pendientes;
- script generado: agrega `currency`, desactiva reglas legadas antes de la restricción, crea unicidad por tipo/moneda y conserva unicidad parcial para pendientes;
- prueba de actualización desde la migración anterior: una regla activa sin moneda queda inactiva, una solicitud legada conserva `currency = NULL` y activar la regla sin moneda es rechazado por la base de datos;
- la suite completa aplica todas las migraciones en una base PostgreSQL 18 limpia;
- la secuencia de despliegue y el rollback están documentados en DEC-026 §7.1.

## Qué no se probó

- Segmentación de reglas por compañía (fuera de alcance).
- Conversión FX (fuera de alcance).
- Eliminación de `required_role` (no autorizada).
- Despliegue o migración en entornos compartidos.
- Verificación humana formal de T-017.
- Actualización automática del catálogo ISO desde la URL (el procedimiento es manual y está documentado).

## Riesgos residuales

- Las reglas existentes de compras e inventario quedan pendientes de moneda y esos módulos conservan la semántica de umbral opcional.
- Las solicitudes históricas con `currency IS NULL` no satisfacen la nueva verificación de moneda.
- El despliegue debe coordinar código y migración; versiones anteriores consultan reglas solo por tipo.
- El catálogo ISO es de aplicación; las restricciones SQL conservan solo la validación sintáctica.
