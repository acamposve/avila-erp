# R2-09 — Verification

**Task:** Fiscal Billing & Notes (R2-09) · **Branch:** `feature/r2-09-fiscal-billing` · **PR:** [#42](https://github.com/acamposve/avila-erp/pull/42)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Invoice from confirmed order | Consumes actual `sales.order.confirmed` event; requires order status `confirmed` | **Pass** |
| Snapshot preservation | Invoice stores the `sales_order` snapshot id, identical totals and line bases; no tax recalculation | **Pass** |
| Company fiscal profile | Invoice is rejected when `FiscalProfileComplete` is false and no invoice/consumption is persisted | **Pass** |
| Document numbering/sequencing hooks | Invoice, credit note and debit note use `DocumentNumberService` inside the transaction | **Pass** |
| Credit notes and reversal semantics | Partial credit note (1 of 2 units) yields 116; second credit note clears the remainder; third exceeds and is rejected; invoice remains unchanged | **Pass** |
| Debit notes | Debit note computes its own R2-05 snapshot, totals 58 for base 50 + 16% synthetic test tax, and references the invoice | **Pass** |
| Immutable/reversible records | Invoice, line, note and consumption tables have update/delete-blocking triggers; credit notes reverse without editing the invoice | **Pass** |
| Replay | Invoice event, credit note and debit note replays return the same documents | **Pass** |
| Cross-tenant denial | Other tenant cannot read the invoice or consume the confirmed-order event | **Pass** |
| Rollback on failure | Incomplete fiscal profile and over-credit failures leave invoice/note state unchanged; no extra credit note persisted | **Pass** |
| RLS, registry and grants | Seven new Billing tables have forced RLS, Platform registry rows and role grants | **Pass** |
| Permission-checked API | HTTP tests cover member denial, missing idempotency and owner invoice/credit/debit operations | **Pass** |
| Export | Billing export contains invoice, invoice-line, credit-note, debit-note and consumption records | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 14 unit + 19 integration + 129 production = **162/162** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/FiscalBillingMathTests.cs`: proportional credit, residual protection and quantity normalization.
- `tests/Avila.ProductionTests/FiscalBillingTests.cs`: real order event → invoice, snapshot preservation, partial/final/over-credit notes, debit note, incomplete fiscal profile, cross-tenant, rollback, replay and export.
- `tests/Avila.ProductionTests/FiscalBillingHttpTests.cs`: HTTP authorization and idempotency.

## Qué no se probó

- No se probó autorización/reporte contra proveedor fiscal.
- No se probó formato SENIAT, impresión gráfica ni libro fiscal.
- No se probó CxC, cobros, asientos, stock físico ni entrega.
- No se probó una anulación validada de factura.
- No se probó una cancelación de pedido entre el evento confirmado y la emisión de la factura.

## Riesgos residuales

- La factura local no es una emisión fiscalmente autorizada; el estado de validación del snapshot y las decisiones abiertas lo reflejan.
- La factura no revalida el estado actual del pedido si se canceló después del evento.
- Las reservas permanecen activas; el flujo de entrega deberá consumirlas o liberarlas una sola vez.
- La nota de crédito no guarda desglose de impuestos por componente por línea; el snapshot original lo conserva.
