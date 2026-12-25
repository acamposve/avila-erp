# Ventas y reservas — implementación R2-08

**Alcance:** R2-08 (cotizaciones, pedidos, reservas, límite de crédito y snapshot fiscal de pedido)
**Estado:** Merged (R2-08); parcial; entregas, listas de precios, comisiones, devoluciones e integración de crédito con CxC pendientes

## 1. Límites

Sales posee cotizaciones, pedidos, líneas, perfiles de crédito y referencias de reserva. No escribe stock ni impuestos directamente:

- reserva y libera stock mediante `IInventoryModule`;
- calcula y congela impuestos mediante `IBillingModule`;
- deja los pedidos confirmados como fuente para la facturación (R2-09) y CxC (R2-10).

## 2. Cotización y pedido

1. La cotización captura compañía, cliente, almacén, moneda, fecha fiscal/línea de impuesto y selecciones de impuesto.
2. El total de la cotización se calcula con el motor R2-05. La cotización guarda el estado de validación de la regla, pero no es un documento fiscal.
3. La confirmación de pedido recalcula con el motor R2-05 y crea un snapshot inmutable `sales_order` en Billing.
4. El pedido nace `confirmed`; no existe comando para editar su contenido. La cancelación libera reservas y cambia únicamente el estado, con auditoría y outbox.
5. Las líneas de un pedido confirmado o cancelado están protegidas por triggers append-only/immutability en PostgreSQL.

## 3. Reservas de stock

- Cada línea de artículo inventariable llama a `ReserveStockAsync` de Inventory con `source_type = sales_order`, `source_id = order.id` y `source_line_id = order_line.id`.
- La reserva es un compromiso, no una salida física. `available = on_hand - reserved`.
- Si una línea falla, toda la transacción se revierte, incluyendo pedido, snapshot y reservas anteriores.
- La cancelación libera cada reserva activa vía `ReleaseReservationAsync`; no se deduce stock dos veces.
- Los artículos de servicio no generan reserva.

## 4. Límite de crédito

- `sales.customer_credit_profiles` define un límite por tenant/compañía/cliente/moneda.
- La exposición considerada es la suma de pedidos `confirmed` de esa compañía/cliente/moneda. No incluye CxC ni notas de crédito; la integración con el saldo real de CxC está diferida y el límite sigue usando pedidos confirmados (ver [receivables-engine.md](receivables-engine.md)).
- La confirmación bloquea el alcance mediante advisory lock, suma exposición y valida `exposure + order_total <= credit_limit` antes de insertar.
- Si no hay perfil configurado, el límite no se aplica. El límite se configura explícitamente (`PUT /api/v1/sales/credit-limits`).
- No hay aprobación automática por exceso de crédito en este hito; el exceso se rechaza.

## 5. Impuestos y snapshots

- Las tasas, reglas y estados de validación vienen exclusivamente de R2-05. No hay tasas legales codificadas en Sales.
- El snapshot del pedido referencia `document_type = sales_order` y `document_id = order.id`.
- El snapshot y las líneas confirmadas no se recalculan cuando cambian reglas o precios.
- La validación legal/contable sigue pendiente; Sales no emite comprobantes fiscales.

## 6. Seguridad, idempotencia y observabilidad

- RLS forzada en tablas nuevas y registro en `platform.rls_policy_registry`; las tablas Sales existentes conservan su política.
- Permisos: `sales.quote.create/read`, `sales.order.manage`, `sales.credit.manage`.
- Idempotencia en creación de cotización, confirmación, cancelación y límite de crédito.
- Eventos outbox: `sales.quote.created`, `sales.order.confirmed`, `sales.order.cancelled`, `sales.credit_limit.updated`.
- Auditoría en las operaciones de documento y crédito.
- Cancelación reversible; pedidos y líneas confirmados no se editan.

## 7. Fuera de alcance

- Entregas. La facturación fiscal, CxC, cobros y notas de crédito pertenecen a R2-09/R2-10 y no a Sales.
- Comisiones, listas de precios, descuentos promocionales, vendedores y condiciones de pago.
- Integración efectiva del límite de crédito con el saldo de CxC expuesto por R2-10 (diferida; no forma parte de R2-12A/B).
- Aprobación de excepciones de crédito y conversión multimoneda.
- Interfaces de usuario y reportes de ventas.
