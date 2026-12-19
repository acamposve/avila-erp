# R2-03 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Inventory/Avila.Modules.Inventory.Contracts/InventoryContracts.cs` | Comandos y DTOs de recepción, emisión, saldo y kardex |
| Modelo | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryDbContext.cs` | `StockBalance`, `StockMovement`, checks, índices, FKs compuestas y claves de origen |
| Ledger | `src/Modules/Inventory/Avila.Modules.Inventory/StockLedgerService.cs` | Bloqueo, idempotencia, costo promedio, movimientos, outbox, kardex y saldos |
| Valoración | `src/Modules/Inventory/Avila.Modules.Inventory/StockValuation.cs` | Escalas y redondeo determinista del costo promedio y valor de movimiento |
| Módulo | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryModule.cs` | Expone las operaciones de stock mediante `IInventoryModule` |
| Exportación | `src/Modules/Inventory/Avila.Modules.Inventory/InventoryExportContributor.cs` | Sección de exportación v2 con saldos y movimientos |
| Migración Inventory | `src/Modules/Inventory/Avila.Modules.Inventory/Migrations/20261219102510_AddInventoryStockLedger.cs` | Tablas, constraints, policies RLS y trigger append-only |
| Migración Platform | `src/Avila.Platform/Migrations/20261219102521_RegisterInventoryStockRlsPolicies.cs` | Registro de las dos tablas en `platform.rls_policy_registry` |
| Permisos DB | `ops/postgres/roles.sql` | Grants de `avila_app`; saldos mutables, movimientos append-only |
| API | `src/Avila.Api/Inventory/InventoryStockEndpoints.cs` | Receipt, issue, balance y kardex con autorización e idempotencia |
| Registro API | `src/Avila.Api/Program.cs` | Mapea los endpoints de stock |
| Pruebas unitarias | `tests/Avila.UnitTests/StockValuationTests.cs` | Casos dorados de valoración |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/InventoryStockLedgerTests.cs` | Aislamiento, consistencia, rollback, concurrencia e idempotencia |
| Solución | `Avila.slnx` | Incluye el proyecto de pruebas unitarias |

## Contratos y límites

- Inventory es propietario de saldos, movimientos, kardex y costo promedio.
- Las alteraciones de stock pasan por `IInventoryModule`; los módulos consumidores futuros no deben escribir tablas de Inventario.
- El outbox se escribe en la misma transacción que el movimiento.
- `total_cost` es el valor firmado del movimiento (`quantity * unit_cost`, redondeado a 4); `quantity` también es firmado.

## Fuera de alcance

- Conversiones de UoM y reservas.
- Transferencias, ajustes, conteos, lotes, vencimientos, seriales y reposición.
- Recosteo retroactivo, FIFO/LIFO y contabilización.
- Tasas, formatos o reglas fiscales/laborales.
