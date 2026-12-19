# R2-07 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos CxP | `src/Modules/Purchasing/Avila.Modules.Purchasing.Contracts/PayablesContracts.cs` | Open items, pagos, créditos, eventos y DTOs de antigüedad |
| Modelo CxP | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingDbContext.cs` | Cinco tablas, checks, FKs compuestas, índices y claves de fuente |
| Servicio CxP | `src/Modules/Purchasing/Avila.Modules.Purchasing/PayablesModule.cs` | Consumo de outbox, ajustes, pagos, créditos, aging y consultas |
| Aritmética | `src/Modules/Purchasing/Avila.Modules.Purchasing/PayablesMath.cs` | Escala, moneda, asignaciones, estado y buckets |
| Migración CxP | `src/Modules/Purchasing/Avila.Modules.Purchasing/Migrations/20261219113642_AddPayables.cs` | Tablas, RLS, grants SQL y triggers append-only |
| Registro Platform | `src/Avila.Platform/Migrations/20261219113658_RegisterPayablesRlsPolicies.cs` | Alta de las cinco tablas en el registro RLS |
| API | `src/Avila.Api/Purchasing/PayablesEndpoints.cs` | Ajustes, pagos, créditos, consumo de eventos, open/aging |
| Registro API | `src/Avila.Api/Program.cs` | Registro de `IPayablesModule` y endpoints |
| Export | `src/Modules/Purchasing/Avila.Modules.Purchasing/PurchasingExportContributor.cs` | Exportación de las entidades CxP; versión de esquema 2 |
| Permisos/roles | `ops/postgres/roles.sql` | Grants de tablas CxP |
| Pruebas unitarias | `tests/Avila.UnitTests/PayablesMathTests.cs` | Invariantes de pago y antigüedad |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/PayablesTests.cs` | Consumo R2-06, pagos, créditos, sobrepago, aging y aislamiento |
| Pruebas HTTP | `tests/Avila.ProductionTests/PayablesHttpTests.cs` | Autorización, idempotencia y replay |
| Documentación | `docs/architecture/payables-engine.md` | Límites, flujos y decisiones abiertas |

## Límites de módulo

- CxP pertenece al módulo Purchasing, como indica el plan R2.
- Consume eventos de outbox del productor R2-06; no llama ni lee tablas de Inventario o Billing.
- Los eventos de CxP quedan en outbox para Ledger/R3; no se crean asientos contables.

## Fuera de alcance

- Caja, bancos, conciliación, arqueo, anticipos y remanentes.
- Factura de compra y tres vías.
- FX, retenciones, pagos automáticos y conciliación bancaria.
