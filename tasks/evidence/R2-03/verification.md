# R2-03 — Verification

**Task:** Inventory stock ledger (R2-03) · **Branch:** `feature/r2-03-stock-ledger` · **PR:** [#36](https://github.com/acamposve/avila-erp/pull/36)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Stock ledger on top of R2-02 catalog | `stock_balances` and `stock_movements` reference tenant-scoped items/warehouses; EF migration and DbContext model | **Pass** |
| Immutable stock movements | Append-only trigger rejects `UPDATE`; roles grant only `SELECT, INSERT` on movements | **Pass** |
| Moving-average valuation with explicit decimal scale | `StockValuation` unit tests; quantity/cost 6 decimals, movement/value 4 decimals, half-away-from-zero | **Pass** |
| Kardex query and movement consistency | Integration test checks full/open kardex lines, opening balance/average and sum of movements equals balance | **Pass** |
| Idempotency | `Idempotency-Key` ledger plus unique source key; replay and same-source retry tests | **Pass** |
| Concurrency and oversell prevention | `FOR UPDATE` balance lock plus deterministic source advisory lock; concurrent 8+8 issue test ends at balance 2 | **Pass** |
| Rollback on failure | Failed issue and explicit rollback leave balance, movements, outbox and idempotency records unchanged | **Pass** |
| Transactional outbox | Receipt and issue emit `inventory.receipt.posted` / `inventory.issue.posted` in the same transaction | **Pass** |
| Forced RLS and registry | Policies on both tables; platform migration registers both with `tenant_isolation` | **Pass** |
| Cross-tenant denial | Tenant B cannot read A's balance/kardex or post against A's item/warehouse; RLS registry checks pass | **Pass** |
| Export | Inventory contributor schema v2 includes stock balances and movements; tenant-scoped test passes | **Pass** |
| API surface and authorization | Receipt/issue/balance/kardex endpoints; mutation requires adjust, read requires read with warehouse scope; write guard applies | **Compiled; no HTTP E2E test added** |
| Build | `dotnet build Avila.slnx` with 0 warnings/errors | **Pass** |
| Full suite | 4 unit + 19 integration + 106 production = 129/129 | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/StockValuationTests.cs`: weighted average golden example, zero/negative previous quantity, validation and rounding.
- `tests/Avila.ProductionTests/InventoryStockLedgerTests.cs`: movements/kardex/outbox/RLS, idempotency and duplicate source, rollback, concurrent oversell, concurrent duplicate source.

## Qué no se probó

- No se añadió una prueba HTTP E2E para los endpoints nuevos; la suite sí compila la API y prueba el módulo, RLS y autorización subyacente.
- No se ejecutó despliegue ni migración en un entorno compartido.

## Riesgos residuales

- No implementa reservas (`reserved` queda en 0), transferencias, ajustes, conteos, lotes, vencimientos, reposición ni conversiones de UoM.
- No existe un endpoint para cambiar la política `allow_negative`.
- Las correcciones deben crear movimientos compensatorios; no se implementó aún un comando de ajuste.
