# Decisiones de arquitectura y decisiones abiertas

**Versión:** 1.7 · **Fecha:** 2026-11-08 · **Actualización:** 2026-12-25

## 1. Architecture Decision Records (ADR)

| ADR | Título | Estado | Impacto |
|---|---|---|---|
| [ADR-001](ADR-001-modular-monolith.md) | Monolito modular como estilo arquitectónico | Aceptado | Estructura de todo el backend |
| [ADR-002](ADR-002-postgresql.md) | PostgreSQL como base de datos | Aceptado | Persistencia, RLS, operación |
| [ADR-003](ADR-003-multi-tenancy.md) | Multi-tenancy compartido con `tenant_id` + RLS | Aceptado | Aislamiento y modelo de datos |
| [ADR-004](ADR-004-money-and-rounding.md) | Dinero, moneda y redondeo | Aceptado | Cálculos fiscales, contables y de inventario |
| [ADR-005](ADR-005-transactional-outbox.md) | Transactional outbox e inbox | Aceptado | Eventos, integraciones y confiabilidad |
| [ADR-006](ADR-006-document-numbering.md) | Numeración documental segura y concurrente | Aceptado | Comprobantes fiscales y documentos internos |
| [ADR-007](ADR-007-transaction-and-tenant-context.md) | Modelo transaccional y contexto de tenant | Aceptado técnicamente (2026-11-08) | UoW, pooling, RLS de negocio y `platform` |
| [ADR-008](ADR-008-concurrency-by-aggregate.md) | Concurrencia por agregado | Aceptado técnicamente (2026-11-08); enmienda de idempotencia 2026-12-25 propuesta (§9) | Stock, pagos, crédito, numeración, cierre |
| [ADR-009](ADR-009-accounting-and-cutover.md) | Contabilización y cutover R2→R3 | Aceptado técnicamente; validación contable pendiente | Posting, outbox, apertura y conciliación |
| [ADR-010](ADR-010-monetary-precision.md) | Precisión monetaria y multimoneda | Aceptado; complementa ADR-004 | Importes, tasas, redondeo y moneda base/transaccional |
| [ADR-011](ADR-011-immutable-audit.md) | Auditoría inmutable, consulta y retención | Aceptado | Hash chain, auditoría, exportación y retención |
| [ADR-012](ADR-012-identity-sessions.md) | Sesiones, MFA y recuperación de identidad | Aceptado | Sesiones opacas, MFA obligatorio y step-up |
| [ADR-013](ADR-013-topology-operations.md) | Topología, operación y telemetría | Aceptado | DigitalOcean/nyc3, read-replica readiness, OTel/Prometheus |
| [ADR-014](ADR-014-accounting-posting-and-outbox.md) | Frontera del posting contable y el outbox (aclaración de ADR-009) | **Propuesto — pendiente de aprobación** | Posting síncrono, outbox post-commit, R2-12B |
| [ADR-015](ADR-015-in-process-domain-events.md) | Eventos de dominio en proceso y participación transaccional de handlers | **Propuesto — pendiente de aprobación** | Infraestructura del dispatcher, participante sin commit, R2-12B |
| [ADR-016](ADR-016-currency-recognition-and-commercial-admission.md) | Separación entre reconocimiento ISO 4217 y admisión comercial de monedas | **Propuesto — pendiente de aprobación** | Reconocimiento vs. admisión; allowlist global; idempotencia y compatibilidad histórica |

Los ADR se aprueban por el responsable de arquitectura. Un agente de IA **no** puede aprobar ni reemplazar un ADR; solo proponerlo.

ADR-016 propone la separación entre reconocimiento y admisión comercial y corrige explícitamente §2.7 de ADR-008 mediante una enmienda formal. La aprobación de ADR-016 no aprueba D1, D2 ni D1-inventario. DEC-027 (registro de las decisiones de producto) y DEC-028 (precisión monetaria) son referencias propuestas y no se crean con este ADR.

> **Aprobación de hardening:** las decisiones `D-01`…`D-18` del [plan de hardening](../architecture/architecture-hardening-plan.md) fueron aprobadas técnicamente el 2026-11-08. `D-02`, `D-03` y `D-14` mantienen validación contable externa antes de R3; `D-04` y `D-09` se reflejan en roadmap y numeración. La aprobación no cierra los P1: faltan implementación y pruebas.

## 2. Decisiones abiertas (`DEC`)

Una decisión abierta bloquea el trabajo que depende de ella. Mientras no se resuelva, se implementa solo la estructura extensible, nunca un valor regulatorio o comercial definitivo.

| ID | Decisión | Contexto | Opciones | Recomendación | Dueño | Bloquea | Estado |
|---|---|---|---|---|---|---|---|
| DEC-001 | Proveedor cloud y región primaria | Latencia desde Venezuela, costo, residencia de datos | Azure Brazil South / AWS us-east-1 o sa-east-1 / DigitalOcean Droplet / proveedor local | Región cercana con soporte de PostgreSQL administrado; validar latencia y residencia | Arquitectura + Operaciones | R1 | **Aprobada: DigitalOcean + Terraform, `nyc3` single-region, read-replica readiness** |
| DEC-002 | Medio de emisión fiscal | Nuevos medios digitales y fin de la obligatoriedad de máquina fiscal (ver [SRC-001](../compliance/regulatory-sources.md)) | Proveedor autorizado / imprenta digital / portal SENIAT / máquina fiscal | Integrar por adaptador con un proveedor autorizado; no construir emisión propia | Producto + Legal | R2 | **Pendiente** |
| DEC-003 | Estrategia de identidad | Usuarios multi-organización, MFA, futuro SSO | Identidad propia / proveedor externo (Auth0, Entra) | Identidad propia con estándares abiertos y SSO futuro | Arquitectura + Seguridad | R1 | **Aprobada: identidad propia; ADR-012 fija sesiones/MFA** |
| DEC-004 | Almacenamiento documental | PDFs, adjuntos, evidencias | S3-compatible / disco de VM / base de datos | Objeto S3-compatible con URLs firmadas y cifrado | Arquitectura | R2 | **Pendiente** |
| DEC-005 | Moneda, redondeo y redenominación | Operación multimoneda y posibles cambios de escala | Escala fija / escala por versión de moneda | Escala por versión de moneda (ADR-004); ratificación de negocio | Producto + Contabilidad | R2 | **Resuelta técnicamente**, ratificación pendiente |
| DEC-006 | Planes, precios y empaquetado | Modelo comercial | Por usuario / por plan / híbrido | Validar con pilotos antes de publicar | Dirección + Producto | Lanzamiento R2 | **Pendiente** |
| DEC-007 | Retenciones de IVA e ISLR | Cálculo, comprobantes y libros | Implementar por regla configurable / diferir a R3 | Regla configurable con validación de especialista; R3 para comprobantes | Fiscal + Producto | R2 parcial / R3 | **Pendiente de validación legal** |
| DEC-008 | Retención y residencia de datos | Plazos legales y expectativas del cliente | Retención única / por tipo de dato y jurisdicción | Política por tipo de dato, revisada por legal | Legal + Seguridad | R1/R2 | **Aprobada: configurable por tenant; 7 años fiscal/auditoría** |
| DEC-009 | Integración bancaria | Conciliación y pagos | API bancaria / archivo / ambos | Archivo en R3; API cuando exista oferta | Producto + Operaciones | R3 | **Pendiente** |
| DEC-010 | Emisión fiscal offline en POS | Legalidad y contingencia | Emisión diferida / contingencia física / bloquear venta | Validar con especialista antes de R4 | Legal + Producto | R4 | **Pendiente de validación legal** |
| DEC-011 | Fórmulas laborales | Prestaciones, utilidades, vacaciones, aportes | Fórmulas internas / motor configurable | Motor configurable con parámetros versionados y validación externa | Laboral + Producto | R5 | **Pendiente de validación legal** |
| DEC-012 | Ajuste por inflación contable | Normativa contable aplicable | Implementar / no implementar / configurable | Configurable y desactivado por defecto hasta validación | Contabilidad | R3 | **Pendiente de validación legal** |
| DEC-013 | Hardware POS y fiscal soportado | Impresoras, gavetas, lectores, máquinas fiscales | Matriz acotada / amplia | Matriz acotada con adaptadores documentados | Producto + Soporte | R4 | **Pendiente** |
| DEC-014 | Motor de cálculo de nómina | Determinismo, versionado, auditoría | Código específico / motor de reglas | Motor determinista con parámetros versionados | Arquitectura + Laboral | R5 | **Pendiente** |
| DEC-015 | BI y reportes avanzados | Consultas pesadas, exportación | Réplica de lectura / almacén de datos / solo exportación | Exportación y réplica de lectura en R6; almacén si el volumen lo exige | Arquitectura + Producto | R6 | **Pendiente** |
| DEC-016 | Licencia y propiedad intelectual | Distribución del producto y del código | Propietario / open core / otro | Definir con dirección legal antes de publicar | Dirección + Legal | Público | **Pendiente** |
| DEC-017 | Resolución de conflictos de sincronización POS | Precio, stock y turno cambian mientras el terminal está offline | Gana el servidor / gana el dispositivo / revisión manual | Revisión manual para stock y precio; catálogo con gana-servidor | Producto + Arquitectura | R4 | **Pendiente** |
| DEC-018 | Recosteo retroactivo de inventario | Compras o correcciones que afectan costos ya vendidos | Sin recosteo / recosteo por período / FIFO | Sin recosteo en R2/R3; evaluar proceso explícito y auditado | Contabilidad + Producto | R3+ | **Pendiente** |
| DEC-019 | Base y momento de liquidación de comisiones | Comisión al facturar o al cobrar | Al facturar / al cobrar / mixto | Validar con ventas; por defecto al cobrar para reducir riesgo | Producto + Comercial | R2 | **Pendiente** |
| DEC-020 | Política de anulación de comprobantes fiscales | Anulación administrativa vs nota de crédito | Solo nota de crédito / anulación validada | Solo reversión documentada hasta validación legal | Legal + Fiscal | R2/R3 | **Pendiente de validación legal** |
| DEC-021 | Excepciones de alcance R1 | Cierre de G1 sin iniciar R2 | Aceptar excepciones nombradas / cerrar brechas | Aceptar sólo las excepciones aprobadas por @acamposve; expiran en Production Readiness Gate | @acamposve | G1/R2 | **Aprobada 2026-11-15; ver decisión** |
| DEC-022 | Política contable de diferencias cambiarias (`D-14`) | `TES-010`/`AC-TES-05`, FX realizada y revaluación; R2-12B | Aprobar modelo ADR-009 §2.10 / modificarlo / diferir posting | Validar con contador; hasta entonces solo captura, cálculo y evento, sin posting a resultado | Contabilidad + Producto + especialista | R2-12B FX / R3 | **Propuesta — pendiente de validación contable** |
| DEC-023 | Alcance de R2-12 y planificación del cierre R2 | R2-12 mezcla requisitos R2 y R3; T-020/T-021 no tienen hito; la autorización de R2-12A no se infiere de DEC-024 | Split R2-12A/B + R2-14/R2-15 / mantener plan / mover integración a R3 | Split y añadir hitos; autorización explícita de alcance; R2-13 depende de T-020/T-021 verificados | @acamposve + Producto | Autorización de alcance R2-12A/B y plan R2; no es dependencia técnica | **Propuesta — pendiente de aprobación** |
| DEC-024 | Autoridad de la moneda funcional por empresa | Dominio y ADR-010 la asignan a `Company`; la implementación solo existe en `accounting.company_settings` (Ledger) | Administration dueña / Ledger dueña / duplicar | Administration dueña con contrato de lectura; migrar el dato existente; no duplicar | Arquitectura + Contabilidad | R2-12A / R3 | **Propuesta — pendiente de decisión** |
| DEC-025 | Frontera y dueño de caja/tesorería para T-020 | Arquitectura y dominio asignan caja y CxC/CxP a `TES`; plan R2 y código ubican CxC en Billing y CxP en Purchasing; no hay módulo TES | Módulo Treasury para caja / extender Billing-Purchasing / mover CxC-CxP a Treasury | Módulo Treasury para caja y medios, con ADR de frontera; mantener CxC/CxP en Billing/Purchasing en R2 | Arquitectura + Producto | T-020 / R2-14 | **Propuesta — pendiente de decisión** |
| DEC-026 | Modelo de umbrales de aprobación por moneda | `ApprovalRule` compara `ThresholdAmount` sin moneda; una cotización en VES y una en USD comparten el mismo umbral numérico | Umbral independiente por moneda (tenant-wide) / umbral por moneda y compañía / umbral único con conversión FX | Umbral independiente por moneda, sin conversión y sin segmentación por compañía en la primera iteración; definir transición de reglas sin moneda y monedas sin regla | Producto + Arquitectura | T-017, compras, inventario y operación multimoneda | **Aprobada 2026-12-25; [ver decisión](DEC-026-approval-currency-thresholds.md)** |

### 2.1 Resoluciones del 2026-11-08

| ID | Resolución registrada | Dueño | Evidencia / pendiente |
|---|---|---|---|
| `DEC-001` | **DigitalOcean Droplet**, aprovisionado con **Terraform**. En esa fecha la región primaria quedó pendiente; `nyc3` era la candidata inicial por cercanía. No se creó infraestructura. | @acamposve | Histórico; baseline vigente en 2.2 |
| `DEC-003` | **Identidad propia con estándares abiertos**: usuarios, membresías multi-organización, MFA, sesiones y futuro SSO OIDC. Sin proveedor externo en R1. | @acamposve | Histórico; ADR-012 fija el modelo R1 |
| `DEC-008` | **Retención y residencia por tipo de dato y jurisdicción**. En esa fecha la política técnica quedó aprobada y la validación legal pendiente. | @acamposve | Histórico; baseline vigente en 2.2 |

Estas resoluciones se conservan como histórico. El baseline vigente es el de 2.2; la implementación y las pruebas siguen siendo requisitos de la compuerta R1.

### 2.2 Resoluciones del 2026-11-14

| ID | Resolución registrada | Dueño | Evidencia / pendiente |
|---|---|---|---|
| `DEC-001` | **DigitalOcean + Terraform**, primario en **`nyc3`**, una sola región activa; **read-replica readiness** sin réplica activa en R1. Prueba de latencia antes de producción. | @acamposve | ADR-013; prueba de latencia queda como gate de despliegue, no bloquea ingeniería |
| `DEC-003` | Identidad propia con **sesiones opacas**, no JWT/refresh en R1; MFA obligatorio para owner/admin/plataforma; JWT/OIDC diferido a R6 o ADR posterior. | @acamposve | ADR-012; implementación REM-08/09 |
| `DEC-008` | Retención **configurable por tenant**; **7 años por defecto** para fiscal/auditoría; legal hold y revisión legal de excepciones por jurisdicción. | @acamposve | ADR-011; implementación REM-10/13 |


### 2.3 Resoluciones del 2026-11-15

| ID | Resolución registrada | Dueño | Evidencia / pendiente |
|---|---|---|---|
| `DEC-021` | **Excepciones R1 aprobadas:** AC-ADM-03 literal de ajuste de stock diferido al gate de Inventory (R2); US-PLT-003/004, auto-onboarding notification y brechas pre-cloud (OTLP/Alertmanager/Terraform/PITR/WORM) aceptadas con expiración en **Production Readiness Gate**. | @acamposve | [DEC-021](DEC-021-r1-scope-exceptions.md); no autoriza R2 ni despliegue |

**Evidencia de cierre T-002:** [execution-log](../../tasks/evidence/T-002/execution-log.md) · [verification](../../tasks/evidence/T-002/verification.md) · [decision-record](../../tasks/evidence/T-002/decision-record.md).


### 2.4 Responsables y capacidad R1

- **@acamposve** asume la propiedad de las decisiones de Arquitectura, Seguridad, Operaciones y Legal para R1, con validación externa cuando la materia lo exija.
- **Capacidad comprometida:** no cuantificada todavía. No se fijan fechas ni sprints por suposición.
- La aprobación de un PR no sustituye una validación legal, fiscal o contable.

### 2.5 Resoluciones del 2026-12-25

| ID | Resolución registrada | Dueño | Evidencia / pendiente |
|---|---|---|---|
| `DEC-026` | **Umbrales de aprobación por moneda:** identidad `(tenant, type, currency)`, alcance tenant-wide, sin conversión FX y sin segmentación por compañía. La ausencia de regla para una moneda bloquea los descuentos que requieran evaluación; las cotizaciones sin descuento no se bloquean. Las reglas existentes quedan pendientes con `currency IS NULL` e inactivas; no se asigna una moneda por defecto. La configuración es central en Administration y la moneda se valida contra el catálogo ISO 4217 central. | Producto + Arquitectura | [DEC-026](DEC-026-approval-currency-thresholds.md); implementación y pruebas en la rama de DEC-026; `required_role` no se elimina |

## 3. Reglas para decisiones abiertas

1. Toda decisión nueva se registra con ID secuencial, contexto, opciones, recomendación, dueño y release bloqueado.
2. Una decisión **no se cierra por silencio**: requiere aprobación explícita registrada en este archivo o en un ADR.
3. Si la decisión afecta una materia fiscal o laboral, la aprobación requiere evidencia de un especialista y entrada en [regulatory-sources.md](../compliance/regulatory-sources.md).
4. Las decisiones resueltas se conservan con su resultado y fecha; no se eliminan.
5. El estado `Resuelta técnicamente` no equivale a aprobación de negocio: se indica explícitamente.

## 4. Relación con los requisitos

- `DEC-001`, `DEC-003` y `DEC-008` tienen baseline aprobado en ADR-011/012/013. Quedan como gates de despliegue la prueba de latencia, la validación legal de excepciones y la implementación REM-08/09/10/13.
- `DEC-002`, `DEC-004`, `DEC-005`, `DEC-006`, `DEC-019` bloquean el lanzamiento de R2.
- `DEC-007`, `DEC-009`, `DEC-012`, `DEC-018`, `DEC-020` bloquean partes de R3.
- `DEC-010`, `DEC-013`, `DEC-017` bloquean R4.
- `DEC-011`, `DEC-014` bloquean R5.
- `DEC-015`, `DEC-016` bloquean R6 y la publicación.
- `ADR-014`, `ADR-015`, `ADR-016` y `DEC-022`…`DEC-025` son **propuestas**, no decisiones aprobadas. Afectan a R2-12B (ADR-014/ADR-015), reconocimiento y admisión de monedas (ADR-016), FX (DEC-022), cambios del plan y autorización de alcance (DEC-023), moneda funcional/R2-12A (DEC-024) y T-020 (DEC-025). DEC-023 no es una dependencia técnica de R2-12A/B, pero es la vía propuesta para autorizar el split y formalizarlo en el plan; resolver DEC-024 no autoriza el inicio de R2-12A. `DEC-026` quedó **aprobada el 2026-12-25** y se implementa en su propia rama. Ver el [diagnóstico R2-12](../architecture/r2-12-ledger-integration-plan.md), la [verificación técnica](../architecture/r2-12-dispatcher-feasibility.md), la [revisión post-T-017](../architecture/t-017-post-review.md) y la [revisión documental](../documentation-review.md).

Ver el detalle de impacto en [roadmap.md §11](../product/roadmap.md#11-decisiones-que-condicionan-el-roadmap).
