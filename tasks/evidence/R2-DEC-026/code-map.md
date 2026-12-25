# R2-DEC-026 — Code map

| Área | Archivo | Cambio |
|---|---|---|
| Servicio de aprobación | `src/Avila.Platform/Approvals/ApprovalService.cs` | Evaluación por moneda, moneda en reglas/solicitudes, validación de tipo/moneda, auditoría antes/después y listado |
| Administración central | `src/Avila.Platform/Approvals/ApprovalRuleAdministrationService.cs` | RBAC, idempotencia, configuración y listado central de reglas |
| Catálogo de tipos | `src/Avila.Platform/Approvals/ApprovalTypes.cs` | Tipos soportados: Ventas, Compras e Inventario |
| Catálogo ISO | `src/Avila.SharedKernel/CurrencyCode.cs` | Validación central contra ISO 4217 |
| Lista ISO generada | `src/Avila.SharedKernel/Iso4217CurrencyCodes.g.cs` | 176 códigos de SIX Group List One (2026-09-17), sin `XXX`/`XTS` |
| API administrativa | `src/Avila.Api/Administration/AdministrationEndpoints.cs` | `GET/PUT /api/v1/administration/approval-rules`; RBAC, idempotencia y errores |
| API de ventas | `src/Avila.Api/Sales/SalesEndpoints.cs` | Retirada la ruta específica `PUT /api/v1/sales/discount-policy` |
| Persistencia | `src/Avila.Platform/Persistence/PlatformDbContext.cs` | `currency` en reglas y solicitudes, unicidad por tipo/moneda, restricción de reglas pendientes |
| Migración | `src/Avila.Platform/Migrations/20261225185904_AddApprovalCurrencyRules.cs` | Columnas, unicidades, restricción, desactivación y comentarios; sin moneda inferida |
| Ventas | `src/Modules/Sales/Avila.Modules.Sales/SalesOperationsModule.cs` | Regla por moneda, fallo cerrado sin regla, verificación de solicitud por importe/moneda |
| Contrato de ventas | `src/Modules/Sales/Avila.Modules.Sales.Contracts/SalesR2Contracts.cs` | `SalesApprovalTypes` como alias del tipo central; retirado el comando/DTO de política |
| Compras | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingModule.cs` | Tipo central y evaluación por moneda |
| Inventario | `src/Modules/Inventory/Avila.Modules.Inventory/StockLedgerService.Controls.cs` | Tipo central, evaluación, solicitud y verificación por moneda |
| Normalizadores | `SalesMath`, `PurchasingMath`, `PayablesMath`, `StockValuation`, `TaxCalculationMath`, `ReceivablesMath`, `LedgerMath` | Delegación en `CurrencyCode`, conservando el código de error del módulo |
| Decisiones | `docs/decisions/DEC-026-approval-currency-thresholds.md` | Modelo, administración central, ISO, migración y despliegue |
| Administración | `docs/architecture/approval-rule-administration.md` | Decisión técnica y funcional de la superficie central |
| Catálogo | `docs/architecture/currency-catalog.md` | Fuente, alcance, actualización y límites del catálogo ISO |
| Auditoría | `docs/architecture/required-role-audit.md` | Evidencia y recomendación sobre `required_role` |
| Documentación funcional | `sales-engine.md`, `t-017-post-review.md`, `security.md`, `documentation-review.md`, requisitos y dominio | Estado, configuración central, ISO y reglas por moneda |
| Pruebas | `ApprovalRuleAdministrationTests.cs`, `ApprovalRuleAdministrationHttpTests.cs`, `CurrencyCodeTests.cs`, `ConfigurationApprovalTests.cs`, `SalesPricingTests.cs`, `ApprovalRuleMigrationTests.cs`, `PurchasingTests.cs`, `InventoryOperationsTests.cs`, `SalesR2HttpTests.cs` | Cobertura de configuración, RBAC, ISO, auditoría, idempotencia, aislamiento y migración |

## Fuera de este cambio

- Segmentación por compañía.
- Conversión FX.
- Eliminación de `required_role`.
- `T-017` no se declara `verified`.
