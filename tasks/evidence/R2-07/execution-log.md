# R2-07 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-07 — Payables / CxP
- **Rama:** `feature/r2-07-payables` (creada desde `origin/main` con R2-06 ya merged)
- **Commit de implementación:** `045cbd3`
- **PR:** [#40](https://github.com/acamposve/avila-erp/pull/40)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **151/151 passed**: 11 unit, 19 integration, 121 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Purchasing y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. El consumo de CxP se probó con eventos producidos realmente por R2-06 (recepción y devolución), no con payloads sintéticos aislados.

## Resultado

- CxP con partidas abiertas firmadas: cargos positivos, devoluciones/créditos negativos y ajustes manuales.
- Pagos con asignación parcial/total; el pago debe asignarse completo.
- Aplicación de créditos; protección contra sobrepago y exceso de crédito.
- Antigüedad por proveedor y bucket, con créditos separados y saldo neto.
- Consumo idempotente por `event_id` de los hooks R2-06.
- Cinco tablas nuevas con RLS forzada, registro Platform, grants e historial append-only para pagos, asignaciones, créditos y consumos.
- API con idempotencia y permisos; exportación y outbox.

## Bloqueos y pendientes

- T-016 sigue parcial porque no hay factura de compra ni validación de tres vías.
- T-020 sigue parcial: CxP implementado, pero caja, bancos, conciliación, arqueo y cierres no están incluidos.
- T-014/T-015 siguen `implemented`, pendientes de verificación humana; T-018/T-019 siguen abiertos.
- No hay consumidor en segundo plano: el consumo se expone como comando/API idempotente y no marca `processed_at`, para no impedir otros consumidores del outbox.
- Los pagos no admiten remanente sin asignar, anticipos ni integración de caja/banco.
- No se convierten monedas: pagos/créditos en moneda distinta se rechazan; FX, diferencias cambiarias, retenciones y contabilización GL quedan fuera.
- No hay comando de reversión de pago; se usan ajustes firmados. Las partidas abiertas conservan su importe original y solo cambian saldo/estado.
- No se probó concurrencia dedicada de dos pagos o consumos simultáneos, aunque existen bloqueo de partida, bloqueo asesor de fuente y claves únicas.
- No se ejecutó despliegue ni migración en entorno compartido.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
