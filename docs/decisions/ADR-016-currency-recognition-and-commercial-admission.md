# ADR-016 — Separación entre reconocimiento ISO 4217 y admisión comercial de monedas

- **Estado:** Propuesto — pendiente de aprobación de Arquitectura.
- **Fecha:** 2026-12-25
- **Decisores propuestos:** Arquitectura, Seguridad.
- **Alcance:** reconocimiento ISO 4217, admisión comercial, aplicación en comandos, idempotencia, lecturas históricas, eventos e importaciones.
- **Relacionado con:** [ADR-004](ADR-004-money-and-rounding.md), [ADR-007](ADR-007-transaction-and-tenant-context.md), [ADR-008](ADR-008-concurrency-by-aggregate.md), [ADR-010](ADR-010-monetary-precision.md), [ADR-011](ADR-011-immutable-audit.md), [ADR-012](ADR-012-identity-sessions.md), [DEC-026](DEC-026-approval-currency-thresholds.md), DEC-024 (propuesta), [T-021](../../tasks/T-021-import-reports.md), DEC-027 (propuesta), DEC-028 (propuesta) y ADR-017 (propuesto).

## 1. Contexto

`CurrencyCode` reconoce los códigos del catálogo ISO 4217 activo y normaliza su sintaxis. Pertenecer al catálogo ISO no significa que una moneda esté admitida para operaciones comerciales nuevas. En particular, `VED` debe seguir reconociéndose para compatibilidad histórica, pero no debe admitirse para nuevas operaciones. `EUR` y las demás monedas reconocidas tampoco están admitidas inicialmente.

La allowlist comercial es global del producto, no configurable por tenant ni por compañía. Una actualización del catálogo ISO no puede agregar monedas a esa allowlist. Las consultas, exportaciones, históricos, consumidores de eventos e importaciones históricas no deben bloquearse por la allowlist.

Las decisiones de producto aplicables a la allowlist están aprobadas. Este ADR define la separación arquitectónica que las implementa, sin reabrir esas decisiones ni modificar DEC-026 o `required_role`. El registro formal de esas decisiones en DEC-027 está propuesto y no se presupone creado.

D1 (ciclo de vida documental), D2 (configuración comercial) y D1-inventario (movimientos de inventario sin nueva exposición) son decisiones funcionales separadas. No se aprueban por este ADR. El modelo de autorización de comandos internos, jobs, actores de sistema y consumidores de eventos se define en ADR-017, que se propone y todavía no existe como documento.

La precisión monetaria y la serialización decimal no forman parte de este ADR. Su seguimiento corresponde a DEC-028, como trabajo separado. La moneda funcional contable depende de DEC-024.

## 2. Decisión

### 2.1 Dos responsabilidades

`CurrencyCode` conserva exclusivamente el reconocimiento ISO y la normalización sintáctica:

- recorta espacios y normaliza a mayúsculas invariantes;
- valida pertenencia al catálogo activo;
- no decide admisión comercial;
- no debe ser el punto donde se persiste o consulta una allowlist.

Se crea `CommercialCurrencyPolicy` para la admisión comercial:

- contiene una allowlist explícita e inmutable;
- la allowlist inicial es exactamente `{VES, USD}`;
- no se deriva del catálogo ISO;
- no se persiste en base de datos, no se siembra y no se configura por tenant ni compañía;
- no depende de tasas de cambio;
- no consulta ni modifica documentos.

`Money` no consulta ni depende de `CommercialCurrencyPolicy`. Debe poder representar importes históricos en monedas no admitidas.

No se introduce un value object `CommercialCurrency` en esta etapa. Un tipo con ese nombre agregaría serialización y contratos sin aportar una garantía distinta de la allowlist central. Tampoco se introduce un tipo `HistoricalCurrency`: la admisión es una condición de la operación en el momento de crearla, no una propiedad permanente del código.

### 2.2 Allowlist, inmutabilidad y no habilitación automática

- La allowlist se define como un literal privado e inmutable en código.
- Se expone únicamente como colección de solo lectura. No existe mutador público.
- No existe endpoint, parámetro, variable de entorno, setting, tabla ni seed que la modifique.
- Cambiar la allowlist exige un cambio de código con revisión y decisión de Producto.
- El catálogo ISO es un insumo de reconocimiento. Agregar un código a List One no lo agrega a la allowlist.
- Si un código reconocido no está en la allowlist, no se admite.
- Si un código admitido dejara de estar reconocido, la operación falla cerrado y la allowlist debe revisarse.
- La política puede apoyarse en `CurrencyCode` para reconocimiento, pero la lista comercial no se construye a partir de `CurrencyCode.RecognizedCodes`.

### 2.3 Errores y normalización

- Código desconocido o no reconocido: se conserva el código de error público del módulo llamador.
- Código reconocido pero no admitido: `CURRENCY_NOT_ADMITTED`.
- La validación de admisión devuelve el código canónico normalizado.
- La distinción entre “desconocido” y “reconocido no admitido” debe ser estable y comprobable.
- Los normalizadores existentes de los módulos pueden seguir usándose para reconocimiento en lecturas y en la preparación de datos. La admisión no se resuelve duplicando listas en los módulos.

### 2.4 Punto de aplicación

La admisión se aplica en la capa de caso de uso del módulo, en el comando que crea una nueva operación comercial independiente. No se aplica en un middleware, interceptor de EF ni restricción SQL.

No se debe aplicar admisión a:

- consultas, listados, kardex, aging, saldos y exportaciones;
- consumidores de eventos y outbox;
- cálculos auxiliares de impuestos y creación de snapshots de cálculo;
- asientos contables derivados;
- lecturas o representaciones de importes históricos;
- procesos que solo consumen o reindexan información existente.

La admisión no debe bloquear el replay idempotente de una operación legítima completada antes de un cambio de política.

Los documentos derivados de documentos existentes y las transiciones de vida de esos documentos no se habilitan por este ADR. Dependen de D1. La configuración comercial no se controla por este ADR; depende de D2. Las operaciones de inventario se rigen por la separación de §2.8 y por D1-inventario.

### 2.5 Orden de validaciones

El orden requerido es:

1. Autenticación.
2. Autorización.
3. Cálculo del fingerprint canónico y búsqueda de una operación previa por `(tenant, operation, key)` en modo solo lectura.
4. Si existe una fila completada y el hash coincide, devolver la respuesta y el estado originales.
5. Si existe una fila completada y el hash no coincide, devolver conflicto.
6. Si existe una operación en progreso, aplicar el tratamiento definido en §2.6.
7. Si no existe operación previa, validar reconocimiento y admisión.
8. Reservar atómicamente la clave.
9. Numeración y demás efectos.
10. Completar la idempotencia y persistir la reserva y los efectos en la misma transacción; después, confirmar.

El fingerprint se calcula mediante canonicalización sintáctica y debe conservar el mismo formato que las filas almacenadas. No ejecuta admisión comercial. Un replay completado no se somete de nuevo a la allowlist.

Un rechazo por moneda no admitida no crea una reserva nueva ni consume numeración. Si la validación falla, se puede realizar una última lectura de idempotencia para capturar una operación que se haya completado durante la validación. Esa lectura reduce la ventana de carrera, pero no garantiza exclusión total.

La reserva y los efectos comparten la transacción del `IUnitOfWork`. El commit ocurre después de completar la fila de idempotencia. No se confirma la reserva antes de los efectos.

### 2.6 Idempotencia y replay

La reserva se inserta con estado `in_progress` en la misma transacción del `IUnitOfWork`, usando la misma conexión y transacción que los efectos. La fila se actualiza a `completed` antes del commit. No se confirma la reserva por anticipado.

El tratamiento de los estados es:

| Estado confirmado | Hash | Resultado |
|---|---|---|
| `completed` | Coincide | Devolver la respuesta y el estado originales; no revalidar admisión |
| `completed` | No coincide | Conflicto `IDEMPOTENCY_KEY_REUSED` |
| `in_progress` | Coincide | Respuesta defensiva de operación en progreso (`IDEMPOTENCY_IN_PROGRESS`); no ejecutar efectos ni crear otra reserva |
| `in_progress` | No coincide | Conflicto `IDEMPOTENCY_KEY_REUSED` |

Una fila `in_progress` confirmada es anómala en el modelo de reserva y efectos en la misma transacción. En el flujo normal la fila no es visible antes del commit, y antes del commit ya fue actualizada a `completed`. Solo podría existir si se confirmara la reserva antes de los efectos, si se omitiera `CompleteAsync` y se confirmara la transacción, o por manipulación externa. La implementación debe tratarla como caso defensivo, no como estado esperado.

Bajo este modelo, una reserva no confirmada no es visible para otra transacción. Una segunda solicitud con la misma clave/operación intenta insertar y espera por el índice único:

- si la primera confirma con estado `completed`, la segunda no inserta y relee la fila; devuelve replay si el hash coincide o conflicto si no coincide;
- si la primera revierte, la segunda puede insertar y ejecutar;
- si la primera queda bloqueada, la segunda espera hasta que la primera termine o hasta que se agote su `lock_timeout`;
- si la espera agota `lock_timeout`, la transacción de la segunda se revierte; no queda reserva de esa segunda solicitud y puede reintentarse con la misma clave;
- no se promete que la segunda observe la reserva no confirmada como `in_progress`.

El estado `in_progress` confirmado no se recupera automáticamente. Este ADR no introduce expiración, job de limpieza ni recuperación de reservas huérfanas. Bajo la reserva transaccional, una caída o un rollback elimina la reserva; introducir expiración solo tendría sentido si se cambiara a una reserva confirmada anticipadamente, lo que requeriría una decisión posterior.

La transacción del `IUnitOfWork` se abre explícitamente con `IsolationLevel.ReadCommitted`, sin depender del valor configurado en el servidor. La relectura posterior al conflicto requiere semántica `READ COMMITTED`. Esta decisión es consistente con ADR-008 y no contradice ADR-007.

El `IUnitOfWork` debe impedir el commit cuando se haya iniciado una reserva de idempotencia y no se haya completado:

- `IdempotencyService` registra la reserva en el `IUnitOfWork` cuando la inserción tiene éxito;
- `CompleteAsync` la marca como completada solo después de que la actualización a `completed` haya tenido éxito;
- `CommitAsync` verifica que no queden reservas pendientes; si quedan, lanza un error de invariante y no confirma;
- una misma unidad de trabajo puede contener más de una reserva; todas deben completarse;
- una reserva que resultó replay no se registra como pendiente;
- no se completa automáticamente una reserva.

El único punto de confirmación admitido es `IUnitOfWork.CommitAsync`. Los comandos y módulos no confirman directamente la `NpgsqlTransaction` subyacente.

Los errores transitorios (`lock_timeout`, deadlock o fallo de serialización) revierten la transacción. No se reintentan dentro de la unidad de trabajo. El reintento se hace en el límite exterior con la misma `Idempotency-Key`, conforme a ADR-007. Si la primera operación confirmó, el reintento resuelve replay; si no confirmó, ejecuta. El código actual no implementa el mapeo de esos errores a conflictos de negocio ni el reintento automático; eso debe verificarse o implementarse.

No existe una garantía absoluta para la carrera entre una validación fallida y una operación que se complete durante la validación. La última lectura de idempotencia reduce esa ventana. No se debe presentar como exclusión total sin una reserva, y no se debe reservar en un rechazo para cerrarla.

### 2.7 Autorización de comandos

Todo comando de escritura que cree o modifique un documento debe recibir un contexto de actor autenticado y autorizado. El comando no puede aceptar datos de actor, tenant o permisos desde el cuerpo, la query o un header.

El modelo concreto para:

- comandos internos;
- actores de usuario frente a actores de sistema;
- jobs y procesos del sistema;
- consumidores de eventos;
- contratos entre módulos;
- reutilización de autorizaciones ya verificadas sin duplicar RBAC;

se define en ADR-017, propuesto y no existente al momento de esta ADR.

Esta ADR no crea roles de usuario nuevos, no incorpora un rol `system` al RBAC de usuarios y no modifica `required_role`. Los servicios internos no pueden confiar en una identidad implícita. Cualquier sobrecarga de comando de escritura sin actor queda prohibida.

### 2.8 Inventario y operaciones derivadas

No se aplica la allowlist de forma indiscriminada a todos los movimientos históricos de inventario. Se distinguen al menos:

- recepción directa;
- recepción derivada de una compra;
- ajuste positivo;
- ajuste negativo;
- transferencia;
- salida;
- ajuste por conteo.

La recepción directa y la recepción derivada de una compra son operaciones distintas. La derivada utiliza un contrato interno con origen verificable y no expone un mecanismo de bypass al cliente. La ruta HTTP de recepción directa no puede invocar la operación derivada.

El módulo dueño del documento de origen verifica la relación y la moneda. No se confía en `SourceType` o `SourceId` enviados por el cliente como prueba de origen. Las operaciones derivadas no se habilitan por esta ADR.

D1-inventario debe decidir de forma independiente qué movimientos históricos de inventario pueden ejecutarse en moneda no admitida. Mientras no se apruebe, no se crea una excepción genérica para todo el módulo y no se aplica la allowlist a las lecturas ni al kardex.

### 2.9 D1, D2 y comportamiento mientras están pendientes

Esta ADR puede aprobarse sin aprobar D1 ni D2. Su objeto es la separación de reconocimiento y admisión y sus reglas de aplicación, no el contenido de esas decisiones funcionales.

D1 debe fijar una lista cerrada de comandos de ciclo de vida permitidos sobre documentos históricos, con origen real verificado. Casos que dependen de D1 incluyen recepción y devolución de compra, notas de crédito y débito, cobros, pagos, ajustes vinculados, borradores legados y transiciones de estado sobre documentos existentes. No se implementan hasta su aprobación.

D2 debe decidir por separado la configuración comercial: listas de precios, sus ítems, asignaciones a clientes, límites de crédito, moneda predeterminada de proveedores y reglas de aprobación. La moneda funcional contable queda fuera y depende de DEC-024. Mientras D2 no se apruebe, la configuración conserva el comportamiento actual de reconocimiento ISO y no se le aplica la allowlist.

Mientras D1 no esté aprobada:

- no existe excepción de ciclo de vida para monedas no admitidas;
- los comandos que crean documentos derivados no se habilitan para monedas no admitidas;
- las lecturas, exportaciones y consumidores de eventos siguen fuera de la allowlist;
- no se debe implementar una versión parcial que deje rutas de ciclo de vida aceptando monedas no admitidas.

D1-inventario debe aprobarse de forma independiente. Sin esa aprobación no se habilitan movimientos históricos de inventario en moneda no admitida.

### 2.10 Persistencia y compatibilidad

- No se crea una tabla de monedas, una tabla de allowlist ni un catálogo SQL de admisión.
- No se agrega una restricción SQL de allowlist.
- La allowlist no se persiste ni se versiona en base de datos.
- No se reescriben documentos históricos.
- No se convierte `VED` a `VES`.
- No se aplican tasas de cambio ni redenominaciones automáticas.
- No se modifica el esquema para esta política.
- No se implementa precisión monetaria ni serialización decimal en este trabajo.
- No se modifica DEC-026.
- No se modifica `required_role`.

### 2.11 Fuera de alcance

- Precisión monetaria y DEC-028.
- Moneda funcional y DEC-024.
- Conversión FX y redenominación.
- Segmentación por tenant o compañía.
- Configuración runtime de la allowlist.
- Ampliación de la allowlist.
- D1, D2 y D1-inventario.
- Modelo concreto de autorización interna, que corresponde a ADR-017.
- Cambios de RBAC de usuarios o de `required_role`.

## 3. Consecuencias

- La política comercial se mantiene en código y requiere revisión para cambiar.
- Los documentos históricos no se revalidan por una lista comercial.
- Los errores de moneda desconocida conservan los contratos actuales.
- Los consumidores de eventos no dependen de la allowlist.
- La implementación completa no puede considerarse cerrada mientras D1 y D2 estén pendientes.
- La garantía de no bypass por jobs o servicios internos depende de ADR-017.
- La compatibilidad del replay depende de la búsqueda previa, la reserva atómica y las condiciones de aislamiento verificadas.
- La política no implementa FX, contabilidad multimoneda ni precisión.

## 4. Alternativas descartadas

- Restricción SQL de allowlist: impide históricos y obliga a migrar por cada cambio de política.
- Interceptor de EF o middleware: no distingue documento nuevo, documento derivado, evento o importación, y puede bloquear lecturas.
- Validación solo en el endpoint: no protege comandos internos, jobs ni rutas legadas.
- `SupportedCurrency` o value object `CommercialCurrency`: ambigüedad conceptual o cambio innecesario de contratos y serialización.
- Flag de bypass enviado por el cliente: permitiría fabricar una operación histórica.
- Usar un rol `system` dentro de `SessionPrincipal`: confunde identidad de usuario con autorización de servicio y contradice el modelo de roles.
- Persistir la allowlist por tenant o compañía: contradice la decisión de producto.

## 5. Verificación

Debe existir evidencia de:

- allowlist exacta `{VES, USD}`, inmutable y distinta del catálogo ISO;
- códigos reconocidos no admitidos y códigos desconocidos con errores distintos;
- actualización del catálogo ISO sin cambio de allowlist;
- lecturas, exportaciones y consumidores de eventos con `VED` sin bloqueo;
- intentos de creación de operaciones no admitidas sin reserva de idempotencia ni consumo de numeración;
- replay completado antes de un cambio de política;
- carreras de idempotencia resueltas con una sola ejecución;
- estado en progreso, conflicto de hash y rollback;
- orden autorización → idempotencia → moneda → reserva;
- `CommitAsync` rechazado si queda una reserva de idempotencia incompleta;
- múltiples reservas pendientes en una misma unidad de trabajo;
- ausencia de commits directos de la transacción cruda fuera del UoW;
- apertura explícita de la transacción con `READ COMMITTED`;
- tratamiento de `lock_timeout`, deadlock y fallo de serialización en el límite exterior;
- comandos de escritura sin contexto de actor rechazados;
- separación entre recepción directa y recepción derivada de compra;
- ausencia de cambios en `required_role`, DEC-026 y esquema.

## 6. Dependencias

- ADR-004 y ADR-010: dinero, redondeo y precisión. Esta ADR no los modifica.
- ADR-007: unidad de trabajo, tenant y transacción. Esta ADR no cambia ese modelo.
- ADR-008: concurrencia por agregado. Su §2.7 se corrige mediante la enmienda de idempotencia derivada de esta ADR.
- ADR-011: auditoría de actores y operaciones. Los actores de sistema deben ser auditables.
- ADR-012: sesiones y roles de usuario. Esta ADR no crea un rol de sistema dentro de ese modelo.
- [DEC-026](DEC-026-approval-currency-thresholds.md): umbrales por moneda; se conserva sin cambios.
- DEC-024 (propuesta): moneda funcional; fuera de esta política.
- [T-021](../../tasks/T-021-import-reports.md): importación y reconciliación histórica; debe usar reconocimiento, no admisión.
- DEC-027 (propuesta documental): registro formal de las decisiones de producto sobre la allowlist.
- DEC-028 (propuesta): precisión monetaria, trabajo separado.
- ADR-017 (propuesto, todavía no creado): modelo concreto de autorización interna, jobs y actores de sistema.
- [T-038](../../tasks/T-038-idempotency-commit-guard.md): registro de implementación pendiente del guard de `CompleteAsync`, timeouts y reintentos; no ejecutada.

## 7. Estado de aprobación

Esta ADR puede aprobarse como base arquitectónica sin aprobar D1 ni D2. La implementación de los casos dependientes de D1, D2 o D1-inventario no queda autorizada por esta ADR. El modelo de autorización interna no queda aprobado por esta ADR; depende de ADR-017.
