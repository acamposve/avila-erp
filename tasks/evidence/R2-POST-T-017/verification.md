# R2-POST-T-017 — Verification

## Hallazgos y resultado

| Hallazgo | Evidencia | Resultado |
|---|---|---|
| Vendedor sin permiso requiere aprobación al superar umbral | `SalesPricingTests.Discount_above_threshold_requires_approval_and_blocks_confirmation`; `SalesR2HttpTests.Sales_pricing_and_discount_approval_endpoints_work_for_scoped_member` | pass; comportamiento conservado |
| Owner/admin con permiso aplica descuento directo | `SalesPricingTests.Owner_with_approval_permission_can_apply_discount_without_request` | pass; comportamiento conservado |
| Solicitante no puede aprobar su propia solicitud | `ConfigurationApprovalTests.Missing_approval_blocks_operation_and_segregation_is_enforced` | pass; sin cambio |
| Cotización con aprobación pendiente no se convierte | `SalesPricingTests.Discount_above_threshold_requires_approval_and_blocks_confirmation` | pass |
| Cotización con aprobación rechazada no se convierte | `SalesPricingTests.Rejected_discount_approval_still_blocks_confirmation` | pass |
| Umbrales no comparan monedas equivalentes | Código actual: `ApprovalRule` sin moneda y `RequiresApprovalAsync` compara `amount >= threshold`; propuesta `DEC-026` | **fallo identificado; no corregido sin decisión** |
| Administración de scopes de compañía | `AccessScopeAdministrationTests` (asignación, replay, conflicto de clave, consulta, auditoría, permisos, membresía y aislamiento) | pass |
| `RequiredRole` sin efecto | `ApprovalService` no lo lee; configuración pública retirada; columna legada pendiente de eliminación | corregido parcialmente; migración destructiva pendiente de autorización |
| Permisos owner/admin vs member | `AuthorizationPermissionTests` | pass |
| Modelo EF sin cambios pendientes | `dotnet ef migrations has-pending-model-changes` en Platform y Sales | pass |

## Qué se probó

- Asignación idempotente de un scope de compañía por owner a un `member` activo del tenant.
- Rechazo de asignación por un `member`, por compañía de otro tenant, por usuario sin membresía en el tenant y por objetivo con rol distinto de `member`.
- Consulta de scopes de compañía con RLS/tenant y permisos.
- Auditoría `administration.user.company_scope.assigned` y ausencia de scopes cruzados.
- Flujo de descuento con solicitud pendiente, aprobación, rechazo y bloqueo de confirmación.
- Política de descuentos sin `requiredRole` en la respuesta pública.
- Build Release, suite completa y verificación de migraciones pendientes.

## Qué no se probó

- `DEC-026`: umbral independiente por moneda, segmentación por compañía, reglas existentes sin moneda y comportamiento de moneda sin regla.
- Migración destructiva de `platform.approval_rules.required_role`.
- Concurrencia de asignaciones de scopes con múltiples claves distintas (la unicidad y el bloqueo asesor están implementados; la prueba cubre replay/conflicto y unicidad).
- Verificación humana formal de la revisión.

## Riesgos residuales

- Mientras `DEC-026` no se resuelva, el umbral sigue comparando importes de monedas distintas.
- La validación de membresía de Identity se realiza con una lectura separada de la UoW; puede quedar obsoleta si el rol cambia inmediatamente después.
- Un usuario `member` necesita un scope de compañía antes de poder crear cotizaciones; un owner/admin debe asignarlo.
- La columna legada `required_role` permanece en la base de datos aunque no tenga efecto.
