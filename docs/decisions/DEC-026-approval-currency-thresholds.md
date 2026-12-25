# DEC-026 — Umbrales de aprobación por moneda

**Fecha:** 2026-12-25
**Estado:** Aprobada por el responsable del proyecto (decisión de producto autorizada el 2026-12-25)
**Alcance:** T-017 (descuentos de venta), reglas de aprobación de compras e inventario y operación multimoneda
**Dueño:** Producto + Arquitectura

## 1. Contexto

`platform.approval_rules` comparaba un único `threshold_amount` por `(tenant, type)`, sin moneda. Una cotización en VES y otra en USD compartían el mismo umbral numérico, de modo que la moneda del documento no participaba en la decisión de aprobación. El mismo `ApprovalService` se usa en ventas, compras e inventario, y todos esos documentos manejan moneda.

La revisión post-T-017 registró el hallazgo como propuesta. Esta decisión autoriza el modelo de umbrales por moneda y fija el tratamiento de las reglas existentes y de las monedas sin regla.

## 2. Decisión

1. Los umbrales de aprobación son **independientes por moneda**.
2. Las reglas mantienen alcance **tenant-wide**; no se agrega alcance por compañía.
3. No se realizan **conversiones FX** ni se usan tasas de cambio para comparar descuentos o importes contra umbrales.
4. La ausencia de una regla para la moneda de una cotización **impide aplicar descuentos** que requieran evaluación de aprobación.
5. La ausencia de una regla **no bloquea cotizaciones sin descuentos**.
6. Las reglas existentes deberán tener una **moneda explícita** antes de poder utilizarse bajo el nuevo modelo.
7. La segmentación por compañía queda **diferida**; no se implementa en esta iteración.

## 3. Modelo implementado

- La identidad funcional de una regla es `(tenant_id, type, currency)`. La moneda es obligatoria para toda regla nueva y se valida contra el catálogo central ISO 4217; no basta el formato de tres letras.
- `ApprovalRule` y `ApprovalRequest` incorporan `currency`. La comparación de importes solo se realiza cuando el importe y el umbral están expresados en la misma moneda; no se convierten importes ni tasas.
- `ApprovalService` expone la evaluación como resultado explícito (`NotRequired`, `Required`, `RuleMissing`) para que cada módulo aplique la política que le corresponde.
- En ventas, un descuento mayor a cero sin regla para la moneda de la cotización falla cerrado (`SALES_DISCOUNT_POLICY_NOT_CONFIGURED`). Una cotización sin descuento no consulta la regla ni se bloquea.
- En compras e inventario la regla se busca por la moneda del documento y se conserva la semántica previa de umbral opcional: sin regla no se exige aprobación. Cambiar esa semántica no fue autorizado por DEC-026 y queda registrado como riesgo.
- La configuración es central en Administration: `GET /api/v1/administration/approval-rules` y `PUT /api/v1/administration/approval-rules/{type}/{currency}` con `Idempotency-Key`. Reemplaza la ruta específica de Ventas; los tipos soportados son `sales.quote.discount`, `purchasing.purchase_order` e `inventory.adjustment`. La clave de idempotencia incluye tipo, moneda y umbral.
- La aprobación de una cotización verifica que la solicitud corresponda al mismo tipo, importe y moneda que el descuento calculado por el servidor. El cliente no elige el importe ni la moneda efectiva de la solicitud.
- Se preservan RBAC (`administration.approval.manage`), la prohibición de autoaprobación, el aislamiento por tenant, la auditoría y la idempotencia existentes. Las reglas legadas se listan como pendientes (`currency: null`, `isActive: false`, `pendingConfiguration: true`).
- La validación ISO 4217 se centraliza en `CurrencyCode` (SharedKernel) y la usan todos los normalizadores de módulos; la fuente y el mecanismo de actualización están en [currency-catalog.md](../architecture/currency-catalog.md).
- La administración central y su justificación están en [approval-rule-administration.md](../architecture/approval-rule-administration.md).

## 4. Reglas existentes y migración

La migración `20261225185904_AddApprovalCurrencyRules`:

- agrega `currency` nullable a `platform.approval_rules` y `platform.approval_requests`;
- **no asigna** VES, USD ni ninguna otra moneda por defecto;
- marca las reglas existentes como pendientes de configuración: `currency IS NULL` e `is_active = FALSE`;
- agrega una restricción que impide activar una regla sin moneda y valida el formato de la moneda;
- reemplaza la unicidad `(tenant, type)` por unicidad `(tenant, type, currency)` para reglas con moneda, y conserva una unicidad parcial para las reglas pendientes sin moneda;
- conserva las solicitudes históricas con `currency IS NULL`; esas solicitudes no satisfacen una verificación de aprobación con moneda y no se reinterpretan.

Una regla pendiente no se activa silenciosamente. Para usarla hay que configurar explícitamente una regla para la moneda correspondiente; la regla legada permanece visible en la base y en `GET /api/v1/administration/approval-rules` como pendiente. La restricción SQL de la migración valida formato; la pertenencia al catálogo ISO 4217 se valida en la capa de aplicación centralizada.

La reversión de la migración no destruye reglas: si un tenant/tipo ya tiene más de una moneda, la reconstrucción de la unicidad anterior falla y revierte la bajada. Antes de bajar hay que consolidar manualmente las reglas.

## 5. Ausencia de regla aplicable

| Caso | Comportamiento |
|---|---|
| Cotización sin descuento, sin regla | Se permite |
| Cotización con descuento y sin regla para su moneda | Se rechaza; no se aplica el descuento |
| Cotización con descuento y regla en otra moneda | Se rechaza; no se usa la regla de otra moneda |
| Cotización con descuento y regla en la misma moneda, importe menor al umbral | Se permite sin solicitud |
| Cotización con descuento y regla en la misma moneda, importe igual o mayor al umbral | Se crea solicitud y se bloquea la confirmación hasta su aprobación |
| Actor con `administration.approval.manage` | Conserva la autorización directa existente, sin solicitud |

## 6. Fuera de alcance

- Segmentación de reglas por compañía.
- Conversión FX y uso de tasas de cambio.
- Nuevos flujos de aprobación no relacionados con DEC-026.
- Cambios generales de RBAC.
- Eliminación de `platform.approval_rules.required_role`. La auditoría de ese campo se mantiene separada y no autoriza su eliminación.

## 7. Consecuencias, riesgos y despliegue

- Las reglas existentes de compras e inventario dejan de aplicarse hasta configurarse por moneda. Como esos módulos conservan la semántica de umbral opcional, una orden o ajuste sin regla puede continuar sin aprobación. Cerrar esa brecha requeriría una decisión adicional.
- Una solicitud de descuento creada antes del despliegue con `currency IS NULL` no satisface la verificación de moneda; la cotización debe reconfigurarse bajo el nuevo modelo.
- La configuración de compras e inventario ya no es solo programática: se realiza por la vía central de Administration. Las reglas pendientes se identifican con `currency IS NULL`, `is_active = FALSE` y `pendingConfiguration = true`.
- Las operaciones de configuración usan la operación de idempotencia central `administration.approval_rule.configure`; no se conserva una operación de Ventas separada.
- El campo legado `required_role` no participa en la autorización. Ver [auditoría de `required_role`](../architecture/required-role-audit.md).
- El catálogo ISO es de aplicación; las restricciones SQL conservan la validación sintáctica como defensa. Si se requiere integridad referencial de monedas en la base, será una decisión arquitectónica posterior.

### 7.1 Secuencia segura de despliegue

La versión anterior a DEC-026 consulta reglas por `(tenant, type)` y no entiende la moneda. La versión nueva consulta por `(tenant, type, currency)`. Durante una convivencia de versiones, una instancia anterior podría leer una regla con moneda y aplicarla sin considerar la moneda; además, la propia migración desactiva las reglas legadas, de modo que no debe haber escrituras mientras el código antiguo sigue activo.

Secuencia recomendada:

1. Avisar la ventana y **detener instancias antiguas o congelar escrituras** de operaciones monetarias; no debe quedar código anterior ejecutándose contra el esquema nuevo.
2. Tomar respaldo verificado y aplicar `20261225185904_AddApprovalCurrencyRules` (solo en el entorno autorizado; nunca en compartido desde esta tarea).
3. Desplegar el código con DEC-026 y la configuración central/ISO.
4. Antes de reanudar el tráfico, configurar por `PUT /api/v1/administration/approval-rules/{type}/{currency}` las reglas necesarias para cada moneda operativa de Ventas, Compras e Inventario. Verificar con `GET` que no queden reglas pendientes obligatorias y que las legadas sigan inactivas.
5. Reanudar escrituras y validar cotizaciones con descuento, órdenes y ajustes.

No se introduce un modo de compatibilidad de doble lectura/escritura: el código antiguo no puede interpretar correctamente una regla con moneda. Si se exige despliegue sin ventana, se necesitaría un release intermedio que entienda las columnas nuevas y no aplique reglas sin moneda, lo que no forma parte de esta corrección.

**Rollback:** antes de volver a una versión anterior hay que desactivar o retirar las reglas con moneda; de lo contrario, el código antiguo las aplicaría sin considerar la moneda. La migración descendente falla si existe más de una moneda para el mismo tenant/tipo y debe coordinarse con el respaldo. No se ejecutó ningún despliegue ni migración compartida en esta tarea.

## 8. Evidencia

- [Evidencia de implementación R2-DEC-026](../../tasks/evidence/R2-DEC-026/execution-log.md)
- [Administración central de reglas](../architecture/approval-rule-administration.md)
- [Catálogo de monedas ISO 4217](../architecture/currency-catalog.md)
- [Auditoría de `required_role`](../architecture/required-role-audit.md)
- [Motor de ventas](../architecture/sales-engine.md)
- [Revisión post-T-017](../architecture/t-017-post-review.md)
- [Revisión documental](../documentation-review.md)
- Implementación: `ApprovalService`, `ApprovalTypes`, `ApprovalRuleAdministrationService`, `CurrencyCode`, `AdministrationEndpoints`, `platform.approval_rules`, `platform.approval_requests`, `SalesOperationsModule`, `PurchasingModule`, `StockLedgerService`, migración `AddApprovalCurrencyRules`
- Pruebas: `ApprovalRuleAdministrationTests`, `ApprovalRuleAdministrationHttpTests`, `CurrencyCodeTests`, `ConfigurationApprovalTests`, `SalesPricingTests`, `ApprovalRuleMigrationTests`, `PurchasingTests`, `InventoryOperationsTests`, `SalesR2HttpTests`
