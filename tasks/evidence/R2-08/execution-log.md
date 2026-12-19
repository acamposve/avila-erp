# R2-08 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-08 — Sales & Reservations
- **Rama:** `feature/r2-08-sales-reservations` (creada desde `origin/main` con R2-07 ya merged)
- **Commit de implementación:** `330e0a2`
- **PR:** [#41](https://github.com/acamposve/avila-erp/pull/41)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **158/158 passed**: 13 unit, 19 integration, 126 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Sales y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. Las pruebas de concurrencia de stock y límite de crédito usaron transacciones paralelas reales, no mocks.

## Resultado

- Cotizaciones con selecciones tributarias R2-05 y cálculo vía motor de impuestos; sin tasas legales codificadas.
- Pedidos confirmados con snapshot tributario inmutable `sales_order`.
- Reserva de stock por línea mediante `IInventoryModule`; liberación al cancelar; rollback total ante fallo de una línea.
- Límite de crédito configurable con exposición de pedidos confirmados y validación serializada mediante advisory lock.
- Auditoría, idempotencia, outbox, permisos, exportación y RLS en tablas nuevas.
- Triggers que bloquean la mutación de pedidos/líneas confirmados o cancelados.

## Bloqueos y pendientes

- T-017 sigue parcial: no hay comisiones, listas de precios, entregas, devoluciones comerciales ni CxC completa.
- El límite de crédito se basa en exposición de pedidos confirmados, no en saldo real de CxC (R2-10).
- No hay aprobación de excepciones de crédito; el exceso se rechaza.
- No hay conversión FX ni crédito multimoneda.
- Las líneas de servicio no reservan stock; las líneas de inventario reservan cantidad en UoM base sin selector de lote/ubicación.
- La facturación, los asientos y la emisión fiscal quedan para R2-09/R3; la validación legal sigue pendiente.
- El flujo legacy R1 de SalesModule se conserva para compatibilidad y no reserva stock ni usa el motor tributario; la API R2 usa SalesOperationsModule.
- No se ejecutó despliegue ni migración en entorno compartido.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
