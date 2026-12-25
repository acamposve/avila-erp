# CxP / Payables — implementación R2-07

**Alcance:** R2-07 (partidas abiertas, pagos, créditos, ajustes y antigüedad)
**Estado:** Merged (R2-07); implementado, pendiente de verificación humana; caja/bancos pendientes

## 1. Límites

Payables vive dentro del módulo Purchasing, conforme al plan R2 (Purchasing owns AP). No lee tablas de Inventario ni de Ventas. Consume eventos de outbox de R2-06 (`purchasing.goods-receipt.posted` y `purchasing.purchase-return.posted`) y no recalcula recepciones, devoluciones ni impuestos.

## 2. Partidas abiertas

`purchasing.payables` es un open item con importe firmado:

- recepción: débito positivo por el AP hook;
- devolución: crédito negativo;
- ajuste manual: débito o crédito firmado con motivo.

`original_amount` y `open_amount` conservan escala 4 y signo coherente. El estado es `open`, `partial` o `settled`. Una devolución no modifica la recepción: crea una partida compensatoria.

## 3. Consumo de eventos

El consumo se hace por `event_id` y queda registrado en `payable_event_consumptions` con clave única por tenant/evento. Reintentar el mismo evento devuelve la partida existente. El outbox no se marca `processed_at` para no impedir otros consumidores (por ejemplo, Contabilidad). El payload se valida: tipo de evento, signo del importe, proveedor, orden, documento fuente, moneda y fecha.

## 4. Pagos y créditos

- El pago exige que la suma de asignaciones sea exactamente el importe y que cada asignación sea ≤ saldo abierto de la partida.
- Las partidas se bloquean en orden de identificador; el pago y sus asignaciones son inmutables.
- Un crédito abierto solo puede aplicarse a partidas positivas del mismo proveedor y moneda; no se permite aplicar más que el crédito disponible ni exceder el saldo destino.
- No se convierten monedas: un pago o crédito de moneda distinta se rechaza. La diferencia cambiaria queda fuera de R2-07.

## 5. Antigüedad y saldo

La consulta de antigüedad agrupa por proveedor y usa `due_date` cuando existe; si falta, usa la fecha del documento. Los buckets son `current`, `1-30`, `31-60`, `61-90` y `over90`. Los créditos no aplicados se muestran aparte y el saldo neto es la suma de buckets menos créditos. No se inventan condiciones de pago.

## 6. Seguridad e idempotencia

- RLS forzada en las cinco tablas de CxP y registro en `platform.rls_policy_registry`.
- Grants de solo lectura/inserción para pagos, asignaciones, créditos y consumos; `payables` admite actualización de saldo/estado.
- Idempotencia por clave de operación y por origen; bloqueo asesor de evento para evitar consumo doble concurrente.
- Outbox: `payables.payable.opened`, `payables.adjustment.created`, `payables.payment.applied` y `payables.credit.applied`.

## 7. Límites explícitos

- No implementa caja, bancos, conciliación ni arqueo.
- No implementa retenciones, diferencias FX, pago parcial sin asignación total ni anticipos no aplicados.
- No contabiliza asientos; los eventos de outbox son el hook para Ledger/R3.
- No resuelve `DEC-002`, `DEC-004`, `DEC-006`, `DEC-007` ni `DEC-021`.
