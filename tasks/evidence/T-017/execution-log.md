# T-017 — Execution log

- **Fecha:** 2026-12-25
- **Responsable:** agente IA (lead) a solicitud del propietario del proyecto
- **Rama:** `feature/t-017-sales`
- **Commits:** `2b89901` (implementación), `ef8a8dd` (documentación), `d6ee1b9` (pruebas de auditoría)
- **PR:** [#48](https://github.com/acamposve/avila-erp/pull/48)
- **Entorno:** .NET SDK 10.0.115; PostgreSQL 18 vía Testcontainers; configuración Release
- **Estado:** `in-progress` (rebanada de precios/descuentos implementada; T-017 parcial; sin verificación humana)

## Comandos ejecutados

| # | Comando | Resultado | Evidencia |
|---|---|---|---|
| 1 | `dotnet build Avila.slnx --configuration Release --no-restore -v quiet` | Build succeeded; 0 warnings; 0 errors | `raw/build.txt` |
| 2 | `dotnet test Avila.slnx --configuration Release --no-build --logger "console;verbosity=minimal"` | 18 unit + 19 integration + 139 production = 176 passed; 0 failed | `raw/test-output.txt` |
| 3 | `git diff --check` | Exit 0; sin espacios/errores de diff | — |
| 4 | `dotnet ef migrations add AddPriceListsAndDiscountApproval ...` | Migración Sales generada | `20261225124604_AddPriceListsAndDiscountApproval.cs` |
| 5 | `dotnet ef migrations add RegisterSalesPricingRlsPolicies ...` | Migración Platform generada | `20261225124644_RegisterSalesPricingRlsPolicies.cs` |
| 6 | Suite de integración/producción sobre PostgreSQL 18 limpio | Las migraciones de Sales y Platform se aplicaron y las pruebas de RLS/tenancy pasaron | `raw/test-output.txt` |

## Resultado

- Se implementaron listas de precios con vigencia, listas base por compañía/moneda, ítems por artículo y asignación de una lista por cliente/compañía/moneda.
- La cotización resuelve el precio en servidor con el orden: lista del cliente vigente -> lista base vigente -> precio del artículo. El contrato R2 ya no acepta un precio unitario enviado por el cliente.
- Los descuentos que alcanzan el umbral configurado generan una solicitud de aprobación cuando el actor no tiene `administration.approval.manage`; la confirmación del pedido se bloquea hasta que la solicitud esté aprobada. La cotización expone el id y estado de la solicitud.
- Se añadieron permisos, idempotencia, auditoría, RLS forzada, registro de políticas, grants y exportación de los nuevos datos.
- La suite completa en Release quedó verde.

## Bloqueos y pendientes

- **T-017 sigue parcial:** entregas, comisiones, devoluciones comerciales, precios por canal/segmento, descuentos porcentuales/globales y la integración del crédito con CxC siguen pendientes.
- **O-09:** la asignación pública de scopes de compañía para el rol `member` no tiene endpoint; el flujo de vendedor se valida con `AuthorizationService.AssignScopeAsync` y requiere definición de producto/Administration.
- No se declara la tarea `verified`: falta revisión y aprobación humana.
