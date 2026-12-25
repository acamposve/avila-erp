# R2-11 — Code map

| Artefacto | Ruta | Propósito |
|---|---|---|
| Contratos | `src/Modules/Ledger/Avila.Modules.Ledger.Contracts/LedgerContracts.cs` | Configuración, cuentas, períodos, asientos, reversión y balanza |
| Modelo | `src/Modules/Ledger/Avila.Modules.Ledger/LedgerDbContext.cs` | Cinco tablas contables, checks, FKs e índices |
| Lógica | `src/Modules/Ledger/Avila.Modules.Ledger/LedgerModule.cs` | Reglas de cuentas, períodos, posting, reversión y balanza |
| Aritmética | `src/Modules/Ledger/Avila.Modules.Ledger/LedgerMath.cs` | Lados, redondeo, moneda y partida doble |
| Migración | `src/Modules/Ledger/Avila.Modules.Ledger/Migrations/20261224153129_AddLedgerCore.cs` | Tablas, RLS, triggers de inmutabilidad/balance/período |
| Registro Platform | `src/Avila.Platform/Migrations/20261224153215_RegisterLedgerRlsPolicies.cs` | Registro RLS de las cinco tablas |
| API | `src/Avila.Api/Accounting/LedgerEndpoints.cs` | Configuración, cuentas, períodos, asientos, reversión y balanza |
| Registro API | `src/Avila.Api/Program.cs` | Registro del módulo y endpoints |
| Permisos | `src/Avila.Platform/Authorization/AuthorizationService.cs` | `accounting.read`, `accounting.manage`, `accounting.period.reopen` |
| Roles DB | `ops/postgres/roles.sql` | Grants de tablas contables |
| Export | `src/Modules/Ledger/Avila.Modules.Ledger/LedgerExportContributor.cs` | Exportación de plan, períodos, asientos y líneas |
| Pruebas unitarias | `tests/Avila.UnitTests/LedgerMathTests.cs` | Invariantes de asientos |
| Pruebas PostgreSQL | `tests/Avila.ProductionTests/LedgerTests.cs` | Posting, reversión, cierre/reapertura, cross-tenant y SQL directo |
| Pruebas HTTP | `tests/Avila.ProductionTests/LedgerHttpTests.cs` | Autorización e idempotencia |

## Límites de módulo

- Ledger posee únicamente el plan de cuentas, períodos, asientos y balanza.
- No lee tablas operativas ni consume outbox en R2-11; R2-12 añadirá reglas de posting e integración.
- No crea documentos comerciales ni contabiliza eventos todavía.
