# Núcleo contable — implementación R2-11

**Alcance:** R2-11 (plan de cuentas, períodos, asientos manuales, reversión y balanza)
**Estado:** Merged (R2-11, PR #44); implementado, pendiente de verificación humana; reglas de posting, outbox y FX fuera de alcance y analizadas en [R2-12](r2-12-ledger-integration-plan.md)

## 1. Límites

Ledger posee plan de cuentas, configuración contable por empresa, períodos, asientos y balanza. No posee documentos operativos, no consume eventos de negocio y no emite comprobantes. Las reglas de posting automático, la integración con outbox y FX quedan para R2-12.

No se entrega un plan de cuentas base ni reglas contables predefinidas: el plan y las reglas deben ser configurados y validados con contador. No hay valores regulatorios ni políticas de reconocimiento codificados.

## 2. Configuración y plan de cuentas

- `accounting.company_settings` define moneda funcional y `accounting_enabled` por empresa.
- El cambio de moneda funcional se bloquea cuando ya existen asientos en la empresa.
- `accounting.accounts` es jerárquico por código; solo cuentas `is_postable = true` aceptan líneas.
- Una cuenta padre debe estar activa y no ser imputable; las cuentas no se eliminan, se desactivan.
- Los tipos permitidos son `asset`, `liability`, `equity`, `revenue`, `expense` y `order`.

## 3. Períodos

- Los períodos tienen rango de fechas dentro de un mismo año fiscal, con `status` `open`/`closed`.
- Un período abierto admite asientos; uno cerrado los rechaza.
- Cierre y reapertura requieren permisos distintos; la reapertura exige motivo y deja auditoría/outbox.
- El cierre no genera todavía asiento de resultados ni verificación de conciliaciones; eso requiere la política contable y validación de R3. La reapertura y el cierre son estados de bloqueo, no cierres contables completos.

## 4. Asientos

- Asiento manual: dos o más líneas, cada una con exactamente un lado positivo, cuentas activas/imputables de la misma empresa y moneda funcional.
- La suma del debe debe igualar la suma del haber; una entrada desbalanceada se rechaza en dominio y en PostgreSQL mediante trigger diferido.
- El número se reserva con `DocumentNumberService` por empresa y año fiscal; la clave de posting es única.
- Los asientos manuales usan `posting_key = tenant:manual:<entry_id>:1:original`.
- Un asiento contabilizado es inmutable: no se actualiza ni elimina.
- La reversión crea un asiento nuevo con lados invertidos, referencia al original y clave de posting única; no edita el original.
- No se revierte una reversión ni se permite más de una reversión por asiento.

## 5. Balanza

`GetTrialBalanceAsync` agrupa movimientos de asientos por cuenta y rango de fechas. Devuelve debe, haber y saldo (debe − haber). Es una balanza de movimientos: no incluye saldos de apertura ni saldos iniciales, que requerirán una decisión y mecanismo de apertura en R3.

## 6. Integridad y seguridad

- RLS forzada en las cinco tablas de `accounting` y registro en `platform.rls_policy_registry`.
- Triggers bloquean `UPDATE`/`DELETE` de asientos y líneas.
- Trigger diferido de commit verifica partida doble; trigger de línea válida cuenta imputable/activa, empresa y período abierto.
- Permisos: `accounting.read`, `accounting.manage`, `accounting.period.reopen`.
- Idempotencia en comandos; bloqueo asesor para período/empresa/cuenta y claves únicas para posting.
- Outbox: `ledger.journal.posted`, eventos de período y configuración.
- Exportación determinista de configuración, cuentas, períodos, asientos y líneas.

## 7. Fuera de alcance

- Reglas de posting automáticas, resolución de eventos y consumo de outbox (R2-12).
- FX, realización de diferencias cambiarias y multimoneda (R2-12).
- Cierre contable con asiento de resultados, conciliaciones y bloqueo con verificación de subledgers.
- Cost centers, auxiliares por tercero, apertura de saldos, libros y estados financieros.
- Plan de cuentas base y políticas contables pendientes de validación.
