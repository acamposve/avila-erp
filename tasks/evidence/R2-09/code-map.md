# R2-09 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Billing/Avila.Modules.Billing.Contracts/FiscalBillingContracts.cs` | Facturas, notas, consumos y comandos |
| Modelo | `src/Modules/Billing/Avila.Modules.Billing/BillingDbContext.cs` | Facturas, líneas, notas, consumos y FKs |
| Lógica | `src/Modules/Billing/Avila.Modules.Billing/FiscalBillingModule.cs` | Consumo de pedido, emisión, notas, idempotencia y outbox |
| Aritmética | `src/Modules/Billing/Avila.Modules.Billing/FiscalBillingMath.cs` | Crédito proporcional, residual y cantidades |
| Migración | `src/Modules/Billing/Avila.Modules.Billing/Migrations/20261219121556_AddFiscalBilling.cs` | Tablas, RLS y triggers de inmutabilidad |
| Registro Platform | `src/Avila.Platform/Migrations/20261219121608_RegisterFiscalBillingRlsPolicies.cs` | Registro RLS de las siete tablas nuevas |
| API | `src/Avila.Api/Billing/BillingFiscalEndpoints.cs` | Emisión, notas y consultas |
| Registro API | `src/Avila.Api/Program.cs` | Registro del módulo fiscal y endpoints |
| Permisos | `src/Avila.Platform/Authorization/AuthorizationService.cs` | `billing.invoice.manage`, `billing.invoice.read` |
| Roles DB | `ops/postgres/roles.sql` | Grants de las tablas fiscales |
| Export | `src/Modules/Billing/Avila.Modules.Billing/BillingExportContributor.cs` | Exportación de facturas, notas y consumos; versión de esquema 2 |
| Pruebas unitarias | `tests/Avila.UnitTests/FiscalBillingMathTests.cs` | Aritmética de crédito |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/FiscalBillingTests.cs` | Flujo, snapshot, notas, rollback, aislamiento y export |
| Pruebas HTTP | `tests/Avila.ProductionTests/FiscalBillingHttpTests.cs` | Autorización e idempotencia |
| Documentación | `docs/architecture/fiscal-billing-engine.md` | Límites, flujos y decisiones abiertas |

## Límites de módulo

- Billing consume `sales.order.confirmed` desde outbox y snapshots R2-05; no lee tablas Sales.
- Billing no mueve stock ni libera reservas; conserva referencias para el flujo de entrega.
- Billing no crea CxC ni asientos; emite eventos para R2-10 y R3.
- No hay adaptador de proveedor fiscal ni formatos legales no validados.
