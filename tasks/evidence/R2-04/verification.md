# R2-04 — Verification

**Task:** Inventory operations (R2-04) · **Branch:** `feature/r2-04-inventory-operations` · **PR:** [#37](https://github.com/acamposve/avila-erp/pull/37)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Warehouse transfers | `StockTransfer`/`StockTransferLine`; deterministic lock order; transfer test preserves total quantity/value and emits outbox | **Pass** |
| Approved stock adjustments | `StockAdjustment` request/decide/post; ApprovalService threshold; second-person decision test; posted rows immutable | **Pass** |
| Reservations wired to reserved balances | `StockReservation`; balance `reserved` updated under balance lock; concurrent 8+8 reservation test admits one | **Pass** |
| Cycle/physical counts | `StockCount`/`StockCountLine` snapshot, count recording, immutable posting; variance reconciliation and stale count rejection | **Pass** |
| Lot/expiry tracking | `StockLot`; optional lot on receipts, issues, transfers and adjustments; lot quantity derived from movements; expiry query | **Pass** |
| Replenishment/reorder | `ReorderPoint`; min/max validation; low-stock query with suggested quantity | **Pass** |
| UoM conversions | `UomConversion`; direct/reverse conversion service; unit and PostgreSQL tests | **Pass** |
| Idempotency | Canonical request hashes exclude transport correlation/idempotency fields; replay tests and HTTP reservation replay | **Pass** |
| Concurrency/locking | Balance `FOR UPDATE`, deterministic multi-balance order, source advisory locks, balance versions | **Pass** |
| Append-only/reversible ledger | Existing movement trigger; posted adjustments/counts immutable; transfers append-only; corrections use new movements | **Pass** |
| Transactional outbox | Reservation, transfer, adjustment and count events enqueued in the same transaction | **Pass** |
| Forced RLS, registry and grants | 9 new tables have policies; Platform registry migration and `roles.sql` grants applied in PostgreSQL tests | **Pass** |
| EF migrations | `AddInventoryOperations` and Platform registry migration; no pending model changes | **Pass** |
| Permission-checked API | New endpoints require read/adjust/approval permissions; HTTP test covers missing header, member denial, owner creation and replay | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 5 unit + 19 integration + 113 production = **137/137** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/StockValuationTests.cs`: UoM conversion and reorder suggestion math.
- `tests/Avila.ProductionTests/InventoryOperationsTests.cs`: six PostgreSQL tests covering UoM/reorder, transfers, concurrent reservations, adjustment approvals, count reconciliation/staleness and lot/expiry tracking.
- `tests/Avila.ProductionTests/InventoryOperationsHttpTests.cs`: reservation endpoint authorization, idempotency header and replay lifecycle.

## Qué no se probó

- No se probó aprobación de ajustes por HTTP; la aprobación se probó a nivel de módulo con PostgreSQL real.
- No se probó FEFO, bloqueo de venta de lotes vencidos ni recosteo.
- No se ejecutó despliegue ni migración en un entorno compartido.

## Riesgos residuales

- Los comandos de stock reciben cantidades en la unidad base del artículo; la selección automática de una UoM alterna en el comando no se implementó. La conversión explícita está disponible.
- El cierre de conteos no pasa por el umbral de aprobación de ajustes; requiere permiso y es inmutable tras publicarse.
- El costo de una diferencia positiva de conteo usa el costo promedio vigente, que puede ser 0 si no había existencia; una política contable de valoración sigue pendiente.
- La política de vencimientos/FEFO queda abierta y no se inventa.
