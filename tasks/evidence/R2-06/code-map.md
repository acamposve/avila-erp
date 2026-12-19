# R2-06 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Purchasing/Avila.Modules.Purchasing.Contracts/PurchasingContracts.cs` | Proveedores, órdenes, recepciones, devoluciones y DTOs |
| Modelo | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingDbContext.cs` | Siete tablas, constraints, FKs compuestas e índices |
| Módulo | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingModule.cs` | Aprobación, recepción, devolución, integración con inventario/impuestos, outbox y auditoría |
| Aritmética | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingMath.cs` | Escalas, cantidad base, costo base y redondeo |
| Exportación | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingExportContributor.cs` | Exportación de proveedores, órdenes, recepciones y devoluciones |
| Migración inicial | `src/Modules/Purchasing/Avila.Modules.Purchasing/Migrations/20261219111228_AddPurchasing.cs` | Tablas, RLS y triggers append-only |
| Migración de FKs | `src/Modules/Purchasing/Avila.Modules.Purchasing/Migrations/20261219111430_StrengthenPurchasingForeignKeys.cs` | FKs compuestas de líneas, proveedor y orden |
| Migración Platform | `src/Avila.Platform/Migrations/20261219111246_RegisterPurchasingRlsPolicies.cs` | Registro RLS de las siete tablas |
| Permisos | `src/Avila.Platform/Authorization/AuthorizationService.cs` | `purchasing.read` y `purchasing.manage` |
| Roles DB | `ops/postgres/roles.sql` | Uso del esquema, DML y grants append-only |
| API | `src/Avila.Api/Purchasing/PurchasingEndpoints.cs` | Endpoints de proveedores, órdenes, recepciones y devoluciones |
| Registro API | `src/Avila.Api/Program.cs` | Módulo, contribuyente de export y endpoints |
| Inventario | `src/Modules/Inventory/Avila.Modules.Inventory.Contracts/InventoryContracts.cs` | `GetItemAsync` para UoM base del artículo |
| Pruebas unitarias | `tests/Avila.UnitTests/PurchasingMathTests.cs` | Aritmética de compras |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/PurchasingTests.cs` | Flujo completo, lotes/UoM, rollback, hooks y export |
| Pruebas HTTP | `tests/Avila.ProductionTests/PurchasingHttpTests.cs` | Permisos, idempotencia y flujo de orden/recepción |
| Documentación | `docs/architecture/purchasing-engine.md` | Límites, flujo, hooks y decisiones abiertas |

## Contratos y límites

- Purchasing es dueño de proveedores, órdenes, recepciones y devoluciones.
- No accede a tablas de Inventario ni Billing; usa sus contratos.
- Las recepciones y devoluciones publicadas son inmutables; las correcciones se hacen con devoluciones compensatorias.
- La orden no se edita después de creada; aprobación y cantidades recibidas son transiciones separadas.

## Fuera de alcance

- Factura de compra y validación de tres vías.
- Compras de servicios, landed costs y diferencias cambiarias.
- CxP formal, pagos y retenciones (R2-07/R3).
- Reglas fiscales o retenciones legales específicas.
