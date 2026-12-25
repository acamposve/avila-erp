# R2-12 — Integración contable y FX: diagnóstico, alcance y propuesta de plan

**Estado:** propuesta de preparación documental. No autoriza implementación, no modifica [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) ni el [plan R2 aprobado](r2-execution-plan.md) y no marca decisiones como aprobadas.
**Fecha:** 2026-12-25
**Base:** `e47019c` (R2-11 merged; PR #44)
**Ámbito:** R2-12, frontera R2/R3, incorporación de T-020/T-021 y decisiones requeridas.

> **Trazabilidad:** este documento es una propuesta de arquitectura y planificación. No crea ni renumera `RF`, `AC`, `US`, `EP`, `RSK` ni `ADR` vigentes. Los criterios de aceptación propuestos usan el prefijo `R2-12-AC-NN` para distinguirlos del catálogo oficial. Cualquier incorporación al catálogo de requisitos o a un release debe aprobarse por separado.

## 1. Resumen ejecutivo

1. **R2-11 está merged** (PR #44). El repositorio ya tiene plan de cuentas, períodos, asientos manuales balanceados, reversión y balanza. No tiene reglas de posting, posting automático, consumo de outbox ni FX.
2. **R2-12 no tiene criterios de aceptación propios.** El plan R2 solo lo identifica como «integration/FX»; hereda convenciones generales y guardrails de FX, y mezcla requisitos de R2 con requisitos de R3.
3. **Existe una contradicción formal** entre [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) (posting crítico síncrono en la misma transacción, outbox solo post-commit) y [R2 Execution Plan](r2-execution-plan.md) §1/§3/§4.1 (efectos entre módulos solo por outbox, Ledger como consumidor de eventos). No puede resolverse unilateralmente.
4. **La solución propuesta es separar R2-12 en dos partes:**
   - **R2-12A (R2):** captura de moneda, tasa, fuente, fecha y valor en moneda funcional en documentos existentes. Cubre parte de `FAC-006`/`AC-FAC-02` y `COM-006`/`AC-COM-03`; no contabiliza.
   - **R2-12B (preparación R3):** reglas de posting, posting automático y diferencias cambiarias realizadas. No es criterio de salida de R2 ni cierra `CON-006`, `AC-CON-04`, `TES-010` o `AC-TES-05`.
5. **R2 no puede cerrarse con el plan actual.** Faltan hitos para T-020 (caja, arqueo y cierre) y T-021 (importación y reportes), y siguen pendientes la validación fiscal, el onboarding/manual y `DEC-002`/`DEC-006`. Se propone incorporar **R2-14 (T-020 residual)** y **R2-15 (T-021)** antes de R2-13, sin declarar R2 terminado.
6. **No debe iniciarse R2-12B** hasta aprobar ADR-014 + ADR-015 y, para el posting de FX, DEC-022. R2-12A no depende de ADR-014/ADR-015, pero **no está autorizado por el mero hecho de resolver DEC-024**: requiere autorización explícita del propietario del alcance R2-12A (recomendado: aprobar DEC-023 o registrar la autorización del corte). El siguiente desarrollo recomendado para acercarse a G2 es la brecha de caja/tesorería (T-020), previa decisión de frontera de módulo.

## 2. Línea base verificada

| Hecho | Evidencia | Consecuencia para R2-12 |
|---|---|---|
| R2-11 merged con ledger manual | [PR #44](https://github.com/acamposve/avila-erp/pull/44), [ledger-core.md](ledger-core.md), [verification](../../tasks/evidence/R2-11/verification.md) | Existen cuentas, períodos, asientos, reversión y balanza; no hay posting automático ni FX. |
| R2-11: 171/171 pruebas | [execution-log](../../tasks/evidence/R2-11/execution-log.md) | La base manual está cubierta; los huecos de R2-12 son explícitos. |
| CxC y CxP existen sin caja | [receivables-engine.md](receivables-engine.md), [payables-engine.md](payables-engine.md) | Los cobros/pagos son partidas y aplicaciones, no movimientos de caja/banco. |
| No hay módulo de Tesorería | `src/Modules/` (solo Administration, Inventory, Purchasing, Sales, Billing, Ledger) | T-020 necesita una decisión de dueño/frontera antes de implementarse. |
| AR/AP no convierten moneda | [receivables-engine.md](receivables-engine.md) §3, [payables-engine.md](payables-engine.md) §4 | Un pago/cobro en moneda distinta se rechaza; no hay tasas de documento/liquidación. |
| Compras y facturación no guardan tasa/fuente/vigencia | [purchasing-engine.md](purchasing-engine.md), [fiscal-billing-engine.md](fiscal-billing-engine.md) | `COM-006`/`AC-COM-03` y `FAC-006` están incompletos. |
| Factura de compra, tres vías, entrega/COGS y comisiones siguen pendientes | [T-016](../../tasks/T-016-purchasing.md), [T-017](../../tasks/T-017-sales.md), [T-020](../../tasks/T-020-treasury.md) | Varios eventos consumidos por el catálogo R2-12 no existen todavía. |
| Outbox se consume por comandos/API idempotentes; no hay worker | [R2-07 execution-log](../../tasks/evidence/R2-07/execution-log.md), [R2-10 execution-log](../../tasks/evidence/R2-10/execution-log.md) | Un Ledger que consuma outbox sería eventual y manual; no garantiza el posting atómico de ADR-009. |

## 3. Criterios de aceptación: qué existe y qué falta

### 3.1 Criterios existentes

| Fuente | Criterio existente | Aplicación a R2-12 |
|---|---|---|
| [R2 Execution Plan](r2-execution-plan.md) §2 | Convenciones obligatorias por PR: tenant/RLS, precisión ADR-010, snapshots inmutables, exportación, concurrencia, write guard, auditoría e idempotencia, valores fiscales solo como datos | Transversal a R2-12 |
| [R2 Execution Plan](r2-execution-plan.md) §4.1 | Guardrail: documento y liquidación conservan tasas; se emite `fx.realized`; Ledger lo consume; no se recalcula el histórico | R2-12B; la política contable sigue pendiente |
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §2.5–2.6 | Posting crítico como evento de dominio síncrono; handler antes del commit; `posting_key` único; 23505 no duplica; outbox no es posting | R2-12B; contradice el plan R2 |
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §2.10 | Modelo técnico de diferencia realizada: tasa del documento frente a tasa de liquidación, diferencia como línea de balanceo, sin reescribir el histórico | R2-12B; la política `D-14` no está validada |
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §5 | Pruebas T-05 (un asiento por factura), T-06 (fallo revierte), T-12 (cutover), T-14 (desbalance), T-15 (duplicado/outbox), T-19 (cierre/posting), T-20 (FX) | R2-12B y R3 |
| [ADR-008](../decisions/ADR-008-concurrency-by-aggregate.md) | Bloqueo pesimista por agregado; cierre `FOR UPDATE`; postings `FOR SHARE`; prueba T-19 | R2-12B |
| [ADR-010](../decisions/ADR-010-monetary-precision.md) | `base_currency`, `transaction_currency`, `exchange_rate`, `rate_source`, `rate_effective_at`; redondeo mitad-alejada-de-cero; historial no se recalcula | R2-12A y R2-12B |
| [ADR-005](../decisions/ADR-005-transactional-outbox.md), [ADR-006](../decisions/ADR-006-document-numbering.md), [ADR-007](../decisions/ADR-007-transaction-and-tenant-context.md) | Outbox, numeración, UoW y tenancy | Transversal |
| [FAC-006](../requirements/functional-requirements.md) / `AC-FAC-02` | Registrar moneda, tasa, fuente y vigencia del comprobante | R2; el AC asignado no verifica tasa/fuente/vigencia (ver F-29) |
| [COM-006](../requirements/functional-requirements.md) / `AC-COM-03` | Compra en divisas: moneda, tasa, fuente, fecha y costo funcional trazable | R2; no cumplido hoy |
| `CON-006` / `AC-CON-04` | Asientos automáticos por reglas, con auxiliar y centro de costo | R3; no puede declararse en R2-12B |
| `CON-007` / `CON-008` / `CON-012` | Auxiliares por tercero, centros de costo y conciliación subledger-GL | R3; fuera de R2-12 |
| `TES-010` / `AC-TES-05` | Multimoneda, diferencias cambiarias y revaluación reflejadas en contabilidad | R3; validación contable pendiente |
| [R2-11 evidence](../../tasks/evidence/R2-11/verification.md) | Base manual de ledger, sin posting automático/FX; pruebas de inmutabilidad, RLS, reversión y balanza | Punto de partida de R2-12 |
| [R2 Execution Plan](r2-execution-plan.md) §7 | R2-12 no tiene tarea equivalente en `T-014…T-022`; se relaciona con T-023/T-024 (R3) | Confirma que es un puente, no alcance comercial R2 |

### 3.2 Criterios incompletos

| Elemento | Qué existe | Qué falta |
|---|---|---|
| Hito R2-12 | Nombre en el plan y fila de mapeo | Criterios verificables, pruebas, evidencia y separación R2/R3 |
| Guardrail FX | Tasas de documento y liquidación, `fx.realized` | Fórmula operativa, pagos parciales, fuente/fecha de tasa, redondeo por línea, cuentas de ganancia/pérdida, política de revaluación y aprobación contable |
| Reglas de posting | Mención en el plan y en `CON-006` | Modelo de datos, vigencia/versionado, selección de regla, cuentas por rol, ausencia de fallback y códigos de error |
| `accounting_enabled` | Flag en `accounting.company_settings` (R2-11) | Semántica de activación y relación con el cutover aprobado (`D-18`, T-025); no puede asumirse que el flag equivale a activación productiva |
| Catálogo de eventos | Lista en el plan R2 | Contratos y payloads versionados; varios eventos no existen (`treasury.payment.posted`, `fx.realized`, `purchasing.invoice.posted`); el flujo de entrega/COGS está ausente |
| Evento de factura | Incluye totales, snapshot y moneda | Desglose de impuestos por componente/regla en el payload; puede consultarse el snapshot por contrato, pero debe formalizarse |
| Ledger R2-11 | `source_type`, `source_id`, `posting_key`, `entry_type` | `source_version` y tipos de asiento automáticos; reglas de posting; concurrencia cierre/posting no probada en producción |
| `FAC-006` / `AC-FAC-02` | Requisito de tasa y AC de cálculo de impuestos | El AC no ejercita moneda, tasa, fuente y vigencia |
| Concurrencia | ADR-008 y T-19 genéricos | Criterio específico de R2-12 para posting duplicado, cierre concurrente y reversión |

### 3.3 Criterios inexistentes

- Decisión aprobada que resuelva el conflicto ADR-009 ↔ plan R2.
- Criterios de aceptación y paquete de evidencia propios de R2-12.
- Registro de la política contable de FX (`D-14`) como decisión formal.
- Autoridad única de la moneda funcional por empresa.
- Dueño/frontera de módulo para caja y tesorería (T-020).
- Inventario de eventos reales y contratos de origen para el posting automático.
- Criterios de cierre G2 que incorporen T-020/T-021, onboarding/manual y validación externa.
- Estrategia de pruebas y evidencia de R2-12 ligada a pruebas T-05/T-06/T-15/T-19/T-20.

## 4. Conflicto arquitectónico ADR-009 ↔ R2 Execution Plan

### 4.1 Decisiones y reglas enfrentadas

| Documento | Regla establecida |
|---|---|
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §2.1 | «La contabilización crítica no va por outbox. Cuando una empresa tiene contabilidad activa, el asiento se crea en la misma transacción que el documento que lo origina. Si el asiento falla, el documento no se confirma.» |
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §2.1 | «El outbox es para efectos posteriores al commit» (PDF, correo, webhooks, proyecciones, autorización del proveedor fiscal). |
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §2.2 | Con `accounting_enabled = true` no existe un estado «emitido sin asiento»; si el posting falla, se revierte la transacción. Con `false`, el documento se confirma con `not_applicable`. |
| [ADR-009](../decisions/ADR-009-accounting-and-cutover.md) §2.5 | El handler de Contabilidad es suscriptor síncrono del evento de dominio; no consume el outbox. El consumidor de integración es idempotente por `event_id`. |
| [R2 Execution Plan](r2-execution-plan.md) §1 | «Cross-module effects use the transactional outbox only.» |
| [R2 Execution Plan](r2-execution-plan.md) §3 | `billing.invoice.issued` y `billing.credit_note.issued` tienen a Ledger entre sus consumidores; también `treasury.payment.posted`, `fx.realized`, `purchasing.invoice.posted` e `inventory.issue.posted`. |
| [R2 Execution Plan](r2-execution-plan.md) §4.1 | «Settlement emits `fx.realized` with both rates and the computed difference; the Ledger consumes it.» |
| [R2 Execution Plan](r2-execution-plan.md) §6 | ADR-009 requiere validación contable externa antes del posting productivo. |

**Lectura de gobierno:** el plan R2 fue aprobado después de ADR-009, pero declara los ADR congelados y no contiene una cláusula de sustitución. Por tanto, no hay una aprobación explícita de posting por outbox. Según [AGENTS.md](../../AGENTS.md) §11, la contradicción debe escalarse y no resolverse unilateralmente.

### 4.2 Consecuencias de las alternativas

| Dimensión | Ruta síncrona (ADR-009) | Ruta outbox (plan R2) |
|---|---|---|
| Atomicidad | Documento/snapshot/número/AR/AP/asiento en una transacción; fallo revierte todo | Documento confirmado antes del asiento; fallo del consumidor deja documento sin asiento |
| Semántica de fallo | La operación no se confirma si el posting falla | La operación responde OK; el posting se reintenta fuera de la transacción |
| Duplicados | `posting_key` único y dominio; reintento devuelve asiento existente | Requiere consumo idempotente adicional; mayor ventana de doble posting |
| Cierre | El cierre incluye todo asiento confirmado; no hay documentos emitidos sin asiento | Puede haber documentos emitidos sin asiento al cierre; requiere conciliación |
| Acoplamiento | Requiere un mecanismo en proceso (dispatcher/orquestador) y contrato de posting | Mantiene a Ledger como consumidor desacoplado; menor acoplamiento |
| Infraestructura actual | No existe dispatcher de eventos de dominio en proceso; requiere diseño/aprobación | Coincide con el patrón actual de consumo explícito de outbox, pero no hay worker |
| Cumplimiento | Alineado con el guardrail de ADR-009 y T-05/T-06/T-15/T-19; `AC-CON-04` requiere además auxiliares y centros de costo (R3) | No cumple el guardrail de ADR-009 mientras `accounting_enabled = true` |
| Riesgo principal | Transacción más pesada y bloqueo de la operación por fallo contable | Pérdida de integridad contable, libros incompletos y cierre bloqueado |

### 4.3 Recomendación

1. **Mantener ADR-009 como decisión vigente.** El posting automático de una empresa con contabilidad activa debe ser síncrono y revertir la operación de origen si falla.
2. **No implementar el posting crítico como consumidor del outbox.** El outbox sigue siendo válido para AR/AP idempotentes, notificaciones, proveedor fiscal, PDF, webhooks, reportes y proyecciones; no para crear el asiento obligatorio.
3. **Formalizar la aclaración en las propuestas ADR-014 y ADR-015** (pendientes de aprobación) y, si se aprueban, corregir §1/§3 del plan R2 en un PR separado. Este documento no modifica el plan.
4. **Definir el mecanismo en proceso sin violar la dirección de dependencias.** La arquitectura establece que ningún módulo de negocio referencia a Contabilidad; el handler debe invocarse mediante el mecanismo de composición y participación transaccional de ADR-015, no mediante una llamada directa de Billing o Purchasing a `Avila.Modules.Ledger`.
5. **No activar contabilidad productiva con el flag `accounting_enabled`.** La activación requiere el cutover aprobado de T-025 (`D-18`), pendiente de validación contable.
6. **No codificar cuentas, tasas ni políticas.** El posting usa reglas configuradas por empresa y datos validados; la ausencia de regla debe fallar, nunca aplicar un valor por defecto.

Si el propietario decidiera, en cambio, sustituir ADR-009 por otra decisión que acepte posting eventual vía outbox, deberá aprobarse un ADR que reemplace expresamente ADR-009 y revisar `AC-CON-04`, T-05/T-06/T-15/T-19 y los criterios de cierre. Esta propuesta **no recomienda** esa alternativa.

## 5. Alcance R2 frente a R3

| Necesidad | Requisito / AC | Release normativo | Estado actual | Tratamiento propuesto en R2-12 |
|---|---|---|---|---|
| Captura de moneda, tasa, fuente y vigencia en comprobantes | `FAC-006` / `AC-FAC-02` | R2 | Solo moneda; sin tasa/fuente/vigencia | R2-12A (R2) |
| Compra en divisas con tasa, fuente, fecha y costo funcional | `COM-006` / `AC-COM-03` | R2 | Solo moneda; sin factura de compra | R2-12A (R2), parcial hasta T-016 |
| Asientos automáticos por reglas | `CON-006` / `AC-CON-04` | R3 | Ledger manual solamente | R2-12B como preparación R3; no reclamar el AC |
| Auxiliares por tercero y centros de costo | `CON-007`, `CON-008` | R3 | No existen en R2-11 | Fuera de R2-12; T-024/T-025 |
| Diferencias cambiarias y revaluación | `TES-010` / `AC-TES-05` | R3 | Se rechaza moneda distinta; sin tasas de liquidación | R2-12B técnico; posting condicionado a DEC-022 |
| Conciliación subledger-GL y cierre | `CON-012`, T-024/T-025 | R3 | No existe | Fuera de R2-12; T-024/T-025 |
| Caja, cobros/pagos con medios, arqueo y cierre | `TES-001`, `TES-003`, `TES-004`, `TES-005`, `TES-012` | R2 | AR/AP sin caja; sin cierre | T-020 / R2-14 |
| Importación con errores y reportes operativos | `INT-004` / `AC-MIG-01` | R2 | No iniciado; reportes sin catálogo RF/AC | T-021 / R2-15 |
| Factura de compra y tres vías | `COM-004` / `AC-COM-02` | R2 | Pendiente en T-016 | Dependencia de R2-12, no parte de R2-12A/B |
| Entrega física, salida de stock y COGS | `VEN-006`, `VEN-008`, guardrail §4.2 | R2 | Pendiente en T-017/R2-09 | No puede contabilizarse COGS desde la factura; esperar flujo de entrega |
| Precios, comisiones y devoluciones | `VEN-003`…`VEN-005`, `VEN-007`…`VEN-008` | R2 | Pendientes en T-017 | Fuera de R2-12 |

### 5.1 Corte propuesto de R2-12

- **R2-12A — Captura monetaria (R2).** Persiste moneda base, moneda transaccional, tasa snapshot, fuente, vigencia y valores en moneda funcional en los documentos R2 que ya manejan moneda. No crea asientos, no requiere plan de cuentas y no activa contabilidad. Cierra la brecha funcional de `FAC-006` y avanza `COM-006`; `AC-COM-03` completo sigue dependiendo de la factura de compra de T-016.
- **R2-12B — Puente de contabilización (preparación R3).** Reglas de posting configurables, posting síncrono, trazabilidad de origen y modelo técnico de FX realizada. No es criterio de salida de G2, no cierra requisitos `CON-*` ni `TES-010` y no autoriza activación productiva ni cutover. Su implementación pertenece funcionalmente a T-024/T-025, aunque el plan R2 la haya anticipado como puente.

### 5.2 Restricciones de la frontera

- R2 no incluye contabilidad según [releases.md](../../backlog/releases.md) y [roadmap.md](../product/roadmap.md). R2-12B no debe presentarse como capacidad vendible de R2.
- `accounting_enabled` es un flag técnico; la activación productiva sin cutover contradice `D-18` de ADR-009.
- No se siembra plan de cuentas, cuentas legales, tasas ni políticas. El plan y las reglas se configuran por empresa y requieren validación contable.

## 6. Decisiones pendientes

| Decisión | Propuesta | Dueño | Bloquea | Estado |
|---|---|---|---|---|
| ADR-014 | Frontera posting contable / outbox | @acamposve (Arquitectura) | R2-12B; corrección posterior del plan R2 | **Propuesto — pendiente de aprobación** |
| ADR-015 | Eventos de dominio en proceso y participación transaccional de handlers | @acamposve (Arquitectura) | R2-12B | **Propuesto — pendiente de aprobación** |
| DEC-022 | Política contable de diferencias cambiarias (`D-14`) | Contabilidad + Producto + especialista | R2-12B FX, R3 | **Propuesta — pendiente de validación contable** |
| DEC-023 | Split R2-12A/B y plan de cierre R2 (T-020/T-021) | @acamposve + Producto | Autorización de alcance R2-12A/B y plan R2; no es dependencia técnica | **Propuesta — pendiente de aprobación** |
| DEC-024 | Autoridad única de la moneda funcional por empresa | Arquitectura + Contabilidad | R2-12A, R3 | **Propuesta — pendiente de decisión** |
| DEC-025 | Frontera/dueño de caja y tesorería para T-020 | Arquitectura + Producto | T-020 / R2-14 | **Propuesta — pendiente de decisión** |

Detalle de las opciones:

- **DEC-022 (FX):** (a) aprobar el modelo de ADR-009 §2.10 tras validación contable; (b) modificarlo; (c) diferir todo posting de FX. Recomendación: hasta contar con validación, implementar únicamente captura, cálculo y evento; no posting a cuentas de ganancia/pérdida. La política debe fijar tasa aplicable, tratamiento de pagos parciales, redondeo, cuentas y revaluación. No se inventan valores.
- **DEC-023 (alcance/plan):** (a) autorizar el alcance R2-12A/B, formalizar el split, añadir R2-14/R2-15 y hacer que R2-13 dependa de T-020/T-021 verificados; (b) mantener el plan y aceptar que G2 permanezca bloqueado; (c) mover toda la integración contable a R3. Recomendación: (a).
- **DEC-024 (moneda funcional):** el dominio y ADR-010 asignan la moneda funcional a `Company`; la implementación solo existe en `accounting.company_settings` (R2-11). Opciones: (a) `Administration` es dueña y Ledger la consume por contrato; (b) Ledger es dueña y los demás módulos la consumen; (c) duplicar. Recomendación: (a), con migración del dato existente y contrato de lectura; (c) se rechaza por duplicar autoridad.
- **DEC-025 (tesorería):** (a) crear un módulo `Treasury` para cajas/sesiones/arqueo/medios de pago, manteniendo CxC/CxP en Billing/Purchasing para R2; (b) extender Billing/Purchasing con caja; (c) mover CxC/CxP/cobros/pagos a Treasury ahora. Recomendación: (a), con ADR de frontera que documente la excepción temporal y la convergencia futura; (c) es un refactor incompatible con el plan R2 actual.

## 7. Propuesta de criterios de aceptación de R2-12

> Los identificadores `R2-12-AC-NN` son **propuestas de aceptación del hito**, no `AC-MÓD-NN` del catálogo. No se agregan al catálogo oficial sin aprobación. Cada criterio debe poder demostrarse con prueba automatizada e incluirse en el paquete de evidencia del PR de implementación.

### 7.1 R2-12A — Captura monetaria (R2)

| ID | Criterio propuesto | Trazabilidad / prueba |
|---|---|---|
| R2-12-AC-01 | Los documentos R2 que ya manejan moneda (orden/recepción de compra, factura, notas) persisten `base_currency`, `transaction_currency`, `exchange_rate`, `rate_source`, `rate_effective_at` y los importes en moneda funcional. Si la moneda transaccional difiere de la funcional, la ausencia de tasa/fuente/vigencia rechaza la operación; no hay tasa por defecto. | `FAC-006`, `COM-006`, ADR-010; prueba negativa y de integración |
| R2-12-AC-02 | La tasa y los importes en moneda funcional son snapshots inmutables. Cambiar la tasa vigente no modifica documentos emitidos. El redondeo es reproducible y usa la escala de la moneda funcional conforme a ADR-010. | `AC-FAC-02`, `AC-COM-03`, ADR-010; caso dorado y prueba de historial |
| R2-12-AC-03 | El servidor resuelve la tasa; una tasa enviada por el cliente no se confía. Los contratos exponen moneda, tasa, fuente y vigencia; los importes viajan como decimal exacto. | ADR-010 §2.4; prueba de contrato/API |
| R2-12-AC-04 | R2-12A no crea asientos, no requiere plan de cuentas y no activa contabilidad. No contabiliza COGS desde la factura ni crea eventos de posting. | Guardrails §4.2 y scope R2; prueba de no efectos contables |

### 7.2 R2-12B — Preparación R3 (no criterios de G2)

| ID | Criterio propuesto | Trazabilidad / prueba |
|---|---|---|
| R2-12-AC-05 | Las reglas de posting son datos por empresa: tipo/fuente, vigencia, versión, roles→cuentas. No hay plan de cuentas base ni cuentas legales embebidas. Sin regla aplicable se rechaza con código estable; no hay fallback. La versión usada queda vinculada al asiento. | `CON-006` (R3); prueba negativa y de versionado |
| R2-12-AC-06 | Con contabilidad activa, cada documento/fuente y versión soportados crea exactamente un asiento balanceado en la misma transacción. Si el posting falla, se revierte el documento, el número, CxC/CxP, stock y el outbox. No se crea asiento mediante outbox. | ADR-009 / ADR-014 / ADR-015; T-05/T-06; prueba de rollback forzado |
| R2-12-AC-07 | Con contabilidad inactiva, la operación se confirma sin asiento y sin estado «pendiente» oculto. La representación persistida del estado contable del documento (`not_applicable`, `posted`, etc.) queda para T-024/R3 y no puede crear una referencia directa de Billing/Purchasing a Ledger. Un eventual cutover se rige por ADR-009/T-025. | ADR-009 §2.2, ADR-015; prueba de API/dominio |
| R2-12-AC-08 | Un reintento de la misma fuente/versión devuelve el asiento existente; una clave de posting distinta con contenido distinto falla; un asiento manual no colisiona con el espacio de claves automáticas. La unicidad se refuerza en PostgreSQL. | ADR-009 §2.6, T-15; integración y concurrencia |
| R2-12-AC-09 | El asiento conserva `source_type`, `source_id`, `source_version` (o equivalente), correlación y vínculo con el documento. La reversión crea un asiento nuevo que referencia al original; no se edita ni se borra el original; no se revierte dos veces. | `CON-009`, T-05/T-19; integración y SQL directo |
| R2-12-AC-10 | La liquidación (cobro/pago) conserva tasa del documento y tasa de liquidación, importes transaccionales/funcionales y la diferencia realizada calculada con el redondeo de ADR-010. Emite `fx.realized` con ambas tasas y nunca recalcula el documento histórico. El posting de la diferencia solo ocurre con cuentas configuradas y política aprobada (DEC-022). | ADR-009 §2.10, `TES-010`/`AC-TES-05` (R3); caso dorado, pago parcial y prueba de historial |
| R2-12-AC-11 | Dos postings concurrentes de la misma fuente/versión producen un solo asiento. Un cierre y un posting concurrentes no dejan asientos fuera del período cerrado: el cierre incluye el posting o el posting se rechaza. | ADR-008, T-19; PostgreSQL real con barreras, sin esperas por tiempo |
| R2-12-AC-12 | Las reglas consumen el snapshot fiscal inmutable; no recalculan impuestos. Si falta desglose, regla o dato requerido, el posting falla cerrado. Los auxiliares por tercero y centros de costo no se reclaman como cumplidos en R2-12B. | `CON-006`, `CON-007`/`CON-008` (R3); prueba de snapshot y negativa |
| R2-12-AC-13 | R2-12B no implementa ni autoriza el cutover R2→R3 ni la activación productiva: el flag `accounting_enabled` no equivale a cutover; este sigue en T-025/D-18. | ADR-009 §2.7 y `D-18`; prueba de que el flujo no existe/está bloqueado |
| R2-12-AC-14 | No se embeben cuentas, tasas, alícuotas ni políticas contables; los valores no validados permanecen `PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE`. | AGENTS.md §5; revisión de código y datos semilla |

### 7.3 Criterios transversales

| ID | Criterio propuesto | Trazabilidad / prueba |
|---|---|---|
| R2-12-AC-15 | Los nuevos datos/tablas tienen `tenant_id NOT NULL`, FKs compuestas, índices con tenant, RLS forzada, registro en `platform.rls_policy_registry` y grants. Un tenant no puede leer/consumir/postear datos de otro; la API autoriza y audita aceptación/denegación e idempotencia. | R2 Execution Plan §2, ADR-003/ADR-007; prueba de aislamiento y auditoría |
| R2-12-AC-16 | Migración forward-only aplicada en base vacía y con datos representativos; sin cambios pendientes de modelo. Exportación determinista incluye los datos nuevos. La prueba de límites de módulo cubre Ledger y las nuevas referencias a contratos. | R2 Execution Plan §2; CI, migración y export |
| R2-12-AC-17 | Evidencia reproducible: salida de build/tests, migraciones, prueba de aislamiento, prueba de concurrencia, rollback y caso dorado FX; paquete de evidencia con criterios→pruebas y estado de cada uno. | `tasks/evidence/README.md`; PR de implementación |

## 8. Dependencias y secuencia de implementación

### 8.1 Dependencias técnicas y autorizaciones de alcance

| Alcance | Dependencias técnicas | Autorizaciones de alcance | Decisiones que no lo bloquean técnicamente |
|---|---|---|---|
| R2-12A | DEC-024 y dependencias técnicas de captura monetaria | **Aprobación explícita del propietario del corte R2-12A y de sus criterios `R2-12-AC-01…04`** (vía DEC-023 o autorización de alcance registrada) | ADR-014, ADR-015, DEC-022 y DEC-025 |
| R2-12B | ADR-014, ADR-015, DEC-022 (posting de FX) y R2-12A | **Aprobación explícita del propietario**; si se mantiene formalmente en R2, DEC-023; no autoriza activación productiva | DEC-025 |
| R2-14 (T-020 residual) | DEC-025 | Aprobación del propietario para T-020/R2-14; si se añade al plan, DEC-023 | ADR-014, ADR-015, DEC-022 y DEC-024 |
| R2-15 — importación | T-014, T-016, T-017 y contratos de importación | Aprobación del propietario del alcance de importación; si se añade al plan, DEC-023 | R2-14/DEC-025, ADR-014, ADR-015, DEC-022 y DEC-024 |
| R2-15 — reportes | RF/AC aprobados; el reporte de caja y la importación de saldos de caja dependen de R2-14 (y de DEC-025) | Aprobación del propietario del alcance/AC de reportes; si se añade al plan, DEC-023 | ADR-014, ADR-015, DEC-022 y DEC-024 |
| R2-13 | T-014…T-021 verificados, DEC-002, DEC-006 y validación externa | Decisión humana de liberación (T-022) | — |
| Cambio del plan R2 (añadir R2-14/R2-15 y ajustar R2-13) | — | DEC-023 | — |

**Dependencia técnica no es igual a autorización de alcance.** DEC-024 es una dependencia de R2-12A; DEC-023 no es dependencia técnica, pero es la vía propuesta para formalizar/autorizar el split y la planificación. Resolver DEC-024 no autoriza a iniciar R2-12A.

- **¿Puede iniciar R2-12A sin modificar el plan R2 aprobado?** El plan aprobado incluye R2-12 («integration/FX»), pero no define el corte R2-12A ni sus criterios. R2-12A **solo inicia con autorización explícita del propietario**; esa autorización puede registrar el corte como primer tramo de R2-12 sin editar el texto del plan, o puede hacerse aprobando DEC-023, que formaliza el split y sus criterios en la planificación. La falta de modificación del plan no es, por sí sola, autorización.
- **¿Qué autorización humana se requiere?** Aprobación explícita de @acamposve del alcance R2-12A y de sus criterios propuestos `R2-12-AC-01…04`; la vía recomendada es aprobar DEC-023, que mantiene su estado de propuesta hasta que se apruebe. Si se opta por no modificar el plan, la autorización debe quedar registrada como decisión de alcance antes de implementar.
- **R2-12B** requiere ADR-014, ADR-015 y DEC-022 para FX; si se mantiene dentro de R2, también la autorización de alcance/plan DEC-023. No se inicia por tener las dependencias técnicas resueltas sin autorización.
- **R2-14** solo espera DEC-025 como dependencia técnica; su implementación igualmente requiere autorización de alcance del propietario.
- **R2-15 importación** no espera R2-14; su autorización de alcance es independiente de DEC-025. **R2-15 reportes** y el reporte/saldos de caja sí esperan R2-14.
- **DEC-023 no es dependencia técnica de R2-12A ni de R2-12B**, pero permanece como propuesta de autorización/formalización del split y del plan. DEC-025 solo bloquea T-020 y no debe frenar R2-12A ni la importación de T-021.

### 8.2 Dependencias técnicas y funcionales

- **R2-11** es la base contable manual; su schema de asientos debe ampliarse para `source_version`, tipos de asiento automáticos y reglas de posting en R2-12B.
- **Billing/Purchasing** necesitan persistir tasas, fuentes y valores funcionales (R2-12A) y exponerlos en contratos/eventos.
- **Un mecanismo en proceso** es requisito de R2-12B; no existe hoy. El diseño concreto (eventos tipados, participante transaccional sin commit, dispatcher interno y registro en composición) se propone en [ADR-015](../decisions/ADR-015-in-process-domain-events.md) y la evidencia de código está en [verificación técnica](r2-12-dispatcher-feasibility.md). ADR-014 y ADR-015 siguen pendientes de aprobación. La infraestructura actual soporta la transacción compartida, pero no la capa de eventos ni la restricción de commit.
- **Snapshot fiscal** es la fuente de desglose de impuestos; el contrato de posting debe consumirlo sin recalcular.
- **T-016** (factura de compra y tres vías) es requisito para `AC-COM-03` completo y para cualquier evento `purchasing.invoice.posted`.
- **T-017** (entrega/COGS) es requisito para el guardrail de deducción física y costo de venta; no puede simularse desde la factura.
- **T-020** (caja/tesorería) es requisito para eventos de cobro/pago con efecto de caja, reportes de caja y el cierre de caja. No es requisito de la importación de datos maestros ni de los reportes de ventas, compras, stock, kardex o cartera.
- **T-021 — importación:** depende de T-014, T-016 y T-017; los reportes requieren RF/AC aprobados y el reporte de caja/saldos de caja depende de T-020.
- **T-025** (cutover) es el único camino de activación productiva de contabilidad.

### 8.3 Secuencia recomendada

```text
0. Obtener autorización explícita del propietario para el alcance R2-12A
   (aprobación de DEC-023 o autorización de corte registrada) y resolver DEC-024.
1. Con autorización y DEC-024 resuelta: iniciar R2-12A (moneda funcional +
   captura de tasa/fuente/vigencia en documentos existentes). La importación de
   R2-15 no bloquea R2-12A.
2. Obtener autorización de alcance y resolver DEC-025: iniciar R2-14 (T-020
   residual: caja, medios de pago, arqueo y cierre).
3. R2-15 — importación: con autorización de alcance, puede iniciar en paralelo
   con R2-14 cuando T-014, T-016, T-017 y los contratos de importación estén
   listos. No espera caja.
   R2-15 — reportes: requiere autorización de alcance y RF/AC aprobados; el
   reporte de caja y los saldos de caja esperan R2-14. Los demás reportes no.
4. R2-13 se verifica al final, con T-014…T-021, R2-14 y R2-15 cerrados, validación
   externa y DEC-002/DEC-006.
5. R2-12B (preparación R3): solo con ADR-014 + ADR-015 aprobados, DEC-022 para
   FX y autorización de alcance. Si se mantiene formalmente en R2, DEC-023. No
   bloquea ni es bloqueado por R2-14/R2-15.
```

La secuencia no declara que R2-12B sea requisito de G2. Si el propietario decide mantenerlo dentro de R2, no puede usarlo para cerrar requisitos R3 ni para activar contabilidad. DEC-023 formaliza los cambios del plan R2; no es una dependencia técnica de R2-12A/B, pero su aprobación o una autorización de alcance equivalente es necesaria para iniciar la implementación.

## 9. Impacto sobre R2, R3 y la planificación de G2

### 9.1 Brechas de salida R2

[releases.md](../../backlog/releases.md) exige, entre otros: cierre de caja con arqueo, migración del piloto con reporte de errores, validación fiscal externa, manual de usuario/onboarding, aislamiento y concurrencia verdes y precios definidos (`DEC-006`). [roadmap.md](../product/roadmap.md) agrega numeración fiscal, notas de crédito, cobros parciales/múltiples medios y validación de un contador/fiscalista.

El plan R2 actual no tiene hitos para T-020 ni T-021:

- **T-020 residual:** cajas/sesiones, apertura, arqueo, cierre, medios de pago múltiples y conciliación con CxC/CxP. R2-07/R2-10 cubren partidas y aplicaciones; no caja, arqueo ni cierre.
- **T-021:** importación CSV con errores (`INT-004`/`AC-MIG-01`) y reportes operativos. La importación de datos maestros/documentos depende de T-014/T-016/T-017 y **no** de T-020; puede avanzar en paralelo con R2-14. Los reportes no tienen catálogo RF/AC aprobado (`AUD-P2-05`, observación O-02) y deben refinarse antes de implementarse; solo el reporte de caja y la importación de saldos de caja dependen de R2-14.
- **Onboarding/manual y validación fiscal:** corresponden a T-022/R2-13, con evidencia de especialista; no se sustituyen por un PR de código.
- **Decisiones comerciales:** `DEC-002` (emisión fiscal) y `DEC-006` (precios) siguen abiertas y bloquean el cierre de R2.

**Propuesta de incorporación (DEC-023):**

| Hito propuesto | Tarea | Contenido | Dependencia |
|---|---|---|---|
| R2-14 | T-020 residual | Caja, sesiones, arqueo, cierre y medios de pago; frontera de módulo decidida | DEC-025, R2-07/R2-10 |
| R2-15 | T-021 | Importación CSV con reporte de errores y reportes con RF/AC aprobados | Importación: T-014/T-016/T-017. Reportes: RF/AC; el reporte de caja: R2-14. La importación no depende de R2-14 |
| R2-13 | T-022 | Matriz de criterios R2/G2, evidencias, onboarding/manual, validación fiscal y decisión humana | R2-14, R2-15, T-014…T-021 verificados, DEC-002/DEC-006 |
| R2-12B | Preparación R3 | Posting/FX bridge, sin criterio G2 | ADR-014, ADR-015, DEC-022; T-024/T-025 |

No debe declararse G2 cerrado mientras falte cualquier criterio de [releases.md](../../backlog/releases.md) o del [roadmap](../product/roadmap.md). La aprobación de un PR no es aprobación de release.

### 9.2 Impacto en R3

- R2-12B puede reducir riesgo de T-024, pero no sustituye T-023 (validación contable), T-024 (posting/cierre) ni T-025 (cutover).
- La política FX (`D-14`/DEC-022), los auxiliares, centros de costo, conciliación y estados financieros siguen en R3 con validación externa.
- R2-12B no puede considerarse puente aprobado de R3 hasta resolver ADR-014, ADR-015 y DEC-022.

## 10. Estrategia de pruebas

| Nivel | Alcance mínimo | Ejemplos |
|---|---|---|
| Unitario | Aritmética de tasas y redondeo ADR-010; resolución/versionado de reglas de posting; ausencia de fallback; claves de posting; balanceo; estado `not_applicable` | xUnit en `Avila.UnitTests` |
| Integración PostgreSQL real | Exactamente un asiento por fuente/versión; rollback forzado; replay; conflicto de clave; cierre vs posting; RLS, registro y grants; cross-tenant; historial inmutable; exportación | `Avila.ProductionTests` con Testcontainers |
| HTTP/E2E | Permisos, idempotencia, moneda/tasa en contratos, tenant cruzado, contabilidad desactivada, rechazo por regla faltante | Endpoints de Billing/Purchasing/Ledger |
| Negativas | Tasa/fuente/fecha faltante; cliente intenta fijar tasa; regla no encontrada; cuenta inactiva; período cerrado; pago parcial FX; evento duplicado; outbox no postea | Casos explícitos con código de error |
| Migración/CI | Base vacía + datos representativos; sin cambios pendientes de modelo; build sin warnings; boundary tests con Ledger | `dotnet build`, `dotnet test`, `dotnet ef migrations has-pending-model-changes` |
| Evidencia | Criterios→pruebas, salida de tests, migración, prueba de aislamiento, consulta SQL de unicidad, rollback y caso dorado | `tasks/evidence/<hito>/` |

Reglas de prueba: PostgreSQL real, `READ COMMITTED`, bloqueos con `TaskCompletionSource`/barreras, sin `Thread.Sleep`; no InMemory para aislamiento/concurrencia; fechas de tasa controladas; no datos reales ni secretos; no deshabilitar pruebas para pasar. Las pruebas T-05/T-06/T-15/T-19/T-20 de ADR-009 deben mapearse a los criterios R2-12 correspondientes.

## 11. Recomendación sobre el siguiente desarrollo

1. **No iniciar R2-12B** mientras ADR-014, ADR-015 y, para FX posting, DEC-022 no estén aprobados/resueltas. Implementar posting por outbox o por una vía no aprobada reproduciría el riesgo que ADR-009 prohíbe.
2. **Para acercar G2, el siguiente desarrollo debería ser la brecha de caja/tesorería (T-020 residual, R2-14)**, previa autorización de alcance y DEC-025. Es un criterio explícito de release y no tiene sustituto en el plan actual. La importación de T-021 (R2-15) no debe esperar a R2-14: puede avanzar en paralelo cuando T-014/T-016/T-017 estén listos; solo el reporte de caja y los saldos de caja esperan R2-14.
3. **R2-12A (captura monetaria) es la siguiente pieza pequeña de R2**; requiere autorización explícita del propietario del corte y DEC-024, no solo la resolución de DEC-024. Cierra la brecha de `FAC-006`/`COM-006` sin tocar posting ni activar contabilidad. Puede planificarse en paralelo si no compite con T-020.
4. **R2-12B se trata como preparación R3** y se secuencia con T-024/T-025, no como requisito de G2.
5. Si el propietario prefiere continuar primero con R2-12, la única parte que no depende de ADR-014/ADR-015 es R2-12A; aun así requiere autorización de alcance y DEC-024. No se debe ejecutar R2-12B ni marcar `CON-006`, `AC-CON-04`, `TES-010` o `AC-TES-05` como cumplidos.

## 12. Fuera de alcance de esta propuesta

- Implementación de código, migraciones o cambios de contrato.
- Edición de ADR-009, del plan R2 aprobado o de los criterios de release.
- Aprobación de ADR/DEC propuestos.
- Definición de plan de cuentas, cuentas de ganancia/pérdida, tasas, alícuotas o políticas contables.
- Activación productiva de contabilidad, cutover o despliegue.
- Declaración de tareas o releases como terminados sin evidencia y aprobación humana.

## 13. Referencias

- [ADR-009 — Contabilización y cutover R2→R3](../decisions/ADR-009-accounting-and-cutover.md)
- [ADR-014 — Frontera del posting contable y el outbox (propuesto)](../decisions/ADR-014-accounting-posting-and-outbox.md)
- [ADR-015 — Eventos de dominio en proceso y participación transaccional de handlers (propuesto)](../decisions/ADR-015-in-process-domain-events.md)
- [Verificación técnica del dispatcher en proceso](r2-12-dispatcher-feasibility.md)
- [ADR-008 — Concurrencia por agregado](../decisions/ADR-008-concurrency-by-aggregate.md)
- [ADR-010 — Precisión monetaria y multimoneda](../decisions/ADR-010-monetary-precision.md)
- [R2 Execution Plan](r2-execution-plan.md)
- [Núcleo contable R2-11](ledger-core.md)
- [Requisitos funcionales](../requirements/functional-requirements.md) y [criterios de aceptación](../requirements/acceptance-criteria.md)
- [Releases](../../backlog/releases.md) y [roadmap](../product/roadmap.md)
- [T-020 — Caja, pagos y cartera](../../tasks/T-020-treasury.md)
- [T-021 — Importación y reportes operativos](../../tasks/T-021-import-reports.md)
- [T-022 — Preparar piloto y evidencia R2](../../tasks/T-022-r2-gate.md)
- [T-023 — Validación contable](../../tasks/T-023-accounting-validation.md) y [T-024 — Posting y cierre](../../tasks/T-024-accounting-posting.md)
- [Revisión documental — hallazgos F-24…F-34](../documentation-review.md)
