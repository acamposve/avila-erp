# R2-04 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Inventory/Avila.Modules.Inventory.Contracts/InventoryOperationsContracts.cs` | Comandos y DTOs de operaciones, aprobaciones, conteos, lotes, reorder y UoM |
| Contratos existentes | `src/Modules/Inventory/Avila.Modules.Inventory.Contracts/InventoryContracts.cs` | Lot opcional en receipt/issue y `StockMovementDto` |
| Modelo de operaciones | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryOperationsModels.cs` | Entidades de conversiones, lotes, reservas, reorder, transferencias, ajustes y conteos |
| Contexto | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryDbContext.cs` | DbSets, constraints, FKs compuestas, checks, índices y lot en movimientos |
| Ledger base | `src/Modules/Inventory/Avila.Modules.Inventory/StockLedgerService.cs` | Receipt/issue y soporte de lote |
| Operaciones | `src/Modules/Inventory/Avila.Modules.Inventory/StockLedgerService.Operations.cs` | UoM, lotes, reorder, reservas y helpers de bloqueo/balance/movimiento |
| Controles | `src/Modules/Inventory/Avila.Modules.Inventory/StockLedgerService.Controls.cs` | Transferencias, ajustes aprobados, conteos y sus reglas |
| Matemática | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryOperationsMath.cs` | Conversión UoM y sugerencia de reposición |
| Módulo | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryModule.cs` | Expone toda la operación mediante `IInventoryModule` |
| Aprobaciones | `src/Avila.Platform/Approvals/ApprovalService.cs` | `RequiresApprovalAsync` para decidir si un ajuste requiere aprobación |
| Migración Inventory | `src/Modules/Inventory/Avila.Modules.Inventory/Migrations/20261219103932_AddInventoryOperations.cs` | Tablas, columnas, constraints, RLS y triggers de inmutabilidad |
| Migración Platform | `src/Avila.Platform/Migrations/20261219103951_RegisterInventoryOperationsRlsPolicies.cs` | Registro de las nuevas tablas en `rls_policy_registry` |
| Permisos DB | `ops/postgres/roles.sql` | Grants de `avila_app`; tablas mutables y append-only |
| API stock | `src/Avila.Api/Inventory/InventoryStockEndpoints.cs` | Lot opcional en receipt/issue |
| API operaciones | `src/Avila.Api/Inventory/InventoryOperationsEndpoints.cs` | Endpoints permission-checked de operaciones, ajustes, conteos y lotes |
| Registro API | `src/Avila.Api/Program.cs` | Mapea los nuevos endpoints |
| Exportación | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryExportContributor.cs` | Export schema v3 con todas las entidades nuevas |
| Pruebas unitarias | `tests/Avila.UnitTests/StockValuationTests.cs` | Valoración, conversión y reorder |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/InventoryOperationsTests.cs` | Seis escenarios de operaciones y concurrencia |
| Pruebas HTTP | `tests/Avila.ProductionTests/InventoryOperationsHttpTests.cs` | Autorización, idempotencia y endpoint de reservas |

## Contratos y límites

- Inventory sigue siendo dueño de saldos, movimientos, reservas, transferencias, ajustes, conteos, lotes y valoración.
- Las operaciones de stock pasan por `IInventoryModule`; ningún módulo consumidor debe escribir tablas de Inventario.
- Las tablas de movimiento, transferencia y ajustes/conteos publicados son inmutables; las correcciones requieren movimientos compensatorios.
- Los movimientos y saldos usan `decimal` con escalas explícitas; los totales se redondean con la política ADR-010.

## Fuera de alcance

- Consumir reservas automáticamente al entregar/facturar (se planifica para Ventas, R2-08).
- FEFO, bloqueo por vencimiento y recosteo retroactivo.
- Costeo contable y asientos.
- Tasas, formatos o reglas fiscales/laborales.
