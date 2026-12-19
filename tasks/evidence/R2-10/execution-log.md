# R2-10 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-10 — Accounts Receivable / CxC
- **Rama:** `feature/r2-10-accounts-receivable` (creada desde `origin/main` con R2-09 ya merged)
- **Commit de implementación:** `b05b7d3`
- **PR:** [#43](https://github.com/acamposve/avila-erp/pull/43)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **166/166 passed**: 16 unit, 19 integration, 131 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Billing y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. El consumo de CxC usó eventos reales de R2-09: factura emitida, nota de crédito y nota de débito de una orden previamente confirmada.

## Resultado

- Partidas abiertas firmadas: factura y nota de débito positivas; nota de crédito negativa.
- Cobros parciales/totales con asignación obligatoria y protección contra sobrepago.
- Aplicación de créditos negativos contra partidas positivas.
- Antigüedad por compañía/cliente/moneda y consulta de saldo abierto.
- Consumo idempotente de eventos R2-09, sin marcar `processed_at`.
- Exposición AR mediante contrato (`GetOpenBalanceAsync`, `GetInvoicedOrderIdsAsync`) y API de saldo abierto.
- RLS, registro Platform, grants, historial append-only, auditoría, outbox y export.

## Bloqueos y pendientes

- La integración directa con el límite de crédito de Sales quedó diferida; R2-10 expone la exposición y documenta la fórmula sin doble conteo. La latencia de consumo de eventos impediría sumar pedidos facturados + CxC sin duplicar.
- T-020 sigue parcial: caja, bancos, conciliación, arqueo y cierres no están incluidos.
- No hay reversión de cobros, anticipos, castigos, FX, retenciones ni contabilización GL.
- No hay vencimiento en las partidas; la antigüedad usa fecha de documento como fallback.
- No se ejecutó despliegue ni migración en entorno compartido.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
