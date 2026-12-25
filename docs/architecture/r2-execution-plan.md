# R2 Execution Plan — ÁVILA Comercial

**Status:** approved by @acamposve on 2026-11-15
**G1:** OPEN
**R2:** implementation authorized by the approved plan
**ADRs:** ADR-001…013 frozen for R2; changes require a new ADR
**Current R2 state (2026-12-25):** R2-00…R2-11 merged; R2-12 diagnosis and plan merged, implementation pending decisions; R2-13 pending. See [R2-12 diagnosis and proposal](r2-12-ledger-integration-plan.md).

## 1. Modules and boundaries

| Module | Owns | May not |
|---|---|---|
| Inventory | items/variants/UoM, warehouses/bins, movements, reservations, valuation | write sales/purchasing/ledger tables |
| Purchasing | suppliers terms, POs, receipts, purchase invoices, AP | deduct stock directly; write ledger |
| Sales/Billing | prices, quotes, orders, deliveries, fiscal invoices/notes, AR | deduct stock outside Inventory Contracts |
| Ledger | CoA, journals, posting rules, trial balance | own operational documents |

Cross-module effects use the transactional outbox only. No module reads another module DbContext/table.

## 2. R2 conventions (mandatory per PR)

- `tenant_id NOT NULL`, composite tenant FKs/indexes, forced RLS, `tenant_isolation`, registry row, app-role grant.
- ADR-010 precision: amounts `numeric(19,4)`, prices/qty `numeric(19,6)`, rates `numeric(19,8)`, percentages `numeric(9,6)`; half-away-from-zero; dual-currency snapshots.
- Fiscal documents capture immutable `FiscalDocumentSnapshot` at issuance.
- Every module registers `ITenantExportContributor`; deterministic schema/version.
- Mutable aggregates use `Version`/concurrency token; stale write `409`.
- Mutating routes pass `TenantWriteGuardMiddleware` (`423` suspended).
- Accepted changes use `AuditService` in the same UoW; denials use independent audit; hash chain always applies.
- Fiscal values are data only (`FiscalRuleVersion`); no hardcoded rates.

## 3. Outbox event catalogue (initial)

| Event | Producer | Consumers |
|---|---|---|
| `inventory.receipt.posted` | Inventory | Purchasing/AP, Ledger |
| `inventory.issue.posted` | Inventory | Billing/COGS, Ledger |
| `inventory.reservation.created/released` | Inventory | Sales |
| `purchasing.receipt.confirmed` | Purchasing | Inventory, AP |
| `purchasing.invoice.posted` | Purchasing | AP, Ledger |
| `billing.invoice.issued` | Billing | AR, Ledger |
| `billing.credit_note.issued` | Billing | AR, Ledger |
| `treasury.payment.posted` | AR/AP | Ledger |
| `fx.realized` | AR/AP | Ledger |
| `ledger.journal.posted` | Ledger | reporting/export |

## 4. Domain guardrails

### 4.1 Realized FX gain/loss

`CurrencyPair` captures document rate **and** settlement rate. AR/AP settlement rows retain:

- original document currency/base amounts and document rate;
- payment/settlement currency/base amounts and settlement rate;
- realized FX amount and rate date/source.

Settlement emits `fx.realized` with both rates and the computed difference; the Ledger consumes it. Historical documents are never recomputed from current rates.

### 4.2 Reservation vs physical deduction

- Sales Order → **reservation only**: `available = on_hand - reserved`.
- Delivery (or direct invoice without prior delivery) → **physical Kardex issue + COGS valuation**.
- Release reservation on delivery/cancel; never deduct twice.
- Contracts expose `ReserveAsync`, `ReleaseAsync`, `IssueAsync`; Billing cannot call stock deduction directly.

## 5. Milestones

| Milestone | PRs |
|---|---|
| M0 Foundations | R2-00 governance, R2-01 money/outbox/conformance |
| M1 Inventory + fiscal engine | R2-02 catalog, R2-03 stock ledger, R2-04 operations, R2-05 tax engine |
| M2 Purchasing/AP | R2-06 purchasing, R2-07 payables |
| M3 Sales/Billing/AR | R2-08 sales/reservations, R2-09 fiscal billing, R2-10 receivables |
| M4 Ledger | R2-11 ledger core, R2-12 integration/FX |
| M5 Gate | R2-13 pilot/export/restore/security gate |

Detailed PR acceptance criteria live in `tasks/evidence/R2-00/r2-execution-plan.md` history and each task’s evidence package.

## 6. Gates

- DEC-002 before real fiscal emission.
- DEC-007 before B2B withholding.
- ADR-009 external accounting validation before production posting.
- DEC-005 ratification before multi-currency pilot.
- No production deploy/shared migration without explicit authorization.

## 7. Mapeo con el plan T-014…T-022

Este mapeo es de **alcance**, no de estado ni de cierre automático. Los hitos `R2-00`…`R2-13`
son PRs atómicos del plan R2; las tareas `T-014`…`T-022` son unidades del plan general con
criterios de aceptación propios. Un hito `R2` puede cubrir solo una parte de una tarea, y
completarlo no convierte la tarea en `verified` sin la evidencia completa de
[`tasks/evidence/README.md`](../../tasks/evidence/README.md).

| Hito R2 | Tarea(s) relacionada(s) | Alcance cubierto y brecha |
|---|---|---|
| R2-00 | Ninguna directa | Gobierno, límites y convenciones R2. No cuenta como avance de T-014…T-022. |
| R2-01 | Ninguna directa | Dinero, moneda, outbox y conformidad. Habilitador común; no verifica una tarea T. |
| R2-02 | T-014 (parcial) | Catálogo, UoM, almacenes, ubicaciones y variantes. Las conversiones de UoM siguen pendientes. |
| R2-03 | T-014 (parcial), T-015 (subconjunto) | Saldos, movimientos, kardex, valoración e idempotencia/bloqueo. No cubre transferencias, ajustes, reservas, conteos, lotes ni reposición. |
| R2-04 | T-015 | Operaciones de inventario: transferencias, ajustes aprobados, reservas, conteos, lotes/vencimientos y reposición. |
| R2-05 | T-018, T-019 | Motor de reglas fiscales como datos. No resuelve DEC-002/007 ni permite inventar tasas; la validación externa sigue bloqueando la emisión real. |
| R2-06 | T-016 | Compras y proveedores. |
| R2-07 | T-016, T-020 (parcial) | CxP. Caja, arqueo y cierres de T-020 no están incluidos explícitamente en este hito. |
| R2-08 | T-017 (parcial) | Ventas y reservas. Incluye límite de crédito por instrucción directa del responsable; comisiones, listas de precios, entregas y devoluciones siguen fuera. |
| R2-09 | T-019 | Facturación local, notas y snapshot. Depende de las decisiones y validaciones de T-018; proveedor, formatos y autorización siguen pendientes. |
| R2-10 | T-020 (parcial) | CxC. Caja y arqueo no están incluidos; expone saldo neto y pedidos facturados para la futura integración con el límite de crédito de Sales. |
| R2-11 | Sin equivalente en T-014…T-022 | Núcleo contable base: cuentas, períodos, asientos manuales, reversión y balanza. Reglas de posting, consumo de outbox y FX quedan en R2-12; T-023/T-024 siguen siendo R3. |
| R2-12 | Sin equivalente en T-014…T-022 | Integración contable/FX; también se relaciona con T-023/T-024 (R3). |
| R2-13 | T-022 | Piloto y compuerta G2. T-021 no tiene hito R2 dedicado: importación y reportes operativos siguen fuera de la secuencia aprobada. |

Consecuencias del mapeo:

1. `R2-00` y `R2-01` son habilitadores y no cuentan como cumplimiento de `T-014`…`T-022`.
2. `R2-11` y `R2-12` no tienen tarea equivalente en `T-014`…`T-022`; solapan el alcance de
   contabilidad de R3.
3. `T-021` no tiene hito R2 asignado en este plan; importación y reportes operativos requieren
   refinamiento y no se declaran cubiertos por R2-13.
4. El cierre de un hito R2 no marca una tarea T como terminada si queda alcance fuera de su
   criterio de aceptación.
5. DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertos o condicionados; este
   mapeo no los resuelve.
