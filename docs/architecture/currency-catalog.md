# Catálogo de monedas ISO 4217

**Fecha:** 2026-12-25
**Estado:** implementado
**Alcance:** validación de códigos de moneda en todo el monolito modular

## 1. Problema

La validación anterior solo comprobaba que el valor tuviera tres letras mayúsculas (`^[A-Z]{3}$`). Ese formato no demuestra que el código exista en ISO 4217: `ABC`, `XXX` o `XTS` pasaban la expresión regular. DEC-026 requiere una fuente de verdad centralizada y rechazar códigos inexistentes, sin introducir conversiones FX.

## 2. Fuente del catálogo

- **Estándar:** ISO 4217.
- **Artefacto de origen:** *List One — Currency, fund and precious metal codes*, publicado por SIX Group (agencia de mantenimiento de ISO 4217).
- **URL:** https://www.six-group.com/dam/download/financial-information/data-center/iso-currrency/lists/list-one.xml
- **Fecha de publicación usada:** `2026-09-17` (`Pblshd` del XML).
- **Alcance soportado:** todos los códigos de List One activos, **excepto** `XXX` (sin moneda) y `XTS` (código de pruebas). No representan una moneda operativa y no se aceptan para documentos, reglas ni umbrales.
- **Cantidad:** 176 códigos.

El catálogo se materializa en [`Iso4217CurrencyCodes.g.cs`](../../src/Avila.SharedKernel/Iso4217CurrencyCodes.g.cs) y se expone a todo el código mediante [`CurrencyCode`](../../src/Avila.SharedKernel/CurrencyCode.cs). No hay consulta de red en tiempo de ejecución.

## 3. Validación centralizada

`CurrencyCode.Normalize(currency, errorCode)`:

1. recorta espacios y convierte a mayúsculas invariantes;
2. comprueba pertenencia al catálogo;
3. devuelve el código canónico o lanza `DomainException` con el código de error del módulo llamador.

Los normalizadores de Ventas, Compras, Inventario, Facturación, CxC/CxP y Contabilidad delegan en esta clase, conservando sus códigos de error públicos (`SALES_CURRENCY_INVALID`, `PURCHASING_CURRENCY_INVALID`, `INVENTORY_CURRENCY_INVALID`, `TAX_CURRENCY_INVALID`, `RECEIVABLE_CURRENCY_INVALID`, `PAYABLE_CURRENCY_INVALID`, `LEDGER_CURRENCY_INVALID`). `ApprovalService` usa el catálogo con `APPROVAL_CURRENCY_INVALID`.

No se crea una tabla SQL de monedas en esta iteración. Las restricciones SQL existentes `currency ~ '^[A-Z]{3}$'` son defensa sintáctica y no se consideran la fuente de verdad ISO; la validación de pertenencia es responsabilidad de la capa de aplicación en todos los caminos de escritura. Una tabla de catálogo compartida (`shared.currencies`) sería una decisión de arquitectura posterior.

## 4. Sin conversión FX

El catálogo solo valida identidad de moneda. No contiene tasas, no consulta proveedores externos y no convierte importes. Los tipos `Rate` y `CurrencyPair` del kernel siguen siendo el único punto para tasas cuando un flujo las requiera; DEC-026 no las usa.

## 5. Mecanismo de actualización

El procedimiento es deliberado y versionado en el repositorio:

1. Descargar el XML vigente de la URL indicada y verificar el atributo `Pblshd`.
2. Extraer los valores `<Ccy>` únicos, excluir `XXX` y `XTS` y ordenarlos.
3. Regenerar `Iso4217CurrencyCodes.g.cs` con la nueva fecha y el mismo formato; actualizar esta página.
4. Ejecutar `dotnet test Avila.slnx --configuration Release`, en particular `CurrencyCodeTests`, antes de publicar el cambio.
5. Tratar la actualización como cambio de código normal: rama, PR, revisión y CI. No se actualiza desde la aplicación ni desde un job en tiempo de ejecución.

La lista permanece inmutable durante la vigencia del build. Un código nuevo puede añadirse de forma aditiva; retirar un código histórico exige evaluar datos persistidos y documentar el impacto en la misma actualización.

## 6. Pruebas

[`CurrencyCodeTests.cs`](../../tests/Avila.UnitTests/CurrencyCodeTests.cs) cubre códigos válidos (`VES`, `USD`, `EUR`, `VED`), normalización, códigos inexistentes (`ABC`, `ZZZ`), códigos no operativos (`XXX`, `XTS`) y metadatos de la fuente. Las pruebas de Ventas, Compras, Inventario, Facturación, CxC/CxP y Contabilidad verifican que sus normalizadores rechazan un código inexistente.

## 7. Referencias

- [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md)
- [Administración de reglas de aprobación](approval-rule-administration.md)
- [Seguridad](security.md)
