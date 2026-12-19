# R2-06 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-06 — Purchasing
- **Rama:** `feature/r2-06-purchasing` (creada desde `main` posterior al merge de R2-05)
- **Commit de implementación:** `07362de`
- **PR:** [#39](https://github.com/acamposve/avila-erp/pull/39)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **146/146 passed**: 9 unit, 19 integration, 118 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Purchasing y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. Podman se expuso por su socket de API compatible con Docker y Ryuk se deshabilitó para el entorno local.

## Resultado

- El módulo Purchasing tiene proveedores, órdenes con aprobación, recepciones parciales/totales, devoluciones, snapshot fiscal de orden y hooks de CxP/costo.
- Las recepciones crean movimientos de stock reales, respetan lotes/UoM y revierten por transacción cuando falla una validación.
- Las tablas nuevas tienen RLS forzada, triggers append-only donde corresponde y registro Platform.

## Bloqueos y pendientes

- T-016 sigue parcial: faltan la factura de compra y la validación de tres vías.
- T-014/T-015 siguen `implemented`, pendientes de verificación humana; T-018/T-019 siguen abiertos.
- La orden de compra exige reglas fiscales R2-05 configuradas y el actor debe poder consultar impuestos (`billing.tax.read`); en el RBAC actual eso lo cubren owner/admin.
- Las devoluciones usan el costo de la recepción para el hook de CxP, mientras la salida de stock usa el costo promedio vigente; puede haber diferencias de valoración.
- No se implementan factura de compra, tres vías, compras de servicios, landed costs, diferencias FX, cancelación de orden ni reversión directa de recepción.
- No se ejecutó despliegue ni migración en entorno compartido.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
