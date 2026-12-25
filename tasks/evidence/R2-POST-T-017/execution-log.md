# R2-POST-T-017 — Execution log

- **Fecha:** 2026-12-25
- **Responsable:** agente IA (lead) a solicitud del propietario del proyecto
- **Rama:** `fix/t-017-review`
- **Commits:** `88fc6ce` (correcciones de código y pruebas), `0ee9c7f` (documentación y DEC-026), `baa7f41` (ruta única auditada de scopes)
- **PR:** [#49](https://github.com/acamposve/avila-erp/pull/49)
- **Entorno:** .NET SDK 10.0.115; PostgreSQL 18 vía Testcontainers; configuración Release
- **Estado:** correcciones de revisión implementadas; T-017 sigue parcial; sin verificación humana

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --configuration Release --no-restore -v quiet` | Build succeeded; 0 warnings; 0 errors | `raw/build.txt` |
| 2 | `dotnet test Avila.slnx --configuration Release --no-build --logger "console;verbosity=minimal"` | 20 unit + 19 integration + 142 production = 181 passed; 0 failed | `raw/test-output.txt` |
| 3 | `git diff --check` | Exit 0 | — |
| 4 | `dotnet ef migrations has-pending-model-changes` (PlatformDbContext) | No changes have been made to the model since the last migration | `raw/migrations.txt` |
| 5 | `dotnet ef migrations has-pending-model-changes` (SalesDbContext) | No changes have been made to the model since the last migration | `raw/migrations.txt` |
| 6 | Suite de integración/producción sobre PostgreSQL 18 | Migraciones aplicadas incluyendo las de T-017; pruebas nuevas de scopes y descuentos verdes | `raw/test-output.txt` |

## Resultado

- Se verificó el comportamiento de descuentos: vendedor sin `administration.approval.manage` solicita aprobación; owner/admin con permiso aplica directo; autoaprobación bloqueada; solicitud pendiente o rechazada bloquea la conversión.
- Se confirmó que los umbrales actuales comparan importes sin moneda; no se implementó una solución porque requiere `DEC-026`.
- Se implementó la administración de scopes de compañía en Administration: assign/query con `administration.user.manage`, validación de compañía y membresía, idempotencia, auditoría y aislamiento tenant. Se retiró `AuthorizationService.AssignScopeAsync` para dejar una sola ruta auditada.
- Se retiró `RequiredRole` de la configuración pública de descuentos y de la configuración de reglas; la autorización de decisión es `administration.approval.manage`. La columna legada se conserva hasta autorización de una migración destructiva.
- Se añadió cobertura para rechazo de aprobación de descuento y para asignación/consulta de scopes.

## Bloqueos y pendientes

- `DEC-026` (umbrales por moneda) está **propuesta**; no se implementó ni se aprobó.
- Falta autorización explícita para una futura migración destructiva que elimine `platform.approval_rules.required_role`.
- T-017 sigue parcial: entregas, comisiones (`DEC-019`), devoluciones, canal/segmento, descuentos porcentuales/globales y wiring de crédito con CxC.
- No se declara T-017 `verified`.
