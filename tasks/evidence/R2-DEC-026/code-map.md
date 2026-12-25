# R2-DEC-026 — Code map

| Área | Archivo | Cambio |
|---|---|---|
| Servicio de aprobación | `src/Avila.Platform/Approvals/ApprovalService.cs` | Evaluación por moneda, moneda en reglas/solicitudes, validación y resultado explícito |
| Persistencia | `src/Avila.Platform/Persistence/PlatformDbContext.cs` | `currency` en reglas y solicitudes, unicidad por tipo/moneda, restricción de reglas pendientes |
| Migración | `src/Avila.Platform/Migrations/20261225185904_AddApprovalCurrencyRules.cs` | Columnas, unicidades, restricción y desactivación de reglas existentes |
| Ventas | `src/Modules/Sales/Avila.Modules.Sales/SalesOperationsModule.cs` | Regla por moneda, fallo cerrado sin regla, verificación de solicitud por importe/moneda |
| Contrato de ventas | `src/Modules/Sales/Avila.Modules.Sales.Contracts/SalesR2Contracts.cs` | `Currency` en comando y DTO de política |
| API | `src/Avila.Api/Sales/SalesEndpoints.cs` | `Currency` en la política de descuentos |
| Compras | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingModule.cs` | Evaluación y solicitud con moneda de la orden |
| Inventario | `src/Modules/Inventory/Avila.Modules.Inventory/StockLedgerService.Controls.cs` | Evaluación, solicitud y verificación con moneda del ajuste |
| Decisiones | `docs/decisions/DEC-026-approval-currency-thresholds.md` | Decisión aprobada, modelo, migración y consecuencias |
| Auditoría | `docs/architecture/required-role-audit.md` | Evidencia y recomendación sobre `required_role` |
| Documentación funcional | `docs/architecture/sales-engine.md`, `t-017-post-review.md`, `security.md`, `documentation-review.md`, requisitos y dominio | Estado y reglas por moneda; O-09/O-10/O-11/O-12 |
| Pruebas | `tests/Avila.ProductionTests/ConfigurationApprovalTests.cs`, `SalesPricingTests.cs`, `ApprovalRuleMigrationTests.cs`, `PurchasingTests.cs`, `InventoryOperationsTests.cs`, `SalesR2HttpTests.cs` | Cobertura de moneda, ausencia, aislamiento, idempotencia, restricciones y migración |

## Fuera de este cambio

- Segmentación por compañía.
- Conversión FX.
- Eliminación de `required_role`.
- `T-017` no se declara `verified`.
