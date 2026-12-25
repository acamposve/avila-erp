# R2-DEC-026 — Verification

## Cobertura obligatoria

| Requisito de DEC-026 / tarea | Evidencia | Resultado |
|---|---|---|
| Regla configurada para VES | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `SalesR2HttpTests.Sales_pricing_and_discount_approval_endpoints_work_for_scoped_member` | pass |
| Regla configurada para USD | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx` | pass |
| Umbrales independientes para ambas monedas | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `ConfigurationApprovalTests.Currency_thresholds_are_independent_and_tenant_scoped` | pass |
| Comparación de importes en la moneda correspondiente | `SalesPricingTests.Currency_rules_use_independent_thresholds_without_fx`; `ConfigurationApprovalTests.Approval_request_must_match_currency_and_amount` | pass |
| Ausencia de regla para una moneda | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote`; `SalesPricingTests.Rule_for_another_currency_does_not_authorize_discounted_quote`; `ConfigurationApprovalTests.Approval_without_currency_rule_reports_missing_and_does_not_require_approval` | pass |
| Cotización sin descuento cuando no existe regla | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote` | pass |
| Descuento que requiere aprobación cuando no existe regla | `SalesPricingTests.Missing_currency_rule_blocks_discounted_quote_but_not_plain_quote` | pass; falla cerrado |
| Solicitud, aprobación y rechazo de descuentos | `SalesPricingTests.Discount_above_threshold_requires_approval_and_blocks_confirmation`; `SalesPricingTests.Rejected_discount_approval_still_blocks_confirmation` | pass |
| Prevención de autoaprobación | `ConfigurationApprovalTests.Missing_approval_blocks_operation_and_segregation_is_enforced` | pass |
| Aislamiento entre tenants | `ConfigurationApprovalTests.Currency_thresholds_are_independent_and_tenant_scoped`; RLS forzada de las tablas de aprobación | pass |
| Idempotencia | `SalesPricingTests.Discount_policy_configuration_is_idempotent_per_currency`; replay de cotización y confirmación en `SalesR2HttpTests` | pass |
| Compatibilidad con reglas existentes y su configuración | `ConfigurationApprovalTests.Legacy_rule_without_currency_is_pending_and_ignored`; `ApprovalRuleMigrationTests.Legacy_rules_without_currency_are_deactivated_and_never_activated_silently` | pass |
| Restricciones de persistencia | `ConfigurationApprovalTests.Rule_without_currency_cannot_be_active`; `ConfigurationApprovalTests.Duplicate_currency_rule_is_rejected_by_database` | pass |
| Misma regla se actualiza por moneda | `ConfigurationApprovalTests.Rule_configuration_updates_the_same_currency_rule` | pass |
| Compras e inventario pasan la moneda del documento | `PurchasingTests`; `InventoryOperationsTests` (reglas VES) | pass |

## Verificación de migración

- migración nueva: `20261225185904_AddApprovalCurrencyRules`;
- `has-pending-model-changes`: sin cambios pendientes;
- script generado: agrega `currency`, desactiva reglas legadas antes de la restricción, crea unicidad por tipo/moneda y conserva unicidad parcial para pendientes;
- prueba de actualización desde la migración anterior: una regla activa sin moneda queda inactiva, una solicitud legada conserva `currency = NULL` y activar la regla sin moneda es rechazado por la base de datos;
- la suite completa aplica todas las migraciones en una base PostgreSQL 18 limpia.

## Qué no se probó

- Segmentación de reglas por compañía (fuera de alcance).
- Conversión FX (fuera de alcance).
- Eliminación de `required_role` (no autorizada).
- Despliegue o migración en entornos compartidos.
- Verificación humana formal de T-017.

## Riesgos residuales

- Las reglas existentes de compras e inventario quedan pendientes de moneda y esos módulos conservan la semántica de umbral opcional.
- Las solicitudes históricas con `currency IS NULL` no satisfacen la nueva verificación de moneda.
- El despliegue debe coordinar código y migración; versiones anteriores consultan reglas solo por tipo.
