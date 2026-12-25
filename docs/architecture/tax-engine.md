# Motor de impuestos — modelo y límites

**Alcance:** R2-05 · **Estado:** Merged (R2-05); implementado, pendiente de verificación humana · **Validación externa:** pendiente

El motor es **configuración y aritmética determinista**, no una fuente de derecho tributario. No contiene alícuotas, tasas, exenciones ni fórmulas legales por defecto. Cualquier valor concreto debe publicarse como dato con fuente, vigencia y validación posterior. Mientras no exista validación especializada, el motor marca el resultado como `PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE`.

## 1. Reglas versionadas

Cada versión de regla en `billing.tax_rule_versions` contiene:

- `tax_type` y `tax_code`: identificadores de negocio aportados como datos.
- `category_code`: categoría de aplicación; vacío significa comodín.
- `rate`: fracción decimal con escala 6 (por ejemplo, `0.16` representa 16 %; es una convención técnica, no un valor legal).
- `is_exempt`: la regla exenta debe tener tasa 0.
- `effective_from` / `effective_to`: vigencia semiabierta `[from, to)`.
- `legal_source`: referencia a la fuente; obligatoria.
- `validation_status`: el alta solo puede nacer como `PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE`.
- `version_number`: incremental por tenant, tipo, código y categoría.

Las reglas son append-only. Publicar una nueva vigencia crea una versión nueva; no se actualiza ni se borra la anterior. El motor rechaza solapamientos de vigencia para la misma clave de regla.

## 2. Resolución y aplicación

1. La resolución usa la fecha/hora del documento (`tax_point`).
2. Si la línea declara una categoría con regla vigente, esa regla específica prevalece.
3. Si no existe regla específica, se usa la regla comodín de la misma pareja `tax_type`/`tax_code`.
4. Si no existe ninguna regla aplicable, se rechaza el cálculo; **no** se aplica una tasa por defecto.
5. Una línea puede seleccionar varias reglas de impuesto; cada componente se calcula y se conserva por separado.

Las categorías y los tipos de impuesto son datos. No se codifican listas legales de bienes, servicios, exenciones o sujetos.

## 3. Cálculo determinista

Conforme a [ADR-004](../decisions/ADR-004-money-and-rounding.md):

- cantidad: 6 decimales;
- tasa: 6 decimales;
- precio unitario, base, descuento, impuesto y total: 4 decimales;
- redondeo half-away-from-zero.

Base de línea:

```text
base = round(cantidad × precio_unitario, 4) − descuento_redondeado
```

Impuesto por componente:

```text
impuesto = exenta ? 0 : round(base × tasa, 4)
```

El total de impuestos suma los componentes redondeados. Los subtotales y totales del documento se conservan a 4 decimales. No hay recálculo retroactivo: un snapshot mantiene la versión de regla, tasa, base e impuesto usados.

## 4. Snapshots inmutables

`billing.tax_snapshots`, `tax_snapshot_lines` y `tax_snapshot_taxes` conservan el cálculo por documento:

- tipo e identificador del documento;
- moneda y `tax_point`;
- líneas, categoría, cantidad, precio, descuento y base;
- componentes con `rule_version_id`, versión, tasa, condición de exención, base gravable, impuesto, fuente y estado de validación;
- subtotal, impuesto total y total.

El snapshot es único por tenant, tipo de documento e identificador, y append-only. Los documentos posteriores deben referenciarlo; no deben recalcular con reglas nuevas.

## 5. Seguridad, idempotencia y eventos

- RLS forzada por tenant en reglas y snapshots; registro en `platform.rls_policy_registry`.
- Idempotencia para publicar reglas y crear snapshots; una repetición devuelve el mismo resultado.
- `avila_app` solo tiene `SELECT`/`INSERT` en tablas de impuestos.
- Outbox: `billing.tax_rule.published` y `billing.tax_snapshot.captured`.
- Auditoría de publicación de reglas y captura de snapshots.
- Permisos: `billing.tax.manage` para publicar reglas; `billing.tax.read` para consultar/calcular/capturar snapshots.

## 6. Límites explícitos

- No implementa IGTF, retenciones, libros, declaraciones, formatos, exenciones concretas ni reglas legales.
- No resuelve `DEC-002` (medio de emisión), `DEC-004`, `DEC-006`, `DEC-007` ni `DEC-021`.
- No convierte un snapshot en comprobante fiscal ni autoriza emisión real.
- No publica reglas globales de plataforma en esta etapa; las reglas son por tenant.
- La transición a `VERIFICADA` requiere un flujo de validación externa que todavía no existe. El alta actual siempre nace pendiente.

## 7. Relación con el resto del sistema

La base genérica de versiones fiscales de Platform sigue siendo el registro de inmutabilidad de reglas; este motor añade el modelo estructurado de impuestos, su cálculo y un snapshot de importes para que Billing/Compras lo consuman. La emisión fiscal local, la numeración y las notas de crédito se implementaron en R2-09/T-019; la emisión fiscal real sigue condicionada por DEC-002/DEC-007 y la validación externa.
