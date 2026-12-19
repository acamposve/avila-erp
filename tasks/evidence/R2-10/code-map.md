# R2-10 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Billing/Avila.Modules.Billing.Contracts/ReceivablesContracts.cs` | Partidas, cobros, créditos, antigüedad y contrato de exposición |
| Modelo | `src/Modules/Billing/Avila.Modules.Billing/BillingDbContext.cs` | Cinco tablas AR, checks, FKs compuestas e índices |
| Lógica | `src/Modules/Billing/Avila.Modules.Billing/ReceivablesModule.cs` | Consumo de eventos, cobros, créditos, antigüedad y saldo abierto |
| Aritmética | `src/Modules/Billing/Avila.Modules.Billing/ReceivablesMath.cs` | Escala, moneda, asignaciones, estado y buckets |
| Migración | `src/Modules/Billing/Avila.Modules.Billing/Migrations/20261219123125_AddReceivables.cs` | Tablas, RLS y triggers append-only |
| Registro Platform | `src/Avila.Platform/Migrations/20261219123143_RegisterReceivablesRlsPolicies.cs` | Registro RLS de las cinco tablas |
| API | `src/Avila.Api/Billing/BillingReceivablesEndpoints.cs` | Consumo de eventos, cobros, créditos, antigüedad y saldo |
| Registro API | `src/Avila.Api/Program.cs` | Registro de `IReceivablesModule` y endpoints |
| Permisos | `src/Avila.Platform/Authorization/AuthorizationService.cs` | `billing.receivables.manage`, `billing.receivables.read` |
| Roles DB | `ops/postgres/roles.sql` | Grants de tablas AR |
| Export | `src/Modules/Billing/Avila.Modules.Billing/BillingExportContributor.cs` | Exportación de AR y cobros; versión de esquema 3 |
| Pruebas unitarias | `tests/Avila.UnitTests/ReceivablesMathTests.cs` | Invariantes de cobro y aging |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/ReceivablesTests.cs` | Eventos, cobros, créditos, aging, sobrepago, aislamiento y export |
| Pruebas HTTP | `tests/Avila.ProductionTests/ReceivablesHttpTests.cs` | Autorización, idempotencia y replay |
| Documentación | `docs/architecture/receivables-engine.md` | Límites, flujos y frontera con Sales |

## Límites de módulo

- Receivables vive en Billing y consume eventos R2-09; no recalcula ni modifica facturas/notas.
- No toca stock, caja, banco ni contabilidad.
- Sales conserva su límite por pedidos confirmados; R2-10 solo expone el contrato de saldo y pedidos facturados.
