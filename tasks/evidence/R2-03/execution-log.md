# R2-03 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-03 — Inventory stock ledger
- **Rama:** `feature/r2-03-stock-ledger`
- **Commit de implementación:** `9b85335`
- **PR:** [#36](https://github.com/acamposve/avila-erp/pull/36)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **129/129 passed**: 4 unit, 19 integration, 106 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Inventory y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. Podman estuvo expuesto por su socket de API compatible con Docker y Ryuk se deshabilitó para el entorno local.

## Resultado

- Se generaron y aplicaron las migraciones `AddInventoryStockLedger` y `RegisterInventoryStockRlsPolicies` en una base limpia de pruebas.
- Las pruebas nuevas de stock pasan: aislamiento entre tenants, consistencia movimiento/kardex, rollback, rechazo de sobreventa concurrente, idempotencia por clave y origen, y trigger append-only de movimientos.
- El build local no produjo advertencias ni errores.

## Bloqueos y pendientes

- R2-03 **no cierra T-014**: faltan conversiones explícitas de unidades de medida.
- R2-03 **no cierra T-015**: faltan transferencias, ajustes, reservas, conteos, lotes/vencimientos y reposición.
- No se ejecutó despliegue, migración en entorno compartido ni emisión fiscal real.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
