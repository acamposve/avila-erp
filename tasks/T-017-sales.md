# T-017 — Ventas, precios, reservas y crédito

**Fase:** R2 · **Depende de:** [T-015](T-015-inventory-controls.md), [T-009](T-009-numbering-idempotency.md), [T-010](T-010-configuration.md).

## Trabajo
- Implementar cotización versionada, conversión a pedido, entrega, listas de precios y descuentos aprobados.
- Confirmar pedidos con reserva y crédito concurrente; planificar comisiones/devoluciones con `DEC-019` resuelta antes de aplicar política definitiva.

## Aceptación y evidencia
- Cotización conserva cliente y líneas; descuentos sin aprobación se bloquean; pedidos concurrentes no exceden stock ni crédito.
- Trazabilidad: `US-VEN-001`…`004`, `AC-VEN-01`…`04`; [ventas](../docs/domain/sales.md), [ADR-008](../docs/decisions/ADR-008-concurrency-by-aggregate.md).

## Flujo obligatorio
Crear una rama nueva `feature/t-017-sales` desde `main`. Al terminar y validar, hacer commit Conventional Commits, push y crear un PR con evidencia; solicitar aprobación a **@acamposve**. No aprobar ni fusionar el propio PR.

**Estado actual (2026-12-25):** R2-08 (merged) implementa cotizaciones, pedidos confirmados, reservas de stock, snapshot fiscal de pedido y límite de crédito concurrente por cliente/compañía/moneda. La rama `feature/t-017-sales` (merged en el PR #48) agrega listas de precios con vigencia, asignación cliente-lista, resolución de precio en servidor y aprobación de descuentos; también retira el precio unitario enviado por el cliente en el contrato R2. La revisión posterior ([t-017-post-review.md](../docs/architecture/t-017-post-review.md)) añade la operación administrativa de scopes de compañía, retira `RequiredRole` de la configuración pública y registra `DEC-026`. `DEC-026` fue aprobada e implementada el 2026-12-25: umbrales independientes por moneda, sin conversión FX, con fallo cerrado para descuentos sin regla de su moneda, reglas previas pendientes de configuración, configuración administrativa central y validación ISO 4217 centralizada. Comisiones, entregas, devoluciones comerciales, precios por canal/segmento, descuentos porcentuales y la integración del crédito con CxC siguen pendientes; T-017 es parcial y no se declara `verified`.
