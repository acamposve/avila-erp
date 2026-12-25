# R2-DEC-026 — Execution log

- **Fecha:** 2026-12-25
- **Responsable:** agente IA (lead) a solicitud del propietario del proyecto
- **Rama:** `feature/dec-026-approval-currency`
- **Base:** `main` actualizado (`a88e180`, incluye el PR #49 fusionado)
- **Commits:** `6330a49` (implementación inicial), `7b40f6b` (evidencia), commit de corrección administrativa/ISO de esta rama
- **PR:** [#50](https://github.com/acamposve/avila-erp/pull/50) — abierto, sin fusionar
- **Entorno:** .NET SDK 10.0.116; PostgreSQL 18 vía Testcontainers; configuración Release
- **Estado:** implementación y corrección completas; T-017 sigue parcial; `required_role` auditado sin eliminación

## Comandos ejecutados (estado final)

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --configuration Release --nologo --verbosity minimal` | Build succeeded; 0 warnings; 0 errors | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --configuration Release --no-build --logger "console;verbosity=minimal"` | 33 unit + 19 integration + 161 production = **213 passed**; 0 failed | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (`PlatformDbContext`) | No changes have been made to the model since the last migration | [`raw/migrations-pending.txt`](raw/migrations-pending.txt) |
| 4 | `dotnet ef migrations script 20261225124644_RegisterSalesPricingRlsPolicies 20261225185904_AddApprovalCurrencyRules` | Script generado; desactiva reglas sin moneda antes de la restricción | [`raw/migration-script.sql`](raw/migration-script.sql) |
| 5 | `git diff --check` | Exit 0 | — |
| 6 | `ApprovalRuleMigrationTests.Legacy_rules_without_currency_are_deactivated_and_never_activated_silently` | Migración desde la versión anterior, regla y solicitud legadas, restricción de activación | [`raw/test-output.txt`](raw/test-output.txt) |

## Resultado

- Se implementó la identidad por moneda de `platform.approval_rules` y el registro de moneda en `platform.approval_requests`.
- La ausencia de regla para la moneda de una cotización con descuento falla cerrado; una cotización sin descuento no se bloquea.
- Las reglas previas sin moneda quedaron con `currency IS NULL` e `is_active = FALSE`; no se asignó VES, USD ni otra moneda.
- Se preservaron RBAC, autoaprobación bloqueada, RLS/aislamiento tenant, auditoría e idempotencia.
- Se retiró el uso de la evaluación booleana `RequiresApprovalAsync`; los módulos consumen `ApprovalEvaluation` explícito.
- No se eliminó `required_role` ni se ejecutó una migración destructiva.
- No se implementaron segmentación por compañía ni conversión FX.

### Corrección: administración central e ISO 4217

- Se añadieron `GET /api/v1/administration/approval-rules` y `PUT /api/v1/administration/approval-rules/{type}/{currency}`, con `administration.approval.manage`, `Idempotency-Key`, RLS y auditoría antes/después.
- Se centralizaron los tipos de aprobación (`sales.quote.discount`, `purchasing.purchase_order`, `inventory.adjustment`) y la configuración reutiliza `ApprovalService`.
- Se retiró la ruta específica `PUT /api/v1/sales/discount-policy` y su comando/DTO para evitar dos superficies administrativas equivalentes.
- Se añadió `CurrencyCode` en SharedKernel con el catálogo ISO 4217 de SIX Group List One (publicado 2026-09-17, 176 códigos; se excluyen `XXX` y `XTS`) y se conectaron todos los normalizadores de módulos.
- Se documentó la fuente/actualización del catálogo en [currency-catalog.md](../../../docs/architecture/currency-catalog.md) y la decisión de administración en [approval-rule-administration.md](../../../docs/architecture/approval-rule-administration.md).

## Bloqueos y pendientes

- T-017 sigue parcial y no se declara `verified`.
- La eliminación de `platform.approval_rules.required_role` requiere autorización adicional; ver [auditoría](../../../docs/architecture/required-role-audit.md).
- La ausencia de regla en compras e inventario conserva la semántica de umbral opcional; cerrar esa brecha requiere decisión adicional.
- No se desplegó nada ni se ejecutaron migraciones en entornos compartidos.
