# Facturación fiscal y notas — implementación R2-09

**Alcance:** R2-09 (emisión local desde pedidos, notas de crédito/débito, snapshot y hooks)
**Estado:** Merged (R2-09); implementado, pendiente de verificación humana; proveedor fiscal, formatos y representación pendientes

## 1. Límites

Billing posee facturas, líneas, notas de crédito, notas de débito, snapshots y numeración de estos documentos. No posee stock ni CxC:

- consume el evento `sales.order.confirmed` y el snapshot `sales_order` de R2-05;
- no modifica pedidos confirmados, reservas ni snapshots;
- emite eventos `billing.invoice.issued`, `billing.credit_note.issued` y `billing.debit_note.issued` para CxC/Ledger.

La emisión es **local**. No hay adaptador de proveedor fiscal, autorización externa, formatos SENIAT, serie/sucursal ni representación gráfica. La política exacta de anulación y autorización sigue `PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE`.

## 2. Factura desde pedido

1. El consumo del evento `sales.order.confirmed` se registra por `event_id` en `billing.billing_event_consumptions` y es idempotente.
2. Se exige compañía con perfil fiscal completo (`FiscalProfileComplete`).
3. Se valida que el pedido esté confirmado, tenga snapshot `sales_order` y que snapshot/pedido compartan moneda.
4. La factura toma base, impuestos, totales y fecha fiscal del snapshot; no recalcula tasas.
5. Las líneas conservan `order_line_id` y `reservation_id` para que un futuro flujo de entrega consuma/libere reservas.
6. Se reserva el número con `DocumentNumberService` (`invoice`, prefijo `INV`, alcance compañía) y se persiste factura + líneas + consumo en una única transacción.
7. La factura emitida es inmutable; su corrección es una nota, no una edición.

## 3. Notas de crédito y débito

### Nota de crédito

- Referencia una factura emitida y puede ser parcial o total.
- Cada línea referencia una línea de factura y una cantidad; no se permite exceder la cantidad aún no acreditada.
- Los importes se derivan proporcionalmente de la línea original; cuando se agota la cantidad restante se toma el residuo exacto para no dejar diferencias de redondeo.
- Conserva `tax_snapshot_id`, moneda y estado de validación de la factura.
- La factura no se modifica. Varias notas parciales producen una reversión acumulada exacta.

### Nota de débito

- Agrega un cargo con su propio número (`debit_note`, prefijo `DN`) y su propio snapshot aplicado en `tax_point`.
- Usa el motor R2-05 para calcular impuestos; no contiene tasas legales codificadas.
- Referencia la factura original.

## 4. Inmutabilidad, idempotencia y concurrencia

- Facturas, líneas, notas, líneas de nota y consumos de eventos tienen triggers que impiden `UPDATE` y `DELETE`.
- La creación de notas se serializa por factura mediante advisory lock para impedir sobrecrédito concurrente.
- Todos los comandos de emisión y nota usan `Idempotency-Key`; los reintentos devuelven el documento previo.
- Los consumos de eventos no marcan `platform.outbox_events.processed_at` para no bloquear otros consumidores.

## 5. Reservas de inventario

La emisión de factura **no** mueve stock ni libera reservas: la salida física y el COGS corresponden al flujo de entrega. La factura arrastra `reservation_id` y `order_line_id` en cada línea y en su evento para que ese flujo los consuma sin doble deducción. R2-09 no implementa entrega ni salida física.

## 6. CxC y contabilidad

No se crean partidas de CxC ni asientos. Los eventos de factura y notas contienen compañía, cliente, moneda, importes, impuestos, snapshot y documento de origen. R2-10 consume esos eventos y construye CxC; Ledger/R3 podrá consumir los mismos eventos.

## 7. Decisiones abiertas

- `DEC-002`: medio/modo de emisión y autorización.
- `DEC-007`: retenciones.
- `DEC-021`: manejo fiscal condicional mientras existan datos no validados.
- La emisión local actual no autoriza una emisión fiscal real. El estado de validación del snapshot se preserva; no se afirma cumplimiento SENIAT.
