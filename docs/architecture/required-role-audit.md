# Auditoría de `platform.approval_rules.required_role`

**Fecha:** 2026-12-25
**Estado:** auditoría completada; no se modificó el campo ni se ejecutó una migración destructiva
**Contexto:** revisión post-T-017 y DEC-026

## 1. Pregunta

¿`platform.approval_rules.required_role` tiene una función real en la autorización de aprobaciones o es un campo redundante que debe retirarse?

## 2. Evidencia

### Código y consultas

- El campo solo aparece en el modelo y el mapeo de persistencia: `ApprovalRule.RequiredRole` y `PlatformDbContext` (`src/Avila.Platform/Persistence/PlatformDbContext.cs`).
- No existe ninguna consulta, escritura, condición, proyección ni comparación que lea `RequiredRole` para autorizar una solicitud, aprobar, rechazar, evaluar un umbral o configurar una regla.
- `ApprovalService.DecideAsync` autoriza con `Permissions.AdministrationApprovalManage` y rechaza la autoaprobación. `ConfigureRuleAsync` usa el mismo permiso y ya no acepta un rol requerido. `RequestAsync` registra la solicitud; los módulos que lo invocan aplican sus propios permisos de comando.
- El histórico confirma el origen: el campo se guardaba y auditaba desde T-010 (`3a45710`), pero nunca participó en una decisión. En la revisión post-T-017 (`88fc6ce`) se retiró de la configuración pública de descuentos y de la configuración de reglas.
- La entidad conserva el valor por defecto `"owner"`, por lo que las inserciones nuevas siguen escribiendo ese valor en una columna `NOT NULL`; ese dato no se lee para autorizar.

### Contrato y consumidores

- No existe un endpoint de solicitudes de aprobación. La superficie pública de reglas (`GET/PUT /api/v1/administration/approval-rules`) usa `ApprovalRuleDto`, que no expone `required_role`; la configuración tampoco lo acepta.
- No hay consumidores en módulos, `Contracts`, pruebas, scripts ni configuración del repositorio. Los únicos usos técnicos son la entidad, el mapeo, las migraciones históricas y los snapshots generados por EF.
- No se puede descartar un consumidor externo que acceda directamente a la base de datos; no hay evidencia en el repositorio de uno. Antes de una eliminación definitiva debe confirmarse con el responsable de operaciones y con una revisión de consumidores SQL/reportes.

### Datos existentes

- La migración original creó `required_role` como `character varying(32) NOT NULL` sin valor por defecto.
- El valor almacenado en reglas históricas puede ser `owner` u otro valor, pero no participa en ninguna decisión. La migración de DEC-026 solo añade un comentario al campo; no lo borra ni lo reescribe.
- Las reglas pendientes de moneda quedan inactivas por DEC-026, independientemente de `required_role`.

### Autorización efectiva

La autorización de aprobaciones depende de RBAC y de la segregación de funciones:

- administrar o decidir requiere `administration.approval.manage`;
- el solicitante no puede decidir su propia solicitud;
- solicitar una aprobación está acotado por los permisos del comando que la origina (por ejemplo `sales.quote.create` para una cotización o `purchasing.manage` para una orden de compra);
- el alcance de compañía, cuando aplica, se valida en el módulo correspondiente.

`required_role` no es un permiso RBAC y no debe confundirse con los permisos necesarios para solicitar, decidir o administrar aprobaciones.

## 3. Conclusión

**Opción B: el campo es redundante y la autorización efectiva debe depender exclusivamente de RBAC.**

No se recomienda conservarlo como segunda política de permisos: introduciría una fuente de verdad paralela a `administration.approval.manage`, potencialmente contradictoria y difícil de auditar. Tampoco debe reutilizarse para expresar un rol aprobador; eso corresponde al modelo de permisos y roles.

El campo se mantiene en esta tarea porque su eliminación es una migración destructiva que no fue autorizada. La configuración pública y la lógica de autorización ya no lo utilizan.

## 4. Propuesta de migración futura (no ejecutada)

No se creó ni ejecutó ninguna migración destructiva. Propuesta para una tarea posterior, con autorización explícita del responsable del proyecto:

1. **Fase 1 — dejar de escribir el campo sin romper versiones desplegadas.** Remover `RequiredRole` de la entidad y del mapeo de EF y añadir un valor por defecto en la columna existente con una migración expand/contract:
   ```sql
   ALTER TABLE platform.approval_rules
       ALTER COLUMN required_role SET DEFAULT 'owner';
   ```
   La columna se conserva. Las inserciones de la versión nueva omiten el campo y la base aplica el valor por defecto; las versiones antiguas que aún lo escriben siguen funcionando.

2. **Fase 2 — retirar la columna.** Después de confirmar que no hay consumidores externos ni versiones antiguas activas:
   ```sql
   ALTER TABLE platform.approval_rules
       DROP COLUMN required_role;
   ```
   La migración de EF deberá eliminar el mapeo y generar el `DROP COLUMN` en una migración nueva. El `Down` solo puede restaurar la columna vacía o con valor por defecto; no recupera los valores históricos.

### Consecuencias

- No cambia el comportamiento de autorización: el campo no se usa.
- No cambia el contrato HTTP: el campo ya está retirado de la configuración pública.
- Se elimina una columna histórica sin valor funcional; los datos de la columna se pierden en la Fase 2.
- La Fase 2 debe coordinarse con respaldos, ventana de despliegue y una comunicación explícita; no debe ejecutarse en entornos compartidos sin autorización.
- Si se necesita restringir quién aprueba según un rol, debe modelarse con RBAC y pruebas de autorización, no reactivando `required_role`.

## 5. Referencias

- [DEC-026](../decisions/DEC-026-approval-currency-thresholds.md)
- [Revisión post-T-017](t-017-post-review.md)
- [Seguridad](security.md)
- [Modelo del dominio: Administración](../domain/administration.md)
