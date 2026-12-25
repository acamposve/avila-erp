# Compras — implementación R2-06

**Alcance:** R2-06 (proveedores, órdenes, recepciones, devoluciones y hooks de CxP/costo)
**Estado:** Merged (R2-06); parcial · **Factura de compra y tres vías:** pendientes

## 1. Límites del módulo

Purchasing posee proveedores, órdenes de compra, recepciones de mercancía (GRN), devoluciones al proveedor y los hooks de CxP/costo. No escribe tablas de Inventario: solicita recepciones y salidas a través de `IInventoryModule`. No calcula impuestos por su cuenta: usa el motor R2-05 mediante `IBillingModule`.

## 2. Flujo implementado

1. Crear proveedor.
2. Crear orden de compra con líneas, UoM de compra, impuestos seleccionados y snapshot fiscal.
3. Aprobar o rechazar la orden mediante `ApprovalService` cuando el umbral configurado para la moneda de la orden lo requiera; no se usa conversión FX. La regla se configura en la vía central de Administration ([approval-rule-administration.md](approval-rule-administration.md)).
4. Postear una recepción total o parcial:
   - bloquea la orden para serializar recepciones;
   - valida que no se exceda la cantidad ordenada;
   - convierte la UoM de compra a la UoM base del artículo usando la conversión vigente y guarda el factor en la línea;
   - genera una recepción de stock por `IInventoryModule`, con lote opcional, costo unitario base y kardex;
   - emite `purchasing.goods-receipt.posted` con el hook de CxP y costo.
5. Postear una devolución al proveedor:
   - valida que no exceda lo recibido y no devuelto;
   - emite una salida de stock compensatoria;
   - registra el monto de reversión para CxP y emite `purchasing.purchase-return.posted`.

## 3. Inmutabilidad y correcciones

- La recepción y la devolución publicadas son documentos append-only; se corrigen con documentos compensatorios.
- Las líneas de recepción solo admiten el contador de cantidad devuelta; el resto del documento no se edita.
- Las órdenes de compra no tienen comando de edición de contenido; la aprobación y el estado de recepción son transiciones controladas.
- El snapshot de impuesto de la orden es el de R2-05; no se recalcula al recibir.

## 4. Hooks de CxP y costo

Los eventos de outbox incluyen:

- proveedor, orden y recepción/devolución;
- monto y moneda para CxP;
- líneas con artículo, lote, cantidad base, costo unitario base y costo total de stock.

R2-07 consume estos hooks para construir CxP (ver [payables-engine.md](payables-engine.md)). Las compras de servicios, la factura de compra, la validación de tres vías, landed costs y diferencias cambiarias quedan fuera de R2-06.

## 5. Impuestos y decisiones abiertas

La orden de compra captura un snapshot R2-05 por sus líneas. El estado de validación de las reglas sigue siendo `PENDIENTE DE VALIDACIÓN LEGAL / CONTABLE`; no se resuelven `DEC-002`, `DEC-004`, `DEC-006`, `DEC-007` ni `DEC-021`. No hay retenciones ni reglas fiscales específicas de compras implementadas.

## 6. Seguridad

- RLS forzada en las siete tablas de Purchasing.
- Registro en `platform.rls_policy_registry`.
- Grants append-only para recepciones y devoluciones.
- Idempotencia por clave de operación y por origen; bloqueo pesimista de la orden para evitar recepciones concurrentes que excedan lo ordenado.
- Permisos `purchasing.read` y `purchasing.manage`; la aprobación usa `administration.approval.manage`.
