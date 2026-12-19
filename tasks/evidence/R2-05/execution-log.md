# R2-05 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-05 — Data-driven tax engine
- **Rama:** `feature/r2-05-tax-engine` (creada desde `main` posterior al merge de R2-04)
- **Commit de implementación:** `f99d60f`
- **PR:** [#38](https://github.com/acamposve/avila-erp/pull/38)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **142/142 passed**: 7 unit, 19 integration, 116 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Billing y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. Podman se expuso por su socket de API compatible con Docker y Ryuk se deshabilitó para el entorno local.

## Resultado

- Las reglas de impuesto se publican como versiones inmutables con vigencia, categoría, fuente y estado pendiente; no hay tasas por defecto.
- El cálculo, la resolución por fecha/categoría y los snapshots inmutables pasan pruebas de integración y de API.
- Las tablas de Billing para impuestos quedaron con RLS forzada, triggers append-only, grants de mínimo privilegio y registro Platform.

## Bloqueos y pendientes

- Todas las reglas nacen con `PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE`; no existe un flujo para pasar a `VERIFICADA`.
- No se implementan IGTF, retenciones, libros, formatos, declaraciones ni emisión fiscal.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
- El motor no está integrado aún con emisión de facturas ni con el documento de borrador existente.
- No se ejecutó despliegue ni migración en entorno compartido.
