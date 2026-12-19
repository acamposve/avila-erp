# R2-07 — Verification

**Task:** Payables / CxP (R2-07) · **Branch:** `feature/r2-07-payables` · **PR:** [#40](https://github.com/acamposve/avila-erp/pull/40)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| AP open-item/liability tracking | Signed `purchasing.payables`; positive receipt open items and negative return/credit items; open-balance query | **Pass** |
| Partial/full settlement and payment allocation | Payment 120 allocated 100 + 20; one item settled, one partial; replay returns same payment | **Pass** |
| Overpayment protection | Payment allocated above open balance is rejected; open balance and payment count stay unchanged | **Pass** |
| Credit/debit adjustments or reversal entries | Manual signed adjustments; a negative credit is applied against a positive open item | **Pass** |
| Aging/open-balance queries | Supplier aging test covers due-date buckets, due-date fallback to document date, open credits and net balance | **Pass** |
| Idempotent R2-06 event consumption | Actual receipt and vendor-return outbox events are consumed once; replay returns the same open item; a second positive/negative item is created per source | **Pass** |
| Event-to-open-item consistency | Receipt hook 200 → +200 AP; return hook -100 → -100 AP; 200 + (-100) = 100 net open | **Pass** |
| Cross-tenant denial | Event consumption and open/aging queries under another tenant return nothing/are denied | **Pass** |
| Rollback on failure | Failed overpayment leaves payable unchanged and creates no payment | **Pass** |
| Immutable/reversible history | Payment, allocation, credit-application and event-consumption tables are append-only; returns/credits are separate entries | **Pass** |
| RLS, registry and grants | Five new tables have forced RLS; Platform registry and `roles.sql` grants; live RLS catalog test covers `purchasing` | **Pass** |
| Permission-checked API | HTTP tests cover missing idempotency header, member denial, owner adjustment/payment, replay and aging | **Pass** |
| Export | Purchasing export contains payable, payment, allocation, credit-application and event-consumption records | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 11 unit + 19 integration + 121 production = **151/151** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/PayablesMathTests.cs`: payment/allocation invariants, status and aging buckets.
- `tests/Avila.ProductionTests/PayablesTests.cs`: actual R2-06 event consumption, replay, cross-tenant, adjustment, payment, overpayment, credit application, aging and export.
- `tests/Avila.ProductionTests/PayablesHttpTests.cs`: API authorization, idempotency, replay and aging.

## Qué no se probó

- No se probó concurrencia simultánea de pagos, créditos o consumos.
- No se probó una pasarela de pago, caja, banco ni conciliación.
- No se probó factura de compra ni tres vías.
- No se probaron diferencias FX, retenciones, anticipos ni remanentes no aplicados.

## Riesgos residuales

- El consumo es explícito; falta un worker programado en R3 para procesar el outbox automáticamente.
- La inmutabilidad de columnas de origen en `payables` se apoya en el contrato de aplicación; los documentos derivados e historial de liquidación sí tienen triggers.
- El aging de partidas sin `due_date` usa la fecha del documento; no se inventan condiciones de pago.
- Los pagos deben asignarse completos; el remanente y los anticipos quedan para el alcance de tesorería posterior.
