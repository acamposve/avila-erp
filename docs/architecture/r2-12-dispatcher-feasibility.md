# R2-12 — Verificación técnica del despacho en proceso (ADR-014)

**Estado:** diagnóstico documental; no implementa código, no modifica ADR-009 y no aprueba ADR-014/ADR-015.
**Fecha:** 2026-12-25
**Base:** `512d25a` (`main`, con PR #46 merged)
**Alcance:** comprobar si el despacho síncrono propuesto en ADR-014 es implementable con la infraestructura actual de `Platform`, `Application` y los módulos.

## 1. Veredicto

La infraestructura transaccional actual **sí sostiene** la parte de atomicidad del diseño: existe una única conexión y transacción por caso de uso, los `DbContext` de los módulos se enlistan en la misma transacción y ningún módulo ejecuta commits independientes.

La infraestructura de eventos **no existe**. No hay eventos de dominio tipados, publicador, dispatcher, registry de handlers ni registro de handlers en el punto de composición. Además, la interfaz `IUnitOfWork` expone `CommitAsync`/`RollbackAsync` a todos sus consumidores, por lo que hoy no hay garantía estructural de que un handler no haga commit por su cuenta.

**Conclusión:** ADR-014 es viable sobre la base transaccional actual, pero **no puede implementarse sin cambios adicionales** en `Avila.Platform` y en el punto de composición de `Avila.Api`; la ruta recomendada no requiere cambios en `Avila.Application`. Esos cambios constituyen una decisión arquitectónica adicional y se proponen en [ADR-015](../decisions/ADR-015-in-process-domain-events.md), pendiente de aprobación.

## 2. Evidencia de la infraestructura actual

### 2.1 Unidad de trabajo compartida

| Evidencia | Ubicación | Comprobación |
|---|---|---|
| `IUnitOfWork` expone una conexión, una transacción, `OptionsFor<T>`, `Enlist` y commit/rollback | [TenantUnitOfWork.cs](../../src/Avila.Platform/Tenancy/TenantUnitOfWork.cs) (`IUnitOfWork`, líneas 6–17) | La interfaz permite compartir la transacción, pero también expone `CommitAsync`/`RollbackAsync` a cualquier consumidor |
| `TenantUnitOfWork.BeginAsync` abre conexión y transacción y fija el tenant con `set_config` transaccional | [TenantUnitOfWork.cs](../../src/Avila.Platform/Tenancy/TenantUnitOfWork.cs) (líneas 48–61) | Una UoW = una conexión + una transacción |
| `OptionsFor<T>` usa la misma conexión | [TenantUnitOfWork.cs](../../src/Avila.Platform/Tenancy/TenantUnitOfWork.cs) (líneas 63–70) | Los contextos de distintos esquemas pueden compartir la transacción |
| `Enlist` ejecuta `context.Database.UseTransaction(_transaction)` | [TenantUnitOfWork.cs](../../src/Avila.Platform/Tenancy/TenantUnitOfWork.cs) (líneas 72–75) | Un `DbContext` de cualquier módulo puede participar en la transacción existente |
| `DisposeAsync` hace rollback si no hubo commit | [TenantUnitOfWork.cs](../../src/Avila.Platform/Tenancy/TenantUnitOfWork.cs) (líneas 88–99) | El dueño de la UoW conserva la responsabilidad de cierre |

### 2.2 Propiedad de la transacción en los puntos de entrada

- En HTTP, [TenantUnitOfWorkMiddleware.cs](../../src/Avila.Api/Tenancy/TenantUnitOfWorkMiddleware.cs) crea la UoW, la guarda en `HttpContext.Items` (línea 38) y hace commit o rollback al finalizar la petición (líneas 46–55).
- En jobs, [TenantJobRunner.cs](../../src/Avila.Platform/Jobs/TenantJobRunner.cs) crea la UoW por tenant y hace commit solo después de `job.ExecuteAsync` (líneas 87–99).
- En servicios de aplicación, [SalesFlowService.cs](../../src/Avila.Application/SalesFlowService.cs) crea la UoW (línea 69), llama a varios módulos y hace un único commit (línea 166).
- La UoW **no está registrada en el contenedor DI**; los endpoints la obtienen de `HttpContext.Items` (por ejemplo, [SalesEndpoints.cs](../../src/Avila.Api/Sales/SalesEndpoints.cs), línea 229). Cualquier dispatcher debe recibirla como parámetro; no hay estado ambiental de transacción que resolver.

### 2.3 Los contextos de módulo se enlistan, no crean transacciones

Los módulos crean sus contextos con `OptionsFor<T>` y llaman a `Enlist`; por ejemplo:

- [FiscalBillingModule.cs](../../src/Modules/Billing/Avila.Modules.Billing/FiscalBillingModule.cs), `Context` en líneas 754–759.
- [LedgerModule.cs](../../src/Modules/Ledger/Avila.Modules.Ledger/LedgerModule.cs), `Context` en líneas 1015–1020.

Todos los contextos de módulos y `PlatformDbContext` configuran `Database.AutoTransactionBehavior = AutoTransactionBehavior.Never` (por ejemplo, [BillingDbContext.cs](../../src/Modules/Billing/Avila.Modules.Billing/BillingDbContext.cs), línea 249; [LedgerDbContext.cs](../../src/Modules/Ledger/Avila.Modules.Ledger/LedgerDbContext.cs), línea 83), de modo que `SaveChanges` no abre ni confirma una transacción propia.

Una búsqueda directa en `src/Modules` no encontró llamadas a `CommitAsync`, `RollbackAsync`, `BeginTransaction` ni creación de `NpgsqlConnection`. Los módulos solo usan `unitOfWork.Connection`/`unitOfWork.Transaction` para SQL de bloqueo o consultas dentro de la transacción ya abierta.

### 2.4 La transacción ya se comparte entre módulos

`SalesFlowService` ejecuta en una sola UoW operaciones de Administration, Inventory, Sales y Billing y confirma al final ([SalesFlowService.cs](../../src/Avila.Application/SalesFlowService.cs), líneas 69, 93, 102, 107, 117, 131 y 166). La prueba [SalesFlowTests.cs](../../tests/Avila.ProductionTests/SalesFlowTests.cs) verifica después del commit filas en `admin.companies`, `admin.parties`, `inventory.items`, `sales.quotes`, `sales.orders` y `billing.invoice_drafts`.

La prueba [TransactionRollbackTests.cs](../../tests/Avila.IntegrationTests/TransactionRollbackTests.cs) cubre rollback de dos contextos, pero pertenece al spike (`Avila.Spike`), no a la infraestructura de producción. No hay todavía una prueba de producción que fuerce un fallo de Ledger y compruebe el rollback conjunto de Billing/CxC/outbox.

## 3. Qué falta actualmente para el dispatcher

1. **No hay eventos de dominio tipados.** Los eventos actuales son escrituras de outbox con payload anónimo; por ejemplo, `billing.invoice.issued` en [FiscalBillingModule.cs](../../src/Modules/Billing/Avila.Modules.Billing/FiscalBillingModule.cs), líneas 212–216. No hay clases de evento en `.Contracts` ni una interfaz de evento.
2. **No hay publicador ni dispatcher.** Cualquier búsqueda de `IDomainEventPublisher`, `IDomainEventHandler` o dispatcher no encuentra implementación.
3. **No hay registry de handlers ni registro en composición.** [Program.cs](../../src/Avila.Api/Program.cs) registra módulos y servicios, pero no handlers de eventos (líneas 37–47). Los handlers no existen.
4. **Los consumidores de outbox son comandos explícitos.** CxC y CxP leen el outbox mediante `ConsumeOutboxEventAsync` (por ejemplo, [ReceivablesModule.cs](../../src/Modules/Billing/Avila.Modules.Billing/ReceivablesModule.cs), línea 20; [PayablesModule.cs](../../src/Modules/Purchasing/Avila.Modules.Purchasing/PayablesModule.cs)). No hay worker de posting ni entrega automática.
5. **`IUnitOfWork` expone la autoridad de commit.** Si un handler recibe la UoW completa, puede llamar a `CommitAsync` o `RollbackAsync` y romper la atomicidad del origen. La restricción no existe en el contrato actual.
6. **Los servicios de Platform que un handler necesita también reciben `IUnitOfWork`.** Ejemplos: [AuditService.cs](../../src/Avila.Platform/Authorization/AuditService.cs) y [OutboxWriter.cs](../../src/Avila.Platform/Outbox/OutboxWriter.cs). Una interfaz de participante requiere overloads o adaptaciones. Además, `AuditService` usa `unitOfWork.Connection`/`Transaction` para el bloqueo asesor del hash chain (líneas 37–39) y Ledger usa lo mismo en `LockSourceAsync` (líneas 1027–1032); el participante debe exponer una operación de bloqueo o esos usos deben adaptarse.
7. **El payload de la factura no es suficiente para impuestos por componente.** El evento actual contiene el `InvoiceDto` (total de impuesto agregado); el desglose por regla/componente vive en el snapshot (`TaxSnapshotDto` en [TaxContracts.cs](../../src/Modules/Billing/Avila.Modules.Billing.Contracts/TaxContracts.cs)). Un handler que consulte `IBillingModule` para obtenerlo puede introducir un ciclo de DI si Billing inyecta el publicador.

## 4. Riesgos que el diseño debe resolver

### 4.1 Autoridad de commit

El dueño de la UoW es el middleware, el job runner o el servicio de aplicación. El dispatcher y sus handlers **no deben** tener acceso a `CommitAsync`/`RollbackAsync`. La alternativa de pasar `IUnitOfWork` completa es más simple pero solo garantiza el comportamiento por convención y revisión, no por contrato. Se recomienda una interfaz de participante transaccional sin commit (ADR-015).

### 4.2 Dependencias circulares

- **Grafo de proyectos:** los módulos referencian `Platform`, `SharedKernel`, sus propios `Contracts` y, en algunos casos, contratos de otros módulos. Ningún módulo referencia `Ledger`; Ledger referencia `Administration.Contracts` ([Avila.Modules.Ledger.csproj](../../src/Modules/Ledger/Avila.Modules.Ledger/Avila.Modules.Ledger.csproj), líneas 4–7). Agregar referencias de Ledger a `Billing.Contracts`/`Purchasing.Contracts` para sus handlers no crea un ciclo de proyectos, porque esos contratos no referencian Ledger.
- **Grafo DI:** si Billing/Purchasing inyecta un publicador que resuelve handlers, y un handler de Ledger depende de `IBillingModule`/`IPurchasingModule`, se forma el ciclo `Billing → publicador → handler → IBillingModule → Billing`. Debe evitarse que el handler dependa de la implementación del módulo de origen. La vía recomendada es un evento autocontenido o un contrato de lectura sin ciclo; el evento actual de factura no cumple esa condición para el desglose de impuestos.
- **Boundary tests:** [ModuleBoundaryTests.cs](../../tests/Avila.ProductionTests/ModuleBoundaryTests.cs) no incluye Ledger, Purchasing ni Payables. Al incorporar handlers y referencias a contratos, la prueba debe cubrir esos módulos y la dirección de dependencias.

### 4.3 Momento del despacho

El middleware confirma la UoW después de `_next` y solo si el estado HTTP es 2xx/3xx ([TenantUnitOfWorkMiddleware.cs](../../src/Avila.Api/Tenancy/TenantUnitOfWorkMiddleware.cs), líneas 44–56). Si el despacho se hiciera en ese middleware después de `_next`, la respuesta ya podría estar escrita y un fallo del posting llegaría tarde. El despacho debe ejecutarse **dentro del caso de uso de origen**, después de persistir el documento y antes de retornar, para que una excepción del handler aborte la respuesta y provoque rollback.

### 4.4 UoW explícita y lifetimes

La UoW no está en DI y no hay contexto ambiental. El dispatcher debe recibir la UoW/participante como parámetro. Los handlers deberán ser servicios scoped resueltos en el punto de composición, no singletons; el `IUnitOfWorkFactory` ya está registrado como singleton ([TenancyServiceCollectionExtensions.cs](../../src/Avila.Api/Tenancy/TenancyServiceCollectionExtensions.cs)), pero no debe capturar servicios scoped.

### 4.5 Transacciones independientes existentes

Algunos servicios de Platform abren su propia UoW o conexión y hacen commit independiente:

- [SecurityAuditWriter.cs](../../src/Avila.Platform/Authorization/SecurityAuditWriter.cs) (líneas 38 y 68).
- [ExportAuditWriter.cs](../../src/Avila.Platform/Exporting/ExportAuditWriter.cs) (líneas 31 y 53).
- [IdentityService.cs](../../src/Avila.Platform/Identity/IdentityService.cs) (transacción propia en línea 117).
- `TenantLifecycleStore` y `PlatformTenantProvisioner` también crean conexión/transacción propias.

Estos servicios son correctos para auditoría de denegaciones, exportaciones, identidad y aprovisionamiento, donde el efecto debe sobrevivir al rollback. **No deben usarse en el camino de posting**: el handler debe usar `AuditService` con la misma transacción y no un writer independiente.

### 4.6 Cobertura de pruebas

Falta una prueba de producción que force un fallo del handler o del posting y verifique que Billing, CxC/CxP, numeración, outbox y asiento se revierten juntos. También faltan pruebas de:
- doble despacho del mismo evento;
- consumidor de outbox que no crea asientos;
- handler que no puede hacer commit (si se adopta el participante);
- ausencia de ciclos DI y de referencias de Billing/Purchasing a Ledger.

## 5. Cambios requeridos para implementar ADR-014

| Ámbito | Cambio requerido | Decisión |
|---|---|---|
| Platform | Agregar contratos de evento de dominio, publicador, handler y dispatcher en proceso, sin framework externo | ADR-015 (propuesto) |
| Platform | Agregar `ITransactionParticipant` (o equivalente) con `TenantId`, `OptionsFor<T>`, `Enlist` y bloqueo asesor, sin commit/rollback ni acceso directo a la transacción; la UoW lo expone y el dispatcher lo pasa al handler | ADR-015 (propuesto) |
| Platform | Adaptar servicios usados por handlers (`AuditService`, `OutboxWriter`, numeración/idempotencia cuando aplique) para aceptar el participante o exponer overloads | ADR-015 (propuesto) |
| Módulos de origen | Definir eventos tipados en `.Contracts`; publicarlos dentro del caso de uso, después de persistir y antes de retornar; incluir datos inmutables suficientes (impuestos por componente, monedas/rates) en el evento | ADR-015 (propuesto) |
| Ledger | Implementar handlers de posting que consuman el evento, resuelvan reglas/cuentas y creen el asiento sin commit | ADR-014 + ADR-015 |
| API / composición | Registrar publicador y handlers; validar que cada evento crítico tenga handler; no inyectar handler en el módulo de origen | ADR-015 (propuesto) |
| Application | No requiere cambios para la ruta de dispatcher en Platform. La orquestación en Application es una alternativa que sí requeriría cambios y decisión adicional | Pendiente de decisión si se elige la alternativa |

`Avila.Application` referencia actualmente solo contratos de Administration, Inventory, Sales y Billing ([Avila.Application.csproj](../../src/Avila.Application/Avila.Application.csproj)); no referencia Ledger ni Purchasing. La ruta recomendada no modifica esa composición.

## 6. Decisión arquitectónica

Se propone **[ADR-015 — Eventos de dominio en proceso y participación transaccional de handlers](../decisions/ADR-015-in-process-domain-events.md)** como decisión arquitectónica adicional, en estado **Propuesto**. ADR-014 sigue siendo necesario para la frontera posting/outbox; ADR-015 concreta la infraestructura que ADR-014 necesita. Ninguno de los dos está aprobado.

R2-12A no depende de ADR-015 ni de ADR-014. R2-12B depende de ADR-014, ADR-015 y, para el posting de FX, DEC-022. La implementación de la infraestructura de eventos no forma parte de esta propuesta documental.
