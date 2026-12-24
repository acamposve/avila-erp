# R2-11 — Verification

**Task:** Ledger core (R2-11) · **Branch:** `feature/r2-11-ledger-core` · **PR:** [#44](https://github.com/acamposve/avila-erp/pull/44)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Chart of accounts | Account creation, hierarchy/parent validation, postable/inactive flags and deactivation | **Pass** |
| Company ledger settings | Functional currency and accounting-enabled settings; posting blocked when disabled | **Pass** |
| Periods | Open/close/reopen with overlap protection, close blocking and reopen permission/audit | **Pass** |
| Balanced journal entries | Domain balance check plus deferred PostgreSQL balance constraint; direct-SQL unbalanced entry is rejected and rolled back | **Pass** |
| Postable accounts and period enforcement | Line trigger validates active/postable account, company and open period | **Pass** |
| Immutability | Posted entries/lines reject direct SQL update through triggers | **Pass** |
| Reversal | New entry with swapped lines and explicit original reference; trial balance nets to zero | **Pass** |
| Numbering/idempotency | Company/year document sequence and unique posting key; replay returns the same entry | **Pass** |
| Trial balance | Movement trial balance is correctly grouped by account and balanced after reversal | **Pass** |
| Cross-tenant denial | Other tenant cannot read the posted entry | **Pass** |
| RLS/registry/grants | Five accounting tables have forced RLS, Platform registry rows and role grants | **Pass** |
| Permission-checked API | HTTP tests cover member denial, missing idempotency and owner ledger operations | **Pass** |
| Export | Ledger export contains settings, accounts, periods, entries and lines | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 18 unit + 19 integration + 134 production = **171/171** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/LedgerMathTests.cs`: line sides, balance and currency.
- `tests/Avila.ProductionTests/LedgerTests.cs`: posting, replay, trial balance, reversal, close/reopen, cross-tenant, export and direct-SQL integrity.
- `tests/Avila.ProductionTests/LedgerHttpTests.cs`: HTTP authorization and idempotency.

## Qué no se probó

- No se probaron reglas de posting automáticas, consumo de outbox ni FX.
- No se probaron cierres contables con asiento de resultados ni conciliación de subledgers.
- No se probaron saldos de apertura, centros de costo, auxiliares por tercero ni estados financieros.
- No se probó validación concurrente de cierres con posting más allá de los locks implementados.

## Riesgos residuales

- La reapertura de período no reabre asientos revertidos ni reconstruye cierres; es un control de estado.
- La balanza no incluye saldos iniciales.
- El plan de cuentas y las políticas contables no han sido validados externamente.
- Debe decidirse en R2-12/R3 cómo resolver reglas de posting y cómo evitar doble posting entre eventos y asientos manuales.
