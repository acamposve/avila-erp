# R2-10 — Verification

**Task:** Accounts Receivable / CxC (R2-10) · **Branch:** `feature/r2-10-accounts-receivable` · **PR:** [#43](https://github.com/acamposve/avila-erp/pull/43)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Signed AR open items from R2-09 events | Real invoice (+232), credit note (-116) and debit note (+58) events create distinct open items | **Pass** |
| Event-to-open-item consistency | Consumed invoice/credit/debit events produce totals 232, -116 and +58; net open balance is 174 | **Pass** |
| Event replay/idempotency | Replaying the invoice consumption returns the same receivable; event/consumption rows remain one per event | **Pass** |
| Partial/full collection | Collection of 100 against the invoice leaves 132 open; final collection of 16 settles the invoice | **Pass** |
| Overpayment protection | Collection of 200 against an open 132 is rejected; open balance remains unchanged | **Pass** |
| Same-currency protection | A USD collection against a VES receivable is rejected | **Pass** |
| Credit application | The -116 credit note is applied to the invoice; the invoice drops to 16 and the credit closes at 0 | **Pass** |
| Aging/open-balance queries | Aging reports 290 in 31-60, 116 open credits and 174 net at 2026-03-20; net open-balance query returns 174 then 58 after settlement | **Pass** |
| Cross-tenant denial | Other tenant cannot read the receivable and cannot consume the invoice event | **Pass** |
| Rollback on failure | Rejected overpayment/wrong-currency collections leave open balances unchanged and add no collection rows | **Pass** |
| RLS, registry and grants | Five new Billing tables have forced RLS, Platform registry rows and role grants | **Pass** |
| Permission-checked API | HTTP tests cover member denial, missing idempotency, owner event consumption, collection, credit application, aging and open balance | **Pass** |
| Export | Billing export contains receivable, collection, allocation, credit-application and consumption records | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 16 unit + 19 integration + 131 production = **166/166** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/ReceivablesMathTests.cs`: collection/allocation invariants, currency, status and aging.
- `tests/Avila.ProductionTests/ReceivablesTests.cs`: real fiscal-event consumption, replay, aging/open balance, partial collection, overpayment, wrong currency, credit application, export and cross-tenant denial.
- `tests/Avila.ProductionTests/ReceivablesHttpTests.cs`: HTTP authorization and idempotency.

## Qué no se probó

- No se probó caja, banco, conciliación ni cobro en efectivo/transferencia.
- No se probó reversión de cobro ni anticipos.
- No se probó integración efectiva con el límite de crédito de Sales.
- No se probó FX, retenciones, castigos ni contabilización.

## Riesgos residuales

- El límite de crédito de Sales sigue basándose solo en pedidos confirmados; el contrato de exposición AR está expuesto pero no cableado.
- Las partidas no tienen vencimiento propio; el aging usa fecha de documento.
- La fecha de documento de la nota de crédito usa el `tax_point` de la factura consultada en Billing, con fallback a la fecha del evento.
- No hay integración de tesorería/caja; el cobro es un registro de CxC, no un movimiento de caja o banco.
