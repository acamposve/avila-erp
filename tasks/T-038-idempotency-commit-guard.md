# T-038 — Endurecimiento de idempotencia en el UoW y timeouts

**Fase:** Transversal — Plataforma · **Depende de:** [T-009](T-009-numbering-idempotency.md), [ADR-016](../docs/decisions/ADR-016-currency-recognition-and-commercial-admission.md) (propuesto), [ADR-007](../docs/decisions/ADR-007-transaction-and-tenant-context.md), [ADR-008](../docs/decisions/ADR-008-concurrency-by-aggregate.md).

## Trabajo
- Implementar el guard estructural de `CompleteAsync` en `TenantUnitOfWork`: registrar las reservas de idempotencia iniciadas, marcar las completadas y rechazar el commit si queda alguna pendiente.
- Soportar múltiples reservas pendientes dentro de una misma unidad de trabajo.
- Impedir que una transacción confirme una reserva de idempotencia iniciada y no completada.
- Agregar pruebas de rollback, reservas múltiples, replay y commits fallidos.
- Agregar una prueba de arquitectura que impida commits directos de la transacción cruda fuera del UoW.
- Abrir explícitamente las transacciones del UoW con `READ COMMITTED`, sin depender del default del servidor.
- Alinear `lock_timeout` y `statement_timeout` con ADR-007 y mapear los errores transitorios a conflictos de negocio.
- Implementar el reintento en el límite exterior para deadlock, serialización y timeout de bloqueo, usando la misma `Idempotency-Key`.

## Aceptación y evidencia
- Un `BeginAsync` sin `CompleteAsync` seguido de commit no confirma la fila, no persiste efectos y revierte; cubierto también en `SalesFlowService` y `TenantJobRunner`.
- Varias reservas en una misma UoW se rastrean por identificador; el commit falla hasta que todas estén completas.
- Un replay no deja una reserva pendiente y un rollback no deja fila ni efectos.
- La suite de arquitectura falla si aparece un commit directo de `NpgsqlTransaction` fuera de `TenantUnitOfWork` y de la infraestructura autorizada.
- Los timeouts y errores transitorios tienen un tratamiento verificable y el reintento exterior conserva la misma clave.
- No se introduce expiración, recuperación de reservas huérfanas ni commit anticipado.
- Trazabilidad: [ADR-016](../docs/decisions/ADR-016-currency-recognition-and-commercial-admission.md), [ADR-007](../docs/decisions/ADR-007-transaction-and-tenant-context.md), [ADR-008](../docs/decisions/ADR-008-concurrency-by-aggregate.md), T-009.

## Flujo obligatorio
Crear una rama nueva `feature/t-038-idempotency-commit-guard` desde `main`. Al terminar y validar, hacer commit Conventional Commits, push y crear un PR con evidencia; solicitar aprobación a **@acamposve**. No aprobar ni fusionar el propio PR.

**Estado actual (2026-12-25):** no iniciada. No ejecutar el guard, los cambios de timeout ni los reintentos hasta que la enmienda de ADR-008 y ADR-016 estén aprobadas.
