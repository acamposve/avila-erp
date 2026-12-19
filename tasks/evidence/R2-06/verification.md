# R2-06 — Verification

**Task:** Purchasing (R2-06) · **Branch:** `feature/r2-06-purchasing` · **PR:** [#39](https://github.com/acamposve/avila-erp/pull/39)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Supplier-scoped purchase orders | `purchasing.suppliers` and `purchase_orders`; supplier FK and currency; order approval threshold test | **Pass** |
| Goods receipts with stock/kardex/lots/UoM | Receipt calls `IInventoryModule`; conversion factor stored; lot and UoM test; stock/lot/kardex consistency | **Pass** |
| Vendor returns/reversals | Return validates received-minus-returned, issues compensating stock and emits AP reversal hook | **Pass** |
| AP/costing hooks | Receipt and return outbox events carry supplier, amount, currency, cost and stock costing lines | **Pass** |
| R2-05 tax snapshot wiring | Purchase order captures a `purchase_order` tax snapshot; totals come from the snapshot and remain pending validation | **Pass** |
| Immutable/reversible records | Posted receipts and returns are append-only and tested against direct mutation; returns are compensating documents | **Pass** |
| Idempotency | Purchase order, receipt and return source/idempotency keys; receipt replay returns the same receipt | **Pass** |
| Rollback on failure | Over-receipt and over-return tests leave stock unchanged; stock, receipt, order and outbox share one transaction | **Pass** |
| RLS, registry and grants | Seven Purchasing tables have forced RLS; Platform registry migration and `roles.sql` grants; RLS catalog test includes `purchasing` | **Pass** |
| Permission-checked API | HTTP tests cover member denial, missing idempotency header, owner order/receipt and replay | **Pass** |
| EF migrations | `AddPurchasing`, `StrengthenPurchasingForeignKeys` and Platform registry migration; no pending model changes | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 9 unit + 19 integration + 118 production = **146/146** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/PurchasingMathTests.cs`: quantity, UoM base quantity, base unit cost and currency validation.
- `tests/Avila.ProductionTests/PurchasingTests.cs`: tax snapshot, approval, UoM/lot receipt, stock/kardex consistency, idempotency, over-receipt rollback, vendor return and outbox hooks.
- `tests/Avila.ProductionTests/PurchasingHttpTests.cs`: authorization and idempotency for order and goods-receipt endpoints.

## Qué no se probó

- No se probó factura de compra ni validación de tres vías.
- No se probó concurrencia de dos recepciones simultáneas; el bloqueo de orden existe, pero no tiene prueba concurrente dedicada.
- No se probaron servicios, landed costs, FX ni retenciones.

## Riesgos residuales

- La orden de compra no tiene comando de edición, pero la inmutabilidad de su contenido se apoya en el contrato de aplicación, no en un trigger de columnas.
- El costo de CxP de una devolución usa el costo neto de la recepción; el movimiento de inventario usa el costo promedio vigente. Las diferencias de valoración deben resolverse en R2-07/contabilidad.
- El snapshot fiscal de la orden queda pendiente de validación legal; no se usa para emitir comprobantes.
