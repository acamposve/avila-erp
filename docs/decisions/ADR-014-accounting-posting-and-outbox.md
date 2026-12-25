# ADR-014 — Frontera del posting contable y el outbox

- **Estado:** **Propuesto** — pendiente de aprobación por el responsable de arquitectura. **No vigente.**
- **Fecha:** 2026-12-25
- **Decisores propuestos:** @acamposve (Arquitectura), Backend, Contabilidad (validación), Producto.
- **Complementa:** [ADR-001](ADR-001-modular-monolith.md), [ADR-005](ADR-005-transactional-outbox.md), [ADR-007](ADR-007-transaction-and-tenant-context.md), [ADR-009](ADR-009-accounting-and-cutover.md).
- **No reemplaza ni modifica ADR-009.** Su objetivo es aclarar cómo se aplica ADR-009 frente a la redacción del [R2 Execution Plan](../architecture/r2-execution-plan.md).
- **Hallazgos que aborda:** `AUD-P1-04` y F-24 de [documentation-review.md](../documentation-review.md).

## 1. Contexto

[ADR-009](ADR-009-accounting-and-cutover.md) establece:

- el posting contable crítico se crea **en la misma transacción** que el documento que lo origina;
- si el asiento falla, la operación de origen no se confirma;
- el `outbox` es solo para efectos posteriores al commit;
- el handler de Contabilidad es un suscriptor síncrono del evento de dominio y no consume el outbox.

El [R2 Execution Plan](../architecture/r2-execution-plan.md) §1 afirma que «Cross-module effects use the transactional outbox only», y §3/§4.1 lista a Ledger como consumidor de `billing.invoice.issued`, `billing.credit_note.issued`, `treasury.payment.posted`, `fx.realized`, `purchasing.invoice.posted` e `inventory.issue.posted`.

Ambas reglas no pueden cumplirse a la vez cuando `accounting_enabled = true`. La contradicción no fue resuelta por el plan R2, que declara los ADR congelados y no contiene una cláusula de sustitución de ADR-009. Además, el código actual no tiene un dispatcher de eventos de dominio en proceso: los consumidores de outbox existentes se exponen como comandos/API idempotentes y no hay un worker de posting.

## 2. Decisión propuesta

1. **ADR-009 sigue siendo la decisión vigente.** Cuando una empresa tiene contabilidad activa, el posting crítico es síncrono y forma parte de la unidad de trabajo del documento de origen. Cualquier fallo del posting revierte documento, número, efectos de cartera/inventario y outbox.
2. **El outbox no es el mecanismo de posting.** Sus eventos son de integración/proyección posterior al commit. Las filas del catálogo R2 que listan a Ledger como consumidor de eventos de documentos se interpretan como notificaciones/proyecciones, no como disparadores obligatorios del asiento. Si se aprueba este ADR, el plan R2 debe corregir §1/§3/§4.1 en un PR separado.
3. **Evento de dominio en proceso.** El documento de origen publica un evento de dominio con hechos inmutables, identificador de origen, versión de origen, correlación e idempotencia. Un suscriptor registrado en el punto de composición invoca el posting de Ledger dentro de la misma UoW. El mecanismo concreto de despacho y participación transaccional se especifica en [ADR-015](ADR-015-in-process-domain-events.md); ADR-014 fija la frontera posting/outbox y ADR-015 fija la infraestructura que la implementa.
4. **Dirección de dependencias.** Ningún módulo de negocio referencia la implementación de Ledger. El suscriptor de Ledger puede depender de los contratos de evento de los módulos que publican; la dirección de composición se resuelve en el punto de montaje de la aplicación.
5. **Responsabilidades del posting.** El documento de origen aporta hechos y referencias, no cuentas. Ledger resuelve las reglas de posting y les asigna cuentas configuradas por empresa. Las reglas no tienen fallback: si no hay regla/cuenta aplicable, el posting falla. La clave de posting incluye tenant, tipo de fuente, ID, versión y tipo de asiento, y es única en PostgreSQL.
6. **Idempotencia y trazabilidad.** Un reintento de la misma fuente/versión devuelve el asiento existente; una clave con contenido distinto falla. El asiento conserva la referencia al documento y su versión; la reversión es un asiento nuevo que referencia al original. El outbox no puede crear un asiento ni siquiera tras reintentos.
7. **Activación.** El flag `accounting_enabled` es una capacidad técnica, no un cutover. La activación productiva de contabilidad requiere el proceso aprobado de T-025 y la validación contable externa. Este ADR no implementa ni autoriza el cutover.
8. **FX.** La política de diferencias cambiarias y las cuentas de ganancia/pérdida no se deciden aquí: permanecen en DEC-022/`D-14`, pendientes de validación contable. Este ADR solo fija la ruta de posting, no sus valores.

### 2.1 Mecanismo de despacho

El diseño operativo del despacho, la participación transaccional de los handlers, el registro en el punto de composición y las modificaciones requeridas en Platform se especifican en [ADR-015](ADR-015-in-process-domain-events.md), también propuesto. ADR-014 y ADR-015 deben aprobarse juntos o ADR-014 antes; R2-12B no se implementa sin ambos.

La evidencia de código que motiva ADR-015 está en [R2-12 — Verificación técnica del despacho en proceso](../architecture/r2-12-dispatcher-feasibility.md). La representación persistida del estado contable del documento (`posted`, `not_applicable`, etc.) queda fuera de este diseño y se define en T-024/R3.

## 3. Consecuencias

### Positivas

- No hay documentos emitidos sin asiento cuando la contabilidad está activa.
- Un fallo contable revierte la operación completa e impide cerrar un período con documentos sin contabilizar.
- Se conserva el outbox para notificaciones, proyecciones, PDF, webhooks y consumidores idempotentes, sin mezclarlo con la integridad del libro.
- La dirección de módulos se mantiene: los módulos de negocio no dependen de la implementación de Contabilidad.

### Negativas y costes

- La transacción de origen incluye el posting y puede ser más larga; el fallo contable bloquea la operación, lo que es intencional.
- Hace falta un mecanismo de despacho en proceso, cobertura de pruebas de rollback y una composición cuidadosa.
- Los consumidores actuales de outbox no sustituyen este mecanismo; R2-12B requiere más diseño que un simple handler de eventos.
- El plan R2 debe corregirse y R2-12B no puede tratarse como una extensión trivial de los consumidores de CxC/CxP.

## 4. Alternativas consideradas

| Alternativa | Motivo de descarte |
|---|---|
| Posting por consumidor de outbox | Permite documento confirmado sin asiento y retrasa el cierre; contradice ADR-009 y T-05/T-06/T-15 |
| Posting solo por trigger de base de datos | Las reglas de negocio quedarían en SQL, difíciles de versionar y probar |
| Posting síncrono y además consumidor de outbox | Duplica asientos y complica la idempotencia; ya fue advertido por la auditoría |
| Orquestación en `Avila.Application` | Viable y sin nuevo dispatcher; se acepta como alternativa, pero requiere que el caso de uso no se ejecute fuera de esa orquestación |
| Mantener ADR-009 sin aclaración | Deja el plan R2 y el código en contradicción; no es una decisión estable |

## 5. Verificación propuesta

Con PostgreSQL real y sin pruebas que dependan de tiempo real:

1. Factura con contabilidad activa: exactamente un asiento balanceado, vinculado, con clave de posting única (T-05).
2. Cuenta o regla inválida: la factura, el número, CxC/CxP y el outbox se revierten; no queda documento ni asiento (T-06).
3. Reintento del evento o de la operación: no crea un segundo asiento; contenido distinto con la misma clave falla (T-15).
4. Cierre y posting concurrentes: el cierre incluye el posting o el posting se rechaza; no queda asiento fuera del período (T-19).
5. Consumidor de outbox: aunque procese un evento de factura, no crea un asiento.
6. Contabilidad inactiva: no hay asiento y el documento registra un estado explícito `not_applicable`.
7. Asiento manual frente a automático: espacios de claves separados y sin colisión.
8. Un fallo de la regla de posting no deja una escritura parcial en Ledger ni en el módulo de origen.

## 6. Condiciones de aprobación

- Aprobación explícita de @acamposve como responsable de arquitectura; este documento no se autoaprueba.
- Si se aprueba, un PR separado corrige el plan R2 y registra la decisión en [docs/decisions/README.md](README.md).
- La validación contable de la política de FX y de las reglas de reconocimiento sigue en T-023/DEC-022; no forma parte de esta aprobación.
- R2-12B no se implementa antes de la aprobación de este ADR, de ADR-015 y de la autorización de alcance (DEC-023 o autorización equivalente).
- El mecanismo de despacho y la infraestructura de eventos se rigen por ADR-015; no se implementan hasta que ADR-014 y ADR-015 estén aprobados. Introducir un framework de mediación externo requeriría un ADR adicional.
- Cualquier sustitución de ADR-009 requeriría otro ADR aprobado que lo reemplace expresamente; este documento no lo hace.

## 7. Referencias

- [ADR-009 — Contabilización y cutover R2→R3](ADR-009-accounting-and-cutover.md)
- [ADR-015 — Eventos de dominio en proceso y participación transaccional de handlers](ADR-015-in-process-domain-events.md)
- [ADR-005 — Transactional outbox](ADR-005-transactional-outbox.md)
- [ADR-007 — Modelo transaccional y contexto de tenant](ADR-007-transaction-and-tenant-context.md)
- [R2 Execution Plan](../architecture/r2-execution-plan.md)
- [R2-12 — Diagnóstico y propuesta de plan](../architecture/r2-12-ledger-integration-plan.md)
- [Auditoría independiente — AUD-P1-04](../architecture/independent-architecture-audit.md)
- [Plan de hardening](../architecture/architecture-hardening-plan.md)
