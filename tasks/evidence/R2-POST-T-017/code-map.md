# R2-POST-T-017 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Revisión | `docs/architecture/t-017-post-review.md` | Hallazgos, propuesta DEC-026 y decisiones pendientes |
| Servicio de scopes | `src/Avila.Platform/Authorization/AccessScopeAdministrationService.cs` | Asignar/consultar scopes de compañía con permisos, idempotencia y auditoría |
| Endpoints Administration | `src/Avila.Api/Administration/AdministrationEndpoints.cs` | Rutas `/api/v1/administration/users/{userId}/company-scopes` |
| Autorización | `src/Avila.Platform/Authorization/AuthorizationService.cs` | Permisos y scopes; se retiró `AssignScopeAsync` para no dejar una ruta no auditada |
| Aprobaciones | `src/Avila.Platform/Approvals/ApprovalService.cs` | Configuración de reglas sin `RequiredRole`; autorización por permiso |
| Modelo legado | `src/Avila.Platform/Persistence/PlatformDbContext.cs` | Columna `required_role` conservada y documentada como legada |
| Ventas | `src/Modules/Sales/Avila.Modules.Sales/SalesOperationsModule.cs`, `SalesContracts`/`SalesR2Contracts` | Política de descuento sin rol; flujo de aprobación conservado |
| Endpoint Sales | `src/Avila.Api/Sales/SalesEndpoints.cs` | Política de descuento solo con umbral |
| Pruebas HTTP review | `tests/Avila.ProductionTests/AccessScopeAdministrationTests.cs` | Asignación, consulta, idempotencia, permisos, membresía y aislamiento |
| Pruebas de ventas | `tests/Avila.ProductionTests/SalesPricingTests.cs`, `SalesR2HttpTests.cs` | Rechazo, flujo de vendedor con scope, política sin RequiredRole |
| Pruebas unitarias | `tests/Avila.UnitTests/AuthorizationPermissionTests.cs` | Plantillas de permisos owner/admin/member |
| Decisiones | `docs/decisions/README.md` | `DEC-026` propuesta para umbrales por moneda |
| Revisión documental | `docs/documentation-review.md` | O-09 cubierto; O-10/O-11 abiertos |
| Tarea | `tasks/T-017-sales.md` | Estado parcial actualizado; T-017 no se declara verified |

## Límites

- La operación de scopes pertenece a Administration; el almacenamiento de `platform.access_scopes` sigue siendo de Platform.
- La compañía se valida con `IAdministrationModule.GetCompanyAsync`; la membresía con `IdentityService.GetMembershipsAsync`.
- No se creó una segunda política de permisos para aprobaciones: la autoridad es `administration.approval.manage`.
- No se agregó una migración para `required_role` ni para scopes porque no hay cambios de modelo; la eliminación de la columna legada requiere autorización.

## Fuera de alcance

- Implementación de `DEC-026`, segmentación por compañía, conversión FX, reglas aprobadas por moneda.
- Migración destructiva de `required_role`.
- Entregas, comisiones, devoluciones, canal/segmento, descuentos porcentuales/globales y wiring de crédito con CxC.
