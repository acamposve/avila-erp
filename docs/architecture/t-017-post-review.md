# Revisión funcional posterior a T-017

**Fecha:** 2026-12-25
**Rama:** `fix/t-017-review`
**Estado:** hallazgos verificados y correcciones habilitadas; T-017 sigue parcial. DEC-026 fue aprobada e implementada el 2026-12-25; la eliminación de `required_role` sigue sin autorización.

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

### 2.2 Umbrales y monedas: DEC-026 aprobada e implementada

**Problema actual (estado previo).** `platform.approval_rules` tenía un `ThresholdAmount` por `(tenant, type)` sin moneda. `SalesOperationsModule` sumaba los descuentos en la moneda de la cotización y llamaba a `ApprovalService.RequiresApprovalAsync(unit, type, discountTotal)`; el servicio comparaba `amount >= rule.ThresholdAmount` sin moneda. Por tanto, un umbral configurado en VES se aplicaba numéricamente a una cotización en USD. El mismo servicio se usa en compras e inventario, que también manejan moneda.

**Decisión: `DEC-026` aprobada el 2026-12-25.** Opción A: umbral independiente por moneda, tenant-wide. Ver [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md).

| Opción | Descripción | Resultado |
|---|---|---|
| A. Umbral independiente por moneda, tenant-wide | `ApprovalRule` y `ApprovalRequest` incorporan `Currency`; la regla se busca por `(tenant, type, currency)`. No hay conversión. | **Aprobada** |
| B. Umbral por moneda y compañía | Añade `CompanyId` y una regla de precedencia company → tenant. | Diferida; no se implementa |
| C. Un umbral con conversión FX | Compara convertido a moneda funcional. | Rechazada; requeriría política FX aprobada (`DEC-022` / `DEC-024`) |

Decisiones resueltas:

1. **Reglas existentes:** la migración no asigna VES, USD ni otra moneda por defecto. Las reglas existentes quedan con `currency IS NULL` e inactivas, identificadas como pendientes de configuración, y no se activan silenciosamente.
2. **Moneda sin regla:** en cotizaciones, un descuento mayor a cero sin regla para la moneda falla cerrado; una cotización sin descuento no se bloquea. En compras e inventario se conserva la semántica previa de umbral opcional, no autorizada a cambiar por DEC-026.
3. **Segmentación por compañía:** diferida; el tenant y la moneda delimitan la política.

Implementación:

- `ApprovalRule` y `ApprovalRequest` incorporan `currency`; la unicidad de la regla es `(tenant, type, currency)`.
- `ApprovalService` evalúa por moneda y devuelve `NotRequired`, `Required` o `RuleMissing`; las llamadas de Sales, Purchasing e Inventory pasan la moneda del documento.
- La configuración se centraliza en Administration (`GET/PUT /api/v1/administration/approval-rules`); la moneda y el tipo forman parte de la identidad y la idempotencia incluye tipo, moneda y umbral. Se retiró la ruta específica de Ventas para no duplicar la superficie administrativa.
- La confirmación del pedido verifica que la solicitud corresponda al mismo tipo, importe y moneda que el descuento calculado por el servidor.
- La moneda se valida contra el catálogo ISO 4217 central (fuente y actualización en [currency-catalog.md](currency-catalog.md)); no se acepta solo el formato de tres letras.
- No se usan conversiones ni tipos de cambio.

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

`RequiredRole` no participa en `ApprovalService.ConfigureRuleAsync`, `RequestAsync`, `DecideAsync`, `EvaluateAsync` ni `EnsureApprovedAsync`. La autorización de decisión es `Permissions.AdministrationApprovalManage`; el solicitante no puede aprobar su propia solicitud. La auditoría completa y la recomendación están en [required-role-audit.md](required-role-audit.md).

Corrección habilitada:

- se retiró `RequiredRole` de la configuración pública de descuentos que existía entonces (hoy la configuración es central);
- `ApprovalService.ConfigureRuleAsync` ya no acepta ni registra un rol requerido;
- se mantiene la columna `platform.approval_rules.required_role` como dato legado para evitar una migración destructiva no autorizada; no se lee ni se expone;
- la auditoría concluye que el campo es redundante y recomienda una migración posterior para eliminarlo, con autorización explícita del propietario; no se ejecutó ninguna migración destructiva. No se debe reutilizar el campo como segunda política de permisos.

## 3. Decisiones resueltas y pendientes

1. `DEC-026`: **resuelta** el 2026-12-25 e implementada; ver [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md).
2. Segmentación por compañía: **diferida** por DEC-026; no se implementa en esta iteración.
3. Eliminación de `platform.approval_rules.required_role`: **pendiente de autorización**. La auditoría recomienda retirarlo en una migración posterior; no se ejecutó.

## 4. Riesgos residuales

- Las reglas existentes de compras e inventario quedan pendientes de moneda. Como esos módulos conservan la semántica de umbral opcional, una operación sin regla puede seguir sin aprobación; cerrar esa brecha requiere una decisión adicional.
- Una solicitud de descuento histórica con `currency IS NULL` no satisface la verificación de moneda; la cotización debe reconfigurarse bajo el modelo nuevo.
- El flujo de vendedor requiere que un owner/admin asigne primero el scope de compañía; sin ese paso, un `member` no puede crear cotizaciones.
- La operación administrativa de scopes usa una lectura de membresía de Identity separada de la UoW; no hay escritura cruzada de identidad. La validación de membresía puede quedar obsoleta si cambia el rol justo después de asignar el scope.
- La columna legada `required_role` sigue existiendo aunque no tenga efecto.

## 5. Pendientes de T-017

Siguen pendientes de T-017: entregas, comisiones (`DEC-019`), devoluciones, precios por canal/segmento, descuentos porcentuales/globales y la integración del crédito con CxC. T-017 no se declara completa ni `verified`.

## 6. Referencias

- [sales-engine.md](sales-engine.md)
- [security.md](security.md)
- [documentation-review.md](../documentation-review.md)
- [T-017](../../tasks/T-017-sales.md)
- [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md)
- [Auditoría de required_role](required-role-audit.md)
