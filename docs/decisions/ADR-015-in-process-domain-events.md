# ADR-015 — Eventos de dominio en proceso y participación transaccional de handlers

- **Estado:** **Propuesto** — pendiente de aprobación por el responsable de arquitectura. **No vigente.**
- **Fecha:** 2026-12-25
- **Decisores propuestos:** @acamposve (Arquitectura), Backend, Contabilidad (validación).
- **Complementa:** [ADR-001](ADR-001-modular-monolith.md), [ADR-005](ADR-005-transactional-outbox.md), [ADR-007](ADR-007-transaction-and-tenant-context.md), [ADR-009](ADR-009-accounting-and-cutover.md), [ADR-014](ADR-014-accounting-posting-and-outbox.md).
- **No reemplaza** ADR-009 ni ADR-014. Concreta la infraestructura que ADR-014 necesita para el despacho en proceso.
- **Evidencia de factibilidad:** [R2-12 — Verificación técnica del despacho en proceso](../architecture/r2-12-dispatcher-feasibility.md).
- **Hallazgos que aborda:** F-34 de [documentation-review.md](../documentation-review.md).

## 1. Contexto

ADR-014 exige que el posting crítico se ejecute en la misma transacción que el documento de origen, antes del commit, y que el handler sea un suscriptor síncrono del evento de dominio. La verificación del código concluye que:

- la infraestructura transaccional actual **sí** comparte conexión y transacción entre contextos (`IUnitOfWork.OptionsFor`/`Enlist`, `AutoTransactionBehavior.Never`, commit en middleware/job runner);
- **no** existen eventos de dominio tipados, publicador, dispatcher ni registro de handlers;
- `IUnitOfWork` expone `CommitAsync`/`RollbackAsync`, por lo que un handler que reciba la UoW completa puede hacer commit independiente;
- el registro de handlers no existe en el punto de composición y algunos servicios de Platform usan transacciones independientes que no deben mezclarse con el posting.

Sin una decisión sobre esta infraestructura, ADR-014 no puede implementarse de forma que la atomicidad sea una propiedad del diseño y no solo una convención.

## 2. Decisión propuesta

1. **Eventos de dominio tipados en el módulo dueño.** El evento se define en el `.Contracts` del módulo que posee el documento, con hechos inmutables, `source_id`, `source_version`, compañía, fecha de negocio, correlación e idempotencia. No contiene cuentas, reglas de posting ni referencias a la implementación de Ledger. El tipo está versionado.
2. **Publicador, handler y dispatcher en Platform.** Se agregan abstracciones genéricas en `Avila.Platform` (por ejemplo `IDomainEventPublisher`, `IDomainEventHandler<TEvent>` y `IDomainEventDispatcher`), sin eventos de módulos dentro de Platform y sin framework de mediación, broker ni dependencia externa nueva.
3. **Despacho dentro del caso de uso de origen.** El módulo de origen persiste el documento, publica el evento y espera el resultado **antes de retornar**. El despacho no se hace en el middleware después de `_next`, porque la respuesta ya podría estar escrita. El fallo del handler se propaga y provoca el rollback de la UoW completa.
4. **Participante transaccional sin autoridad de commit.** El publicador recibe un `ITransactionParticipant` (o equivalente) obtenido de la UoW. El participante expone `TenantId`, `OptionsFor<T>`, `Enlist` y una operación de bloqueo asesor; **no** expone `CommitAsync`, `RollbackAsync`, `Connection` ni `Transaction`. El dueño de la UoW (middleware, job runner o servicio de aplicación) es el único que confirma o revierte.
5. **Servicios de Platform aptos para handlers.** Los servicios que el handler necesita en la misma transacción (`AuditService`, `OutboxWriter`, numeración/idempotencia cuando aplique y bloqueo asesor) aceptan el participante o exponen overloads equivalentes. El handler usa `AuditService` en la misma UoW; no usa `SecurityAuditWriter` ni writers de transacción independiente.
6. **Registro en el punto de composición.** El publicador y los handlers se registran en `Avila.Api/Program.cs` (o en un punto de composición equivalente). Los handlers son servicios scoped, no singletons. El módulo de origen no referencia `Avila.Modules.Ledger`; Ledger referencia los contratos de evento del módulo que publica. El módulo de origen inyecta la abstracción de Platform, no el handler concreto.
7. **Fallo cerrado y sin fallback.** Cada evento crítico debe tener exactamente un handler de posting registrado. Si falta, el evento crítico falla; no hay posting diferido ni fallback silencioso. El publicador no captura la excepción del handler ni escribe el evento de dominio en outbox.
8. **Separación estricta de outbox.** Los eventos de dominio no se persisten en `platform.outbox_events` ni se consumen para crear asientos. El outbox conserva su rol de efectos post-commit (notificaciones, proyecciones, PDF, webhooks, integraciones y consumidores idempotentes de CxC/CxP). El asiento se crea solo por la ruta síncrona.
9. **Evento autocontenido y sin ciclos DI.** El evento debe contener los datos que el handler necesita (importes, monedas/tasas y desglose tributario por componente cuando aplique). Si un handler dependiera de `IBillingModule`/`IPurchasingModule` para obtener datos, y el módulo de origen inyectara el publicador, se formaría un ciclo DI. Se prohíbe ese ciclo; el evento autocontenido es la vía preferida. Un contrato de lectura adicional debe analizarse y documentarse antes de usarse.
10. **Sin orquestación doble.** Si se elige esta ruta, el caso de uso no se duplica con una orquestación adicional en `Avila.Application` que también invoque el posting. La orquestación en Application es una alternativa separada, no un complemento de este ADR.
11. **Activación y cutover.** Esta ADR no autoriza activación productiva de contabilidad ni cutover; siguen las condiciones de ADR-009/T-025. El flag `accounting_enabled` no es una autorización de release.
12. **Sin cambios en Application para la ruta recomendada.** La infraestructura vive en Platform y el registro en el punto de composición. Si el propietario prefiere orquestación en Application en lugar de dispatcher, se requiere una decisión arquitectónica adicional y el reruteo de los casos de uso/endpoints.

## 3. Consecuencias

### Positivas

- La atomicidad del documento y el asiento queda respaldada por la transacción existente, no por una convención de consumidores.
- El dispatcher y los handlers no tienen autoridad para confirmar la transacción.
- Los módulos de negocio no referencian a Ledger y la composición de handlers queda en el punto de montaje.
- Se mantiene la separación entre evento de dominio crítico y evento de integración/outbox.
- La infraestructura propuesta no añade dependencias externas ni un framework de mediación.

### Negativas y costes

- Se añaden abstracciones nuevas en Platform y cambios en las firmas de servicios que hoy reciben `IUnitOfWork`.
- Los módulos de origen necesitan eventos tipados y una llamada de publicación dentro del caso de uso.
- Los handlers deben recibir un evento autocontenido; si el payload actual es insuficiente (por ejemplo, desglose tributario), hay que ampliarlo con datos inmutables.
- Aumenta la complejidad de DI, lifetimes y pruebas de ciclo.
- Un fallo de handler bloquea la operación de origen, lo que es intencional pero exige buena UX y observabilidad.

## 4. Alternativas consideradas

| Alternativa | Motivo de descarte |
|---|---|
| Pasar `IUnitOfWork` completa a los handlers | Permite commit/rollback independiente; la garantía sería solo por convención |
| Despachar en el middleware después de `_next` | La respuesta puede estar escrita antes de conocer el fallo; el middleware no conoce los eventos del caso de uso |
| Cola de eventos en UoW con despacho por el dueño | Viable, pero requiere que el dueño de la UoW resuelva el dispatcher y puede retrasar el despacho hasta después de la respuesta; no se elige como ruta principal |
| Orquestación en `Avila.Application` | Viable y sin inyectar publicador en los módulos, pero exige rerutear endpoints y casos de uso; decisión adicional si el propietario la elige |
| Framework de mediación externo o broker | Dependencia estructural nueva; requiere ADR y no resuelve por sí solo la atomicidad |
| Posting por consumidor de outbox | Contradice ADR-009 y ADR-014; permitiría documento sin asiento |

## 5. Verificación propuesta

Con PostgreSQL real, sin `Thread.Sleep` y sin depender de red:

1. Factura con contabilidad activa: un asiento balanceado y único, vinculado al documento, dentro de la misma transacción (T-05).
2. Fallo del handler de posting: se revierten factura, número, CxC/CxP, inventario y outbox; no queda asiento (T-06).
3. Reintento del mismo evento/versión: no duplica el asiento; contenido distinto con la misma `posting_key` falla (T-15).
4. Cierre y posting concurrentes: el cierre incluye el posting o lo rechaza; no queda asiento fuera del período (T-19).
5. Consumidor de outbox: aunque procese el evento de factura, no crea asiento.
6. Handler: no puede llamar a commit/rollback porque el contrato no lo expone; prueba de compilación/arquitectura del participante.
7. DI: no existe ciclo `módulo de origen → publicador → handler → módulo de origen`; prueba de composición/arranque.
8. Límites: Billing/Purchasing no referencian `Avila.Modules.Ledger`; Ledger solo referencia contratos de evento; la prueba de límites de módulo cubre Ledger y Purchasing.
9. Auditoría: el handler usa la misma UoW y `AuditService`; los writers de transacción independiente no participan del posting.
10. Contabilidad inactiva: no hay asiento y no queda estado pendiente oculto; la representación persistida del estado contable sigue en T-024/R3.

## 6. Condiciones de aprobación

- Aprobación explícita de @acamposve como responsable de arquitectura; este documento no se autoaprueba.
- ADR-014 y ADR-015 se aprueban juntos o ADR-014 se aprueba antes; R2-12B no se implementa sin ambos.
- La implementación de esta infraestructura forma parte de la aprobación; no se introduce como dependencia estructural antes de la aprobación.
- No se añade un framework de mediación externo sin un ADR adicional.
- Si se elige orquestación en Application en lugar del dispatcher, se requiere una decisión arquitectónica adicional y revisar la dependencia de R2-12B.
- La política de FX y el reconocimiento contable siguen en DEC-022/T-023; esta ADR no define cuentas ni políticas.
- Los criterios `R2-12-AC-NN` siguen siendo propuestos y no se incorporan al catálogo oficial sin aprobación.

## 7. Referencias

- [ADR-014 — Frontera del posting contable y el outbox](ADR-014-accounting-posting-and-outbox.md)
- [ADR-009 — Contabilización y cutover R2→R3](ADR-009-accounting-and-cutover.md)
- [ADR-007 — Modelo transaccional y contexto de tenant](ADR-007-transaction-and-tenant-context.md)
- [ADR-005 — Transactional outbox](ADR-005-transactional-outbox.md)
- [Verificación técnica del dispatcher](../architecture/r2-12-dispatcher-feasibility.md)
- [R2-12 — Diagnóstico y propuesta de plan](../architecture/r2-12-ledger-integration-plan.md)
- [IUnitOfWork](../../src/Avila.Platform/Tenancy/TenantUnitOfWork.cs)
- [TenantUnitOfWorkMiddleware](../../src/Avila.Api/Tenancy/TenantUnitOfWorkMiddleware.cs)
- [Program.cs](../../src/Avila.Api/Program.cs)
