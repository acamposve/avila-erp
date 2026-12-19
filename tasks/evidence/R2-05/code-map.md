# R2-05 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Billing/Avila.Modules.Billing.Contracts/TaxContracts.cs` | Reglas, cálculo, snapshots y verificación pendiente |
| Modelo | `src/Modules/Billing/Avila.Modules.Billing/TaxModels.cs` | Reglas versionadas, snapshots, líneas y componentes de impuesto |
| Contexto | `src/Modules/Billing/Avila.Modules.Billing/BillingDbContext.cs` | DbSets, constraints, FKs, índices y checks |
| Motor | `src/Modules/Billing/Avila.Modules.Billing/TaxEngineService.cs` | Publicación, vigencia, cálculo, snapshots, outbox, auditoría e idempotencia |
| Aritmética | `src/Modules/Billing/Avila.Modules.Billing/TaxCalculationMath.cs` | Escalas, redondeo, base y monto de impuesto |
| Módulo | `src/Modules/Billing/Avila.Modules.Billing/BillingModule.cs` | Expone el motor por `IBillingModule` |
| Exportación | `src/Modules/Billing/Avila.Modules.Billing/BillingExportContributor.cs` | Exporta borradores, reglas y snapshots |
| Migración Billing | `src/Modules/Billing/Avila.Modules.Billing/Migrations/20261219105833_AddTaxEngine.cs` | Tablas, RLS y triggers append-only |
| Migración Platform | `src/Avila.Platform/Migrations/20261219105845_RegisterBillingTaxRlsPolicies.cs` | Registro RLS de las tablas de impuestos |
| Permisos | `src/Avila.Platform/Authorization/AuthorizationService.cs` | `billing.tax.read` y `billing.tax.manage` |
| Roles DB | `ops/postgres/roles.sql` | Grants SELECT/INSERT de solo apéndice |
| API | `src/Avila.Api/Billing/BillingTaxEndpoints.cs` | Publicar, resolver, calcular, capturar y consultar snapshots |
| Registro API | `src/Avila.Api/Program.cs` | Mapeo de endpoints y contribuyente de exportación |
| Documentación | `docs/architecture/tax-engine.md` | Modelo, reglas, límites y decisiones abiertas |
| Pruebas unitarias | `tests/Avila.UnitTests/TaxCalculationTests.cs` | Aritmética y validación |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/TaxEngineTests.cs` | Vigencia, snapshot, aislamiento, inmutabilidad y export |
| Pruebas HTTP | `tests/Avila.ProductionTests/TaxEngineHttpTests.cs` | Autorización e idempotencia de endpoints |

## Contratos y límites

- Billing es dueño de reglas, cálculo y snapshots de impuestos.
- Las reglas no se editan: se publican versiones con nueva vigencia.
- Los documentos posteriores consumen snapshots; no recalculan con reglas nuevas.
- No hay tasas, fórmulas, retenciones ni formatos legales codificados en el motor.
- La emisión fiscal y la integración con el borrador de factura quedan para R2-09/T-019.

## Fuera de alcance

- IGTF, retenciones, libros, declaraciones y formatos ante SENIAT.
- Resolución de DEC-002/004/006/007/021.
- Reglas globales de plataforma.
- Flujo de validación externa para pasar a `VERIFICADA`.
