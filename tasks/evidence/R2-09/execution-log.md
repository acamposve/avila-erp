# R2-09 — Execution log

- **Fecha:** 2026-12-19
- **Tarea:** R2-09 — Fiscal Billing & Notes
- **Rama:** `feature/r2-09-fiscal-billing` (creada desde `origin/main` con R2-08 ya merged)
- **Commit de implementación:** `d6b1da9`
- **PR:** [#42](https://github.com/acamposve/avila-erp/pull/42)
- **Entorno:** Linux; .NET SDK `10.0.115`; PostgreSQL `18-alpine` con Testcontainers `4.16.0` sobre Podman rootless `6.2.1`; EF Core `10.0.3`.
- **Estado:** `implemented`; pendiente de revisión humana y aprobación de @acamposve.

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --no-restore -v minimal` | **0 warnings, 0 errors** | [`raw/build.txt`](raw/build.txt) |
| 2 | `dotnet test Avila.slnx --no-restore --logger "console;verbosity=minimal"` | **162/162 passed**: 14 unit, 19 integration, 129 production | [`raw/test-output.txt`](raw/test-output.txt) |
| 3 | `dotnet ef migrations has-pending-model-changes` (Billing y Platform) | Sin cambios pendientes de modelo | Salida del comando |

La suite se ejecutó contra PostgreSQL 18 real mediante Testcontainers. La factura se generó consumiendo un evento `sales.order.confirmed` emitido por una orden realmente confirmada; las notas se probaron contra esa factura persistida.

## Resultado

- Factura local desde pedido confirmado, con snapshot `sales_order` preservado y sin recálculo de impuestos.
- Numeración por `DocumentNumberService` para factura (`INV`), nota de crédito (`CN`) y nota de débito (`DN`).
- Notas de crédito parciales con residual exacto y protección contra sobrecrédito.
- Notas de débito con su propio snapshot R2-05 y `tax_point`.
- Facturas, líneas, notas y consumos inmutables en PostgreSQL.
- RLS forzada, registro Platform, grants, auditoría, idempotencia y eventos outbox para CxC/Ledger.
- Exportación de facturas, líneas, notas y consumos.

## Bloqueos y pendientes

- T-019 sigue parcial: no hay proveedor fiscal, autorización externa, formatos SENIAT, serie/sucursal, representación gráfica ni procedimiento de anulación validado.
- T-018 sigue abierto y bloquea la emisión fiscal real; la factura es local y conserva el estado de validación del snapshot.
- No hay CxC, pagos, asientos contables, salida física de stock ni liberación de reservas. Las líneas conservan `order_line_id` y `reservation_id` para el flujo de entrega.
- La emisión confía en el evento de pedido confirmado; una cancelación posterior del pedido no se revalida en Billing.
- La nota de crédito conserva el total de impuesto por línea, no un desglose fiscal por componente; el snapshot original conserva el detalle.
- No hay conversión FX ni retenciones.
- No se ejecutó despliegue ni migración en entorno compartido.
- DEC-002, DEC-004, DEC-006, DEC-007 y DEC-021 permanecen abiertas o condicionadas.
