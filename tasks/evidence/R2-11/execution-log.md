# R2-11 — Execution log

- **Fecha:** 2026-12-24
- **Tarea:** R2-11 — Ledger core
- **Rama:** `feature/r2-11-ledger-core` (creada desde `origin/main` con R2-10 ya merged)
- **Commit de implementación:** `78d7743`
- **PR:** [#44](https://github.com/acamposve/avila-erp/pull/44)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet restore Avila.slnx` | Restauración de los proyectos nuevos Ledger | Salida de consola |
| 2 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 3 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **171/171 passed**: 18 unit, 19 integration, 134 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 4 | `dotnet ef migrations has-pending-model-changes` (Ledger y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. Las pruebas de integridad incluyeron SQL directo contra las tablas contables para verificar el trigger diferido de partida doble y la inmutabilidad de asientos.

## Resultado

- Nuevo módulo `Avila.Modules.Ledger` con contratos propios y migraciones.
- Configuración contable por empresa, moneda funcional y `accounting_enabled`.
- Plan de cuentas jerárquico, cuentas imputables/no imputables y desactivación.
- Períodos con rango, apertura, cierre y reapertura controlada.
- Asientos manuales balanceados, numeración por empresa/año, posting key único e idempotencia.
- Reversión mediante asiento nuevo con lados invertidos y referencia al original.
- Balanza de comprobación por rango de fechas y cuenta.
- RLS, registro Platform, grants, exportación, permisos, auditoría y outbox.

## Bloqueos y pendientes

- No hay reglas de posting automáticas ni consumo de eventos de negocio; quedan para R2-12.
- No hay FX ni diferencias cambiarias; quedan para R2-12.
- No hay asiento de cierre, conciliación de subledgers, saldos de apertura, centros de costo, auxiliares por tercero, libros ni estados financieros.
- La balanza es de movimientos; no incluye saldos iniciales.
- No se siembra un plan de cuentas base ni reglas contables legales.
- T-023/T-024 siguen pendientes de validación contable externa.
- No se ejecutó despliegue ni migración en entorno compartido.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
