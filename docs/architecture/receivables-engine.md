# CxC / Receivables — implementación R2-10

**Alcance:** R2-10 (partidas por cobrar, cobros, créditos, antigüedad y exposición)
**Estado:** Merged (R2-10); implementado, pendiente de verificación humana; caja/bancos y wiring de crédito pendientes

## 1. Límites

Receivables vive dentro del módulo Billing, conforme al plan R2 (Sales/Billing owns AR). No recalcula facturas, notas ni impuestos: consume los eventos R2-09:

- `billing.invoice.issued` → partida positiva;
- `billing.credit_note.issued` → crédito negativo;
- `billing.debit_note.issued` → cargo positivo.

No posee caja, bancos, conciliación ni asientos contables. No marca `processed_at` del outbox para no bloquear otros consumidores.

## 2. Partidas abiertas

`billing.receivables` es un open item firmado:

- importe original firmado y saldo abierto del mismo signo;
- `order_id` se conserva cuando el origen es una factura;
- `invoice_id` / `invoice_number` enlazan el documento fiscal de origen;
- `source_type` distingue `invoice`, `credit_note` y `debit_note`;
- la fecha de documento de factura y nota de débito proviene de su `tax_point`; la de nota de crédito usa la fecha del `tax_point` de la factura referenciada, con el evento como fallback;
- el estado es `open`, `partial` o `settled`.

Una nota de crédito no edita la factura: crea un crédito independiente aplicable.

## 3. Cobros y créditos

- Los cobros exigen asignación completa del importe y que cada asignación sea ≤ saldo abierto.
- Las partidas se bloquean en orden de identificador; cobros y asignaciones son inmutables.
- Los créditos negativos solo se aplican a partidas positivas del mismo tenant/compañía/cliente/moneda.
- No se permite exceder el crédito disponible ni el saldo destino.
- No hay conversión de moneda; un cobro en moneda distinta se rechaza.
- No hay comando de reversión de cobro; la corrección se hará con el flujo que se defina en tesorería.

## 4. Antigüedad y exposición

- La antigüedad agrupa por compañía/cliente/moneda y usa `due_date` cuando existe; si falta, usa la fecha del documento.
- Buckets: `current`, `1-30`, `31-60`, `61-90` y `over90`.
- Los créditos no aplicados se muestran aparte; el saldo neto es buckets positivos menos créditos.
- La API de saldo abierto devuelve el neto firmado por compañía/cliente/moneda.

### Frontera con el límite de crédito de Sales

R2-10 expone en `IReceivablesModule`:

- `GetOpenBalanceAsync(companyId, partyId, currency)`;
- `GetInvoicedOrderIdsAsync(companyId, partyId, currency)`.

La integración directa con el límite de crédito de Sales queda **diferida** en R2-10. El límite actual de Sales sigue usando pedidos confirmados. La fórmula futura, sin doble conteo, es:

```text
exposure = Σ pedidos confirmados no facturados + saldo abierto neto de CxC
```

Para aplicarla, Sales debe consumir `GetInvoicedOrderIdsAsync` y `GetOpenBalanceAsync` en la misma validación. No se conectó aún porque el consumo de eventos R2-09 puede tener latencia y sumar pedidos facturados más CxC abierta duplicaría exposición en esa ventana. Esta frontera queda fuera de R2-12A/B y se difiere a una tarea de control de crédito/contabilidad.

## 5. Seguridad e idempotencia

- RLS forzada en las cinco tablas nuevas y registro en `platform.rls_policy_registry`.
- Grants de lectura/inserción para cobros, asignaciones, créditos y consumos; `receivables` permite actualización de saldo/estado.
- Idempotencia por clave y por origen; bloqueo asesor por evento/fuente; consumos únicos por evento.
- Outbox: `receivables.open_item.created`, `receivables.collection.registered`, `receivables.credit.applied`.
- Auditoría de consumos, cobros y aplicaciones de crédito.

## 6. Fuera de alcance

- Caja, bancos, conciliación, arqueos y cierres.
- Reversión de cobros, anticipos, notas de crédito nuevas o castigos.
- Diferencia cambiaria, retenciones y contabilidad GL.
- Integración efectiva con el límite de crédito de Sales en R2-10.
