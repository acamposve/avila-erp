# R2-08 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos R2 | `src/Modules/Sales/Avila.Modules.Sales.Contracts/SalesR2Contracts.cs` | Cotizaciones, pedidos, crédito, DTOs e interfaz de operaciones |
| Modelo | `src/Modules/Sales/Avila.Modules.Sales/SalesDbContext.cs` | Cotizaciones/pedidos extendidos, perfiles de crédito, reservas de pedido |
| Lógica | `src/Modules/Sales/Avila.Modules.Sales/SalesOperationsModule.cs` | Cálculo tributario, snapshots, reservas, cancelación y crédito concurrente |
| Aritmética | `src/Modules/Sales/Avila.Modules.Sales/SalesMath.cs` | Cantidades, precios, descuentos y límite de crédito |
| Migración | `src/Modules/Sales/Avila.Modules.Sales/Migrations/20261219115044_AddSalesReservationsAndCredit.cs` | Columnas, tablas, RLS y triggers de inmutabilidad |
| Registro Platform | `src/Avila.Platform/Migrations/20261219115057_RegisterSalesReservationRlsPolicies.cs` | Registro RLS de las tablas nuevas |
| API | `src/Avila.Api/Sales/SalesEndpoints.cs` | Cotizaciones, confirmación, cancelación y límite de crédito |
| Registro API | `src/Avila.Api/Program.cs` | Módulo R2, contributor y endpoints |
| Permisos | `src/Avila.Platform/Authorization/AuthorizationService.cs` | `sales.order.manage`, `sales.credit.manage` |
| Roles DB | `ops/postgres/roles.sql` | Grants de nuevas tablas |
| Export | `src/Modules/Sales/Avila.Modules.Sales/SalesExportContributor.cs` | Exportación de ventas, pedidos y reservas |
| Pruebas unitarias | `tests/Avila.UnitTests/SalesMathTests.cs` | Aritmética de ventas y crédito |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/SalesReservationsTests.cs` | Flujo, impuestos, reservas, concurrencia, rollback y aislamiento |
| Pruebas HTTP | `tests/Avila.ProductionTests/SalesR2HttpTests.cs` | Autorización e idempotencia |
| Documentación | `docs/architecture/sales-engine.md` | Límites, flujo, crédito y decisiones abiertas |

## Límites de módulo

- Sales posee cotizaciones, pedidos, reservas lógicas y perfiles de crédito.
- Invoca Inventory y Billing únicamente mediante contratos; no accede a sus tablas ni DbContext.
- Los pedidos confirmados son la fuente de downstream Billing/CxC vía eventos y snapshot fiscal.
- La salida física y la factura fiscal no se implementan en este hito.
