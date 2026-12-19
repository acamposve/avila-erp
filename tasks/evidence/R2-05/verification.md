# R2-05 — Verification

**Task:** Data-driven tax engine (R2-05) · **Branch:** `feature/r2-05-tax-engine` · **PR:** [#38](https://github.com/acamposve/avila-erp/pull/38)
**Status:** `implemented` — evidence complete; human review pending.

| Criterio de aceptación | Evidencia | Resultado |
|---|---|---|
| Configuration-driven tax rules/rates | `billing.tax_rule_versions` with tax type/code, category, rate, exemption and legal source; no production rate constants | **Pass** |
| Effective dating/versioning | Half-open effective ranges, overlap rejection, version increment and effective-date resolution tests | **Pass** |
| Exemption/category applicability | Category-specific rule precedence and wildcard fallback; exempt category test | **Pass** |
| Deterministic calculation | `TaxCalculationMath` with 6-decimal quantity/rate, 4-decimal money and half-away rounding; unit tests | **Pass** |
| Immutable snapshots | Header/lines/tax components in Billing, unique per document, append-only trigger; stored rates/rule versions and amounts | **Pass** |
| Tenant isolation | RLS on four Billing tables, Platform registry migration, cross-tenant rule/snapshot/calculation tests | **Pass** |
| Forced RLS and exports | Platform policy registry and `roles.sql` grants; Billing export contributor includes tax rules/snapshots | **Pass** |
| Idempotency | Rule publish and snapshot capture keys; canonical request hashes; replay test | **Pass** |
| Transactional outbox | Rule publication and snapshot events inside the caller transaction | **Pass** |
| Permission-checked API | `billing.tax.manage` and `billing.tax.read`; HTTP owner/member/missing-header tests | **Pass** |
| EF migrations | `AddTaxEngine` and Platform registry migration; no pending model changes | **Pass** |
| Build | `dotnet build Avila.slnx --no-restore` with 0 warnings/errors | **Pass** |
| Full suite | 7 unit + 19 integration + 116 production = **142/142** | **Pass** |

## Pruebas nuevas

- `tests/Avila.UnitTests/TaxCalculationTests.cs`: scale, rounding, discounts and invalid inputs.
- `tests/Avila.ProductionTests/TaxEngineTests.cs`: effective dates, overlaps, category exemption, rounding, snapshot replay/immutability, cross-tenant isolation and export.
- `tests/Avila.ProductionTests/TaxEngineHttpTests.cs`: publish/read/calculate/snapshot authorization, missing idempotency header and replay.

## Qué no se probó

- No se implementó ni probó un flujo de validación externa que cambie `PENDIENTE` a `VERIFICADA`.
- No se probó emisión fiscal, IGTF, retención, libros ni formatos legales.
- No se probó la integración del snapshot con una factura emitida; solo con el motor y el almacenamiento.

## Riesgos residuales

- La convención de `rate` como fracción decimal (0.16 = 16 %) es técnica y no un valor regulatorio; el usuario debe cargar el valor validado.
- La validación de la fuente legal es documental; el sistema no verifica la autenticidad de la fuente.
- Las reglas globales de plataforma no están implementadas; las reglas son por tenant.
- La base genérica de versiones fiscales de Platform y el motor estructurado de Billing coexisten; no existe aún un vínculo automático entre ambas.
