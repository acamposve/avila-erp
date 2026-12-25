# Ventas, precios, reservas y crédito — implementación R2-08 y T-017

**Alcance:** R2-08 (cotizaciones, pedidos, reservas, límite de crédito y snapshot fiscal de pedido) y T-017 (listas de precios, resolución de precio en servidor y aprobación de descuentos)
**Estado:** R2-08 merged; T-017 parcial: listas de precios, resolución de precio y aprobación de descuentos por moneda (`DEC-026`) implementadas; la revisión post-T-017 añade scopes de compañía y retira `RequiredRole` de la configuración pública; entregas, comisiones, devoluciones, precios por canal/segmento y descuentos porcentuales pendientes

## 1. Límites

Sales posee cotizaciones, pedidos, líneas, perfiles de crédito, referencias de reserva, listas de precios, ítems de lista y asignaciones cliente-lista. No escribe stock ni impuestos directamente:

- reserva y libera stock mediante `IInventoryModule`;
- calcula y congela impuestos mediante `IBillingModule`;
- deja los pedidos confirmados como fuente para la facturación (R2-09) y CxC (R2-10).

## 2. Cotización y pedido

1. La cotización captura compañía, cliente, almacén, moneda, fecha fiscal/línea de impuesto y selecciones de impuesto.
2. El total de la cotización se calcula con el motor R2-05. La cotización guarda el estado de validación de la regla, pero no es un documento fiscal.
3. La confirmación de pedido recalcula con el motor R2-05 y crea un snapshot inmutable `sales_order` en Billing.
4. El pedido nace `confirmed`; no existe comando para editar su contenido. La cancelación libera reservas y cambia únicamente el estado, con auditoría y outbox.
5. Las líneas de un pedido confirmado o cancelado están protegidas por triggers append-only/immutability en PostgreSQL.

## 3. Precios y descuentos

- Las listas de precios se definen por tenant/compañía/moneda con vigencia `effective_from`/`effective_to`; una lista puede ser base de la compañía. Dos listas base de la misma compañía y moneda no pueden solaparse (bloqueo asesor + validación).
- Cada cliente puede tener una lista asignada por compañía y moneda. La asignación no tiene vigencia propia; la vigencia de la lista se evalúa en el punto fiscal.
- Resolución determinista en servidor, en este orden: lista asignada al cliente vigente, lista base vigente, precio del artículo en Inventory. El canal/segmento no está modelado todavía.
- La línea de cotización guarda `unit_price` y `price_list_id` como snapshot; el pedido copia ambos. El cliente ya no envía precios unitarios en el contrato R2.
- El descuento se captura por línea como monto. El umbral se evalúa en la moneda de la cotización con una regla tenant-wide identificada por `(tenant, type, currency)`. Si el total de descuentos alcanza el umbral de esa moneda y el actor no tiene `administration.approval.manage`, se crea una solicitud y la cotización no puede confirmarse hasta que esté aprobada. Un actor con permiso de aprobación puede aplicar el descuento sin solicitud.
- No se permite conversión ni tipos de cambio. Si no existe regla para la moneda de la cotización y hay descuento, la cotización se rechaza con `SALES_DISCOUNT_POLICY_NOT_CONFIGURED`; una regla de otra moneda no se reutiliza. Una cotización sin descuento no se bloquea. La moneda de la operación se valida contra el catálogo ISO 4217 central. Ver [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md) y [currency-catalog.md](currency-catalog.md).
- Las reglas existentes sin moneda quedaron inactivas y pendientes de configuración en la migración de DEC-026; no se les asigna una moneda por defecto.
- La aprobación se registra con `ApprovalService` (regla, solicitud, decisión y auditoría) y conserva tipo, importe y moneda. El estado se expone en la cotización (`discountApprovalRequestId`, `discountApprovalStatus`).
- Los cambios de lista, ítem de lista, asignación y política de descuento se auditan. Las cotizaciones y pedidos conservan el precio resuelto y el descuento aplicado.

## 4. Reservas de stock

- Cada línea de artículo inventariable llama a `ReserveStockAsync` de Inventory con `source_type = sales_order`, `source_id = order.id` y `source_line_id = order_line.id`.
- La reserva es un compromiso, no una salida física. `available = on_hand - reserved`.
- Si una línea falla, toda la transacción se revierte, incluyendo pedido, snapshot y reservas anteriores.
- La cancelación libera cada reserva activa vía `ReleaseReservationAsync`; no se deduce stock dos veces.
- Los artículos de servicio no generan reserva.

## 5. Límite de crédito

- `sales.customer_credit_profiles` define un límite por tenant/compañía/cliente/moneda.
- La exposición considerada es la suma de pedidos `confirmed` de esa compañía/cliente/moneda. No incluye CxC ni notas de crédito; la integración con el saldo real de CxC está diferida y el límite sigue usando pedidos confirmados (ver [receivables-engine.md](receivables-engine.md)).
- La confirmación bloquea el alcance mediante advisory lock, suma exposición y valida `exposure + order_total <= credit_limit` antes de insertar.
- Si no hay perfil configurado, el límite no se aplica. El límite se configura explícitamente (`PUT /api/v1/sales/credit-limits`).
- No hay aprobación automática por exceso de crédito en este hito; el exceso se rechaza.

## 6. Impuestos y snapshots

- Las tasas, reglas y estados de validación vienen exclusivamente de R2-05. No hay tasas legales codificadas en Sales.
- El snapshot del pedido referencia `document_type = sales_order` y `document_id = order.id`.
- El snapshot y las líneas confirmadas no se recalculan cuando cambian reglas o precios.
- La validación legal/contable sigue pendiente; Sales no emite comprobantes fiscales.

## 7. Seguridad, idempotencia y observabilidad

- RLS forzada en tablas nuevas y registro en `platform.rls_policy_registry`; las tablas Sales existentes conservan su política.
- Permisos: `sales.quote.create/read`, `sales.order.manage`, `sales.credit.manage`, `sales.price.manage`.
- La creación de cotización valida el alcance de compañía; un usuario `member` necesita un alcance de compañía asignado por el servicio de autorización. Owner/admin no requieren alcance explícito.
- Idempotencia en creación de cotización, confirmación, cancelación, límite de crédito, alta/actualización de listas, asignación cliente-lista, configuración de política y decisión de descuento.
- Eventos outbox: `sales.quote.created`, `sales.order.confirmed`, `sales.order.cancelled`, `sales.credit_limit.updated`.
- Auditoría en las operaciones de documento, crédito, precios, asignaciones y aprobaciones.
- Configuración de política: vía administrativa central `PUT /api/v1/administration/approval-rules/sales.quote.discount/{currency}` con `Idempotency-Key` (tenant-wide, moneda y monto); la idempotencia incluye tipo, moneda y umbral. La consulta usa `GET /api/v1/administration/approval-rules`. La autorización de decisión es `administration.approval.manage`; el campo legado `required_role` no se expone ni participa. Decisión: `POST /api/v1/sales/quotes/{quoteId}/discount-approval`. Ver [approval-rule-administration.md](approval-rule-administration.md).
- La asignación y consulta de scopes de compañía se realiza en Administration (`/api/v1/administration/users/{userId}/company-scopes`), con `administration.user.manage`, validación de membresía, auditoría e idempotencia; ver [t-017-post-review.md](t-017-post-review.md).
- Cancelación reversible; pedidos y líneas confirmados no se editan.

## 8. Fuera de alcance

- Entregas. La facturación fiscal, CxC, cobros y notas de crédito pertenecen a R2-09/R2-10 y no a Sales.
- Comisiones, vendedores y condiciones de pago.
- Precios por canal o segmento (no existe todavía un modelo de canal/segmento en las cotizaciones).
- Descuentos porcentuales, descuentos globales autorizados y descuentos promocionales adicionales.
- Segmentación de reglas de aprobación por compañía y conversión FX; DEC-026 las deja fuera de alcance.
- Integración efectiva del límite de crédito con el saldo de CxC expuesto por R2-10 (diferida; no forma parte de R2-12A/B).
- Aprobación de excepciones de crédito y conversión multimoneda.
- Interfaces de usuario y reportes de ventas.
