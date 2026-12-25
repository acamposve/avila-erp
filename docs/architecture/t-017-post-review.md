# Revisión funcional posterior a T-017

**Fecha:** 2026-12-25
**Rama:** `fix/t-017-review`
**Estado:** hallazgos verificados y correcciones habilitadas; T-017 sigue parcial. Las decisiones de producto pendientes se registran como propuesta.

## 1. Contexto

Revisión de la implementación merged en el PR #48 (listas de precios, resolución de precio en servidor y aprobación de descuentos). El producto inicial es para micro y pequeñas empresas comerciales y pequeñas distribuidoras venezolanas, con una sola ubicación y pocos trabajadores. No se cambia el modelo de tenancy, el modelo monetario ni el alcance funcional.

## 2. Hallazgos

### 2.1 Autorización de descuentos: comportamiento confirmado

El comportamiento actual coincide con la interpretación funcional propuesta:

| Caso | Comportamiento | Evidencia |
|---|---|---|
| Vendedor sin `administration.approval.manage` supera el umbral | Se crea solicitud pendiente; la confirmación del pedido queda bloqueada | `SalesPricingTests.Discount_above_threshold_requires_approval_and_blocks_confirmation`; `SalesR2HttpTests.Sales_pricing_and_discount_approval_endpoints_work_for_scoped_member` |
| Owner/admin con el permiso aplica el descuento | No se crea solicitud; la cotización no queda bloqueada | `SalesPricingTests.Owner_with_approval_permission_can_apply_discount_without_request` |
| El solicitante intenta aprobar su propia solicitud | `ApprovalService` rechaza la decisión | `ConfigurationApprovalTests.Missing_approval_blocks_operation_and_segregation_is_enforced` |
| Solicitud pendiente o rechazada | No se convierte en pedido | Pruebas de bloqueo pendiente y rechazo en `SalesPricingTests` |

No se cambió esta autorización. La autoridad efectiva es el permiso `administration.approval.manage`, con bloqueo de autoaprobación; no el campo `RequiredRole` (ver §2.4).

### 2.2 Umbrales y monedas: decisión requerida

**Problema actual.** `platform.approval_rules` solo tiene un `ThresholdAmount` por `(tenant, type)`; no tiene moneda. `SalesOperationsModule` suma los descuentos en la moneda de la cotización y llama a `ApprovalService.RequiresApprovalAsync(unit, type, discountTotal)`; el servicio compara `amount >= rule.ThresholdAmount` sin moneda. Por tanto, un umbral configurado en VES se aplica numéricamente a una cotización en USD. El mismo servicio se usa en compras e inventario, que también manejan moneda.

**Propuesta: `DEC-026` — umbrales de aprobación por moneda.** Está registrada como propuesta en [decisions/README.md](../decisions/README.md). No se implementa todavía.

Opciones:

| Opción | Descripción | Recomendación |
|---|---|---|
| A. Umbral independiente por moneda, tenant-wide | `ApprovalRule` y `ApprovalRequest` incorporan `Currency`; la regla se busca por `(tenant, type, currency)`. No hay conversión. | **Recomendada** para el producto inicial |
| B. Umbral por moneda y compañía | Añade `CompanyId` y una regla de precedencia company → tenant. | Diferir hasta que exista operación multiempresa real; hoy añade configuración sin resolver el problema de moneda |
| C. Un umbral con conversión FX | Compara convertido a moneda funcional. | No viable sin política FX aprobada (`DEC-022` / `DEC-024`) y sin tasa trazable |

Recomendación de implementación futura:

- añadir `Currency` obligatorio a `ApprovalRule` y `ApprovalRequest`; unicidad `(tenant, type, currency)`;
- `RequiresApprovalAsync`/`EnsureApprovedAsync` reciben la moneda y solo comparan importes de la misma moneda;
- las llamadas de Sales, Purchasing e Inventory pasan la moneda del documento;
- la configuración de política expone la moneda; el endpoint actual `PUT /api/v1/sales/discount-policy` cambia de contrato;
- no usar conversion ni tipos de cambio en esta decisión.

Decisiones pendientes dentro de la propuesta:

1. **Reglas existentes:** `required_role` es una columna legada sin efecto (ver §2.4); las reglas actuales no tienen moneda. Definir si se migran a una moneda elegida por el propietario, se desactivan o se aplica una regla de transición.
2. **Moneda sin regla:** decidir si no hay umbral (semántica actual de ausencia de regla) o si se bloquea la cotización/operación hasta configurar la política. La opción recomendada para no abrir un bypass es fallar cerrado, pero requiere autorización.
3. **Segmentación por compañía:** no se recomienda en la primera iteración; el producto inicial es de una sola ubicación y el tenant ya delimita la política.

### 2.3 Scopes de compañía: operación administrativa implementada

El hallazgo O-09 queda cubierto por endpoints de Administration:

- `PUT /api/v1/administration/users/{userId}/company-scopes/{companyId}` con `Idempotency-Key`;
- `GET /api/v1/administration/users/{userId}/company-scopes`.

Reglas implementadas:

- permiso `administration.user.manage` (owner/admin); un `member` no puede asignar ni consultar;
- la compañía debe existir en el tenant; se valida vía `IAdministrationModule.GetCompanyAsync`;
- el usuario destino debe tener membresía activa en el tenant con rol `member`;
- aislamiento por `tenant_id`, bloqueo asesor por usuario/compañía, idempotencia y auditoría `administration.user.company_scope.assigned`;
- los scopes se consultan filtrando `scope_type = 'company'` y el tenant del contexto;
- se retiró `AuthorizationService.AssignScopeAsync` como ruta interna no auditada; la asignación queda en `AccessScopeAdministrationService`.

La operación pertenece a Administration por ruta y permiso; la implementación de almacenamiento queda en `Avila.Platform.Authorization`, dueño de `platform.access_scopes`.

### 2.4 `RequiredRole`: sin efecto y configuración pública retirada

`RequiredRole` no participa en `ApprovalService.ConfigureRuleAsync`, `RequestAsync`, `DecideAsync`, `EnsureApprovedAsync` ni `RequiresApprovalAsync`. La autorización de decisión es `Permissions.AdministrationApprovalManage`; el solicitante no puede aprobar su propia solicitud.

Corrección habilitada:

- se retiró `RequiredRole` de `ConfigureDiscountPolicyCommand`, `DiscountPolicyDto` y del request/response de la política de descuentos;
- `ApprovalService.ConfigureRuleAsync` ya no acepta ni registra un rol requerido;
- se mantiene la columna `platform.approval_rules.required_role` como dato legado para evitar una migración destructiva no autorizada; no se lee ni se expone;
- se recomienda una migración posterior para eliminar la columna, con autorización explícita del propietario. No se debe reutilizar el campo como segunda política de permisos.

## 3. Decisiones que requieren autorización

1. `DEC-026`: modelo de umbrales por moneda (opción A recomendada) y tratamiento de reglas sin moneda / monedas sin regla.
2. Segmentación por compañía: recomendación de diferirla; confirmar.
3. Autorización para una futura migración destructiva que elimine `platform.approval_rules.required_role`.

## 4. Riesgos residuales

- Mientras `DEC-026` no se resuelva, el umbral sigue comparando importes de monedas distintas; el riesgo es de política comercial, no de cálculo de impuestos.
- El flujo de vendedor requiere que un owner/admin asigne primero el scope de compañía; sin ese paso, un `member` no puede crear cotizaciones.
- La operación administrativa de scopes usa una lectura de membresía de Identity separada de la UoW; no hay escritura cruzada de identidad. La validación de membresía puede quedar obsoleta si cambia el rol justo después de asignar el scope.
- La columna legada `required_role` sigue existiendo aunque no tenga efecto.

## 5. Pendientes de T-017

Siguen pendientes de T-017: entregas, comisiones (`DEC-019`), devoluciones, precios por canal/segmento, descuentos porcentuales/globales y la integración del crédito con CxC. T-017 no se declara completa ni `verified`.

## 6. Referencias

- [sales-engine.md](sales-engine.md)
- [security.md](security.md)
- [documentation-review.md](../documentation-review.md)
- [T-017](../tasks/T-017-sales.md)
- [DEC-026](../decisions/README.md)
