# R2-04 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-04 — Inventory operations
- **Rama:** `feature/r2-04-inventory-operations` (creada desde `main` posterior al merge de R2-03)
- **Commit de implementación:** `35d599a`
- **PR:** [#37](https://github.com/acamposve/avila-erp/pull/37)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **137/137 passed**: 5 unit, 19 integration, 113 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Inventory y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite PostgreSQL se ejecutó contra PostgreSQL 18 real mediante Testcontainers. Podman se expuso por su socket de API compatible con Docker y Ryuk se deshabilitó para el entorno local.

## Resultado

- Pasaron las pruebas nuevas de UoM, reorder, transferencias, reservas concurrentes, aprobaciones de ajustes, conteos, lotes/vencimiento, rollback, idempotencia y endpoint HTTP.
- La migración `AddInventoryOperations` y el registro Platform de RLS se aplicaron en una base limpia de pruebas.
- Las 9 tablas nuevas de Inventario quedaron con RLS forzada y registradas en `platform.rls_policy_registry`.

## Bloqueos y pendientes

- T-014 y T-015 tienen cobertura de implementación en R2-02…R2-04, pero **no** están `verified` hasta revisión humana.
- La política de bloqueo por lote vencido/FEFO no se inventa; queda pendiente de validación de producto y de cualquier requisito regulatorio aplicable.
- La aprobación por umbral aplica a ajustes manuales; el cierre de conteos está sujeto a permiso, auditoría e inmutabilidad, no al flujo de aprobación de ajustes.
- No se ejecutó despliegue, migración en entorno compartido ni emisión fiscal real.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
