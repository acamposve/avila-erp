# Administración central de reglas de aprobación

**Fecha:** 2026-12-25
**Estado:** implementado sobre el PR #50
**Alcance:** configuración de umbrales por tipo y moneda para Ventas, Compras e Inventario

## 1. Contexto

Antes de esta corrección, la única vía pública para configurar un umbral era `PUT /api/v1/sales/discount-policy`, propia de Ventas. Compras e Inventario usaban `ApprovalService` para evaluar reglas, pero no tenían una vía administrativa pública para configurarlas y no existía un mecanismo administrativo general que pudiera extenderse. El endpoint de Ventas duplicaba el rol de una superficie de administración y no cubría los otros módulos.

## 2. Decisión

Se crea una superficie administrativa **central** en Administration, respaldada por Platform:

- `GET /api/v1/administration/approval-rules` devuelve las reglas del tenant, incluidas las reglas legadas pendientes, y la lista de tipos soportados.
- `GET /api/v1/administration/approval-rules?type=...` filtra por tipo.
- `PUT /api/v1/administration/approval-rules/{type}/{currency}` con `Idempotency-Key` y cuerpo `{ "thresholdAmount": decimal }` crea o actualiza la regla de `(tenant, type, currency)`.

La regla se identifica por `(tenant_id, type, currency)`, acepta únicamente los tipos del catálogo central `ApprovalTypes` y una moneda del catálogo ISO 4217 ([currency-catalog.md](currency-catalog.md)). No se acepta un tipo arbitrario, no se segmenta por compañía y no se convierte moneda.

### Tipos soportados

| Tipo | Módulo que lo evalúa |
|---|---|
| `sales.quote.discount` | Ventas (descuento de cotización) |
| `purchasing.purchase_order` | Compras (orden de compra) |
| `inventory.adjustment` | Inventario (ajuste de stock) |

Los contratos de Ventas mantienen `SalesApprovalTypes.QuoteDiscount` como alias del tipo central; Compras e Inventario usan directamente `ApprovalTypes`. El catálogo de tipos y la validación de moneda son responsabilidad de Platform; los módulos no crean endpoints administrativos propios.

## 3. Capas y responsabilidades

- **Platform:** `ApprovalService` sigue siendo el dueño de la persistencia, la evaluación, las solicitudes, las decisiones y la auditoría de reglas; `ApprovalTypes` y `CurrencyCode` son catálogos centrales; `ApprovalRuleAdministrationService` añade la frontera administrativa común.
- **Administration API:** expone las rutas, exige `administration.approval.manage`, valida el contrato HTTP y traduce errores. Reutiliza el patrón ya usado para scopes de compañía, donde la API de Administration invoca un servicio de Platform.
- **Módulos:** Ventas, Compras e Inventario solo **evalúan** reglas con la moneda de su documento. No configuran reglas ni conocen la tabla.
- **Contratos:** los módulos de negocio no se conocen entre sí para esta función. `ApprovalTypes` evita duplicar literales de tipo y fija la identidad compartida.
- **Seguridad:** la autorización es RBAC (`administration.approval.manage`), la operación es tenant-wide y se apoya en RLS forzada y filtros `tenant_id`; no se acepta `tenant_id` del cliente.
- **Idempotencia:** `PUT` exige `Idempotency-Key`; la clave se asocia a `type`, `currency` y umbral normalizado. Un replay devuelve la misma regla y un payload distinto con la misma clave devuelve conflicto.
- **Auditoría:** `ApprovalService` registra `approval.rule.configured` con antes/después (tipo, moneda, umbral y estado), actor, tenant, correlación y la cadena de auditoría existente. Las lecturas no generan auditoría.

## 4. Comportamiento de aprobación

- La evaluación usa exclusivamente la regla de la misma moneda; no hay fallback a otra moneda ni conversión.
- En Ventas, un descuento mayor a cero sin regla para la moneda de la cotización falla cerrado (`SALES_DISCOUNT_POLICY_NOT_CONFIGURED`); una cotización sin descuento no se bloquea.
- En Compras e Inventario se conserva la semántica previa de umbral opcional: sin regla del documento no se exige aprobación. Configurar una regla por moneda no cambia esa decisión de producto; ampliar el fallo cerrado a esos módulos requiere una decisión adicional.
- Las reglas históricas sin moneda siguen con `currency IS NULL` e `is_active = false`; `GET` las expone con `pendingConfiguration = true`. Configurar una moneda crea una regla nueva y no reescribe la legada.
- `required_role` no participa. La autorización efectiva es RBAC.

## 5. Retiro de la ruta específica de Ventas

`PUT /api/v1/sales/discount-policy` y el comando/DTO de política de descuentos de Ventas se retiraron para no mantener dos superficies administrativas equivalentes. La ruta central reemplaza el contrato; el PR #50 no estaba fusionado al realizar la corrección. La decisión de aprobación de descuentos sigue siendo `POST /api/v1/sales/quotes/{quoteId}/discount-approval`.

## 6. Compatibilidad y despliegue

El código anterior a DEC-026 consulta reglas por `(tenant, type)` sin moneda y no puede convivir con una versión nueva que cree reglas por moneda. La secuencia segura se documenta en [DEC-026 §7](../decisions/DEC-026-approval-currency-thresholds.md#7-consecuencias-riesgos-y-despliegue): detener escrituras/instancias antiguas, aplicar la migración, desplegar el código nuevo, configurar las reglas antes de reanudar el tráfico y no hacer rollback a código antiguo mientras existan reglas con moneda.

## 7. Pruebas

- `ApprovalRuleAdministrationTests`: configuración de los tres tipos y dos monedas, actualización auditada, RBAC owner/admin/member, moneda/tipo/umbral inválidos, idempotencia, reglas legadas y aislamiento tenant.
- `ApprovalRuleAdministrationHttpTests`: rutas públicas, `Idempotency-Key`, RBAC, validación ISO y tipo, replay/conflicto, listado/filtro y auditoría.
- `PurchasingTests` e `InventoryOperationsTests` configuran sus reglas a través de la vía central.
- `SalesPricingTests` y `SalesR2HttpTests` usan la misma vía central para Ventas.

## 8. Fuera de alcance

- Segmentación por compañía.
- Conversión FX.
- Aprobación con roles configurables por regla (`required_role` sigue siendo legado y no se elimina).
- Nuevos tipos de aprobación fuera de los tres existentes.
- Configuración por interfaz gráfica.

## 9. Referencias

- [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md)
- [Catálogo de monedas](currency-catalog.md)
- [Seguridad](security.md)
- [Auditoría de required_role](required-role-audit.md)
