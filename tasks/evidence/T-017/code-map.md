# T-017 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Entidades y contexto | `src/Modules/Sales/Avila.Modules.Sales/SalesDbContext.cs` | `PriceList`, `PriceListItem`, `CustomerPriceList`; columnas `price_list_id` y `discount_approval_request_id` |
| Contratos | `src/Modules/Sales/Avila.Modules.Sales.Contracts/SalesR2Contracts.cs` | Comandos/DTOs de precios, política y aprobación; `UnitPrice` retirado de la entrada de cotización |
| Módulo | `src/Modules/Sales/Avila.Modules.Sales/SalesOperationsModule.cs` | Resolución de precio, CRUD de listas, asignaciones, política y decisión de descuento |
| Migración Sales | `src/Modules/Sales/Avila.Modules.Sales/Migrations/20261225124604_AddPriceListsAndDiscountApproval.cs` | Tablas, columnas, constraints, índices y RLS forzada |
| Migración Platform | `src/Avila.Platform/Migrations/20261225124644_RegisterSalesPricingRlsPolicies.cs` | Registro de las tres tablas nuevas en `platform.rls_policy_registry` |
| API | `src/Avila.Api/Sales/SalesEndpoints.cs` | Endpoints de listas, asignaciones, política y aprobación; alcance de compañía en cotización |
| Aprobaciones | `src/Avila.Platform/Approvals/ApprovalService.cs` | Lectura de solicitud y verificación de aprobación por id |
| Autorización | `src/Avila.Platform/Authorization/AuthorizationService.cs` | Permiso `sales.price.manage` |
| Grants | `ops/postgres/roles.sql` | Permisos de `avila_app` sobre las tablas nuevas |
| Exportación | `src/Modules/Sales/Avila.Modules.Sales/SalesExportContributor.cs` | Exportación de listas, ítems, asignaciones y campos nuevos |
| Pruebas | `tests/Avila.ProductionTests/SalesPricingTests.cs` | Resolución, aislamiento, permisos, descuentos, auditoría y exportación |
| Pruebas HTTP | `tests/Avila.ProductionTests/SalesR2HttpTests.cs` | Flujo público con vendedor con alcance, listas y aprobación |
| Documentación | `docs/architecture/sales-engine.md`, `docs/README.md`, `docs/documentation-review.md` | Estado, alcance, reglas y revisión posterior O-09/DEC-026 |
| Tarea | `tasks/T-017-sales.md` | Estado parcial actualizado |

## Contratos y límites

- Sales solo accede a Inventory y Billing mediante `Avila.Modules.*.Contracts`; no abre tablas de otros módulos.
- El precio se resuelve en el servidor; el contrato público ya no acepta `unitPrice`.
- Las tablas nuevas tienen `tenant_id`, FKs compuestas dentro de Sales, RLS forzada y registro de política.
- La aprobación usa `ApprovalService`; no se creó un bus ni un dispatcher.

## Fuera de alcance

- Entregas, devoluciones, comisiones, canal/segmento, descuentos porcentuales/globales, wiring de crédito con CxC y reportes/UI.
