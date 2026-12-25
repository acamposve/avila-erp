# T-017 — Verification

| Criterio | Evidencia | Resultado |
|---|---|---|
| `AC-VEN-02` — descuento sobre umbral de vendedor sin permiso exige aprobación y bloquea confirmación | `SalesPricingTests.Discount_above_threshold_requires_approval_and_blocks_confirmation`; `SalesR2HttpTests.Sales_pricing_and_discount_approval_endpoints_work_for_scoped_member`; auditoría `approval.requested`/`approval.approved` | pass (implementado; verificación humana pendiente) |
| `VEN-R-01` — el precio se resuelve en servidor; el cliente no puede imponerlo | Contrato `SalesQuoteLineInput` sin `UnitPrice`; `SalesPricingTests.Server_resolves_customer_list_base_list_effective_dates_and_item_fallback`; prueba HTTP que confirma precio de lista | pass |
| `VEN-R-12` — todo cambio de precio o descuento queda auditado | `SalesPricingTests` verifica `sales.price_list.created`, `sales.price_list.item.updated`, `sales.customer_price_list.assigned`, `approval.rule.configured`, `approval.requested` y `approval.approved` | pass |
| Aislamiento multi-tenant de listas | `GetPriceListAsync` bajo otro tenant devuelve `null`; RLS forzada y registro de políticas en migraciones; suite completa incluye `RlsPolicyTests` | pass |
| Concurrencia/unicidad de listas base | `Base_price_lists_cannot_overlap_and_member_cannot_manage_pricing` + advisory lock por compañía/moneda | pass |
| Idempotencia de comandos nuevos | Los comandos de lista, ítem, asignación, política y decisión usan `IdempotencyService`; creación de cotización y confirmación ya tenían replay cubierto | implementado; replay específico de listas/política no agregado en esta rebanada |
| Permisos de gestión de precios | `SalesPriceManage`; prueba de miembro sin permiso y endpoint HTTP con 403 | pass |
| Exportación de los nuevos datos | `SalesPricingTests` verifica entidades `price_list`, `price_list_item` y `customer_price_list` | pass |

## Qué se probó

- Resolución de precio con lista de cliente, lista base, vigencia y fallback al precio del artículo.
- Bloqueo de confirmación con solicitud pendiente y liberación tras aprobación.
- Que un actor con permiso de aprobación puede aplicar descuento sin solicitud.
- Que un usuario `member` con alcance de compañía puede crear la cotización y que sin el permiso de aprobación no puede aprobarla.
- RLS, registro de políticas, grants, exportación y auditoría de las operaciones nuevas.
- Aplicación limpia de las migraciones en PostgreSQL 18.

## Qué no se probó

- Entregas, comisiones, devoluciones comerciales, precios por canal/segmento, descuentos porcentuales/globales y wiring del crédito con CxC.
- La asignación pública de scopes de compañía se probó en la revisión posterior [R2-POST-T-017](../R2-POST-T-017/verification.md); no se repitió en esta rebanada.
- Carga concurrente específica de creación de listas o decisiones de aprobación.
- Verificación humana formal de la tarea.

## Riesgos residuales

- El umbral de descuento es tenant-wide y no por compañía porque `ApprovalRule` no tiene ese alcance.
- Un actor con `administration.approval.manage` puede aplicar descuentos sin solicitud; el criterio `AC-VEN-02` se enfoca en el vendedor sin permiso.
- La operación del rol `member` sigue requiriendo provisioning previo de un scope de compañía; la operación administrativa ya existe (ver [R2-POST-T-017](../R2-POST-T-017/verification.md)).
