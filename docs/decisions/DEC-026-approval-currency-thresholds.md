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

- La identidad funcional de una regla es `(tenant_id, type, currency)`. La moneda es obligatoria para toda regla nueva y se valida como código ISO 4217 de tres letras mayúsculas.
- `ApprovalRule` y `ApprovalRequest` incorporan `currency`. La comparación de importes solo se realiza cuando el importe y el umbral están expresados en la misma moneda; no se convierten importes ni tasas.
- `ApprovalService` expone la evaluación como resultado explícito (`NotRequired`, `Required`, `RuleMissing`) para que cada módulo aplique la política que le corresponde.
- En ventas, un descuento mayor a cero sin regla para la moneda de la cotización falla cerrado (`SALES_DISCOUNT_POLICY_NOT_CONFIGURED`). Una cotización sin descuento no consulta la regla ni se bloquea.
- En compras e inventario la regla se busca por la moneda del documento y se conserva la semántica previa de umbral opcional: sin regla no se exige aprobación. Cambiar esa semántica no fue autorizado por DEC-026 y queda registrado como riesgo.
- La política de descuentos se configura por moneda en `PUT /api/v1/sales/discount-policy`; el comando incluye `currency` y la respuesta lo devuelve. La clave de idempotencia incluye moneda y umbral.
- La aprobación de una cotización verifica que la solicitud corresponda al mismo tipo, importe y moneda que el descuento calculado por el servidor. El cliente no elige el importe ni la moneda efectiva de la solicitud.
- Se preservan RBAC (`administration.approval.manage`), la prohibición de autoaprobación, el aislamiento por tenant, la auditoría y la idempotencia existentes.

## 4. Reglas existentes y migración

La migración `20261225185904_AddApprovalCurrencyRules`:

- agrega `currency` nullable a `platform.approval_rules` y `platform.approval_requests`;
- **no asigna** VES, USD ni ninguna otra moneda por defecto;
- marca las reglas existentes como pendientes de configuración: `currency IS NULL` e `is_active = FALSE`;
- agrega una restricción que impide activar una regla sin moneda y valida el formato de la moneda;
- reemplaza la unicidad `(tenant, type)` por unicidad `(tenant, type, currency)` para reglas con moneda, y conserva una unicidad parcial para las reglas pendientes sin moneda;
- conserva las solicitudes históricas con `currency IS NULL`; esas solicitudes no satisfacen una verificación de aprobación con moneda y no se reinterpretan.

Una regla pendiente no se activa silenciosamente. Para usarla hay que configurar explícitamente una regla para la moneda correspondiente; la regla legada permanece visible en la base como pendiente.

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

## 7. Consecuencias y riesgos

- Las reglas existentes de compras e inventario dejan de aplicarse hasta configurarse por moneda. Como esos módulos conservan la semántica de umbral opcional, una orden o ajuste sin regla puede continuar sin aprobación. Cerrar esa brecha requeriría una decisión adicional.
- Una solicitud de descuento creada antes del despliegue con `currency IS NULL` no satisface la verificación de moneda; la cotización debe reconfigurarse bajo el nuevo modelo.
- No hay endpoint de administración de reglas de compras/inventario; su configuración sigue siendo programática. Las reglas pendientes se identifican por `currency IS NULL` e `is_active = FALSE`.
- Las claves de idempotencia de `sales.discount_policy.configure` emitidas antes del cambio conservan el hash del payload anterior. Reutilizarlas con el nuevo payload (que incluye moneda) devuelve conflicto en lugar de replay ambiguo; las operaciones nuevas siguen siendo idempotentes.
- Compatibilidad de despliegue: el código anterior consulta reglas por `(tenant, type)` sin moneda y puede ver la regla pendiente junto con la regla nueva o aplicar un umbral de otra moneda. La migración y el código deben desplegarse de forma coordinada, sin convivencia prolongada de versiones.
- El campo legado `required_role` no participa en la autorización. Ver [auditoría de `required_role`](../architecture/required-role-audit.md).

## 8. Evidencia

- [Evidencia de implementación R2-DEC-026](../../tasks/evidence/R2-DEC-026/execution-log.md)
- [Auditoría de `required_role`](../architecture/required-role-audit.md)
- [Motor de ventas](../architecture/sales-engine.md)
- [Revisión post-T-017](../architecture/t-017-post-review.md)
- [Revisión documental](../documentation-review.md)
- Implementación: `ApprovalService`, `platform.approval_rules`, `platform.approval_requests`, `SalesOperationsModule`, `PurchasingModule`, `StockLedgerService`, migración `AddApprovalCurrencyRules`
- Pruebas: `ConfigurationApprovalTests`, `SalesPricingTests`, `ApprovalRuleMigrationTests`, `PurchasingTests`, `InventoryOperationsTests`, `SalesR2HttpTests`
