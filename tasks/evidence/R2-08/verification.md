# R2-08 — Verification

**Task:** Sales & Reservations (R2-08) · **Branch:** `feature/r2-08-sales-reservations` · **PR:** [#41](https://github.com/acamposve/avila-erp/pull/41)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Quotes/sales orders | New tax-engine-backed quote and confirmed order APIs; order DTO includes tax snapshot and reservation IDs | **Pass** |
| Stock reservation wiring | Each inventory line calls `IInventoryModule.ReserveStockAsync`; reservation id stored; cancellation releases via `ReleaseReservationAsync` | **Pass** |
| Concurrent stock reservation | Two parallel confirmations against 3 units produce one order and one `INVENTORY_STOCK_INSUFFICIENT` failure; reserved remains 2 | **Pass** |
| Concurrent credit-limit validation | Two parallel orders against a 232 limit produce one order and one `SALES_CREDIT_LIMIT_EXCEEDED` failure | **Pass** |
| R2-05 tax calculation/snapshot | Quote uses `CalculateTaxAsync`; confirmation creates `sales_order` snapshot; test verifies snapshot total | **Pass** |
| No unvalidated tax rules | Sales accepts rule selections and consumes R2-05; no legal rates, withholding or emission rules in Sales | **Pass** |
| Confirmed-order immutability | Triggers reject updates/deletes of confirmed orders/lines except cancellation status transition; cancellation releases reservations | **Pass** |
| Rollback on failure | Quote with an out-of-stock second line creates no order, reservation or stock reservation and leaves the quote draft | **Pass** |
| Replay handling | Quote, order confirmation and cancellation replays with the same idempotency keys return the same documents | **Pass** |
| Cross-tenant denial | Other tenant cannot read the quote/order or confirm the quote | **Pass** |
| RLS, registry and grants | `customer_credit_profiles` and `order_reservations` have forced RLS, Platform registry rows and grants | **Pass** |
| Permission-checked API | HTTP tests cover missing idempotency, member denial and owner quote/order/credit operations | **Pass** |
| Export | Sales export contains quote, order, order lines and order reservation records | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 13 unit + 19 integration + 126 production = **158/158** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/SalesMathTests.cs`: normalization, currency, credit-limit math.
- `tests/Avila.ProductionTests/SalesReservationsTests.cs`: real tax snapshot, stock reservation, cancellation, replay, cross-tenant denial, rollback, concurrent stock and concurrent credit.
- `tests/Avila.ProductionTests/SalesR2HttpTests.cs`: HTTP authorization and idempotency.

## Qué no se probó

- No se probó concurrencia con una base de datos externa real fuera de Testcontainers.
- No se probaron entregas, facturación, CxC, devoluciones ni comisiones.
- No se probó una excepción de crédito aprobada por un responsable.
- No se probaron líneas de servicio en un flujo completo de confirmación/cancelación.

## Riesgos residuales

- El límite de crédito usa pedidos confirmados, no saldo de CxC; R2-10 debe ampliar la exposición.
- La API R2 convive con el flujo legacy R1 de SalesModule; el legacy no usa reservas ni el motor tributario y no debe usarse como sustituto del flujo R2.
- La selección de lote/ubicación y la UoM de venta quedan en la UoM base del artículo.
- El snapshot fiscal está pendiente de validación legal; no se emite comprobante.
