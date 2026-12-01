# AGENTS.md: saludconecta-consultation-service (Clinical Consultation & Continuity)

## Contexto del proyecto
SaludConecta es una capa de interoperabilidad clínica para la red del MINSA. Lee información de los sistemas de historia clínica (SIHCE) mediante HL7 FHIR en modo solo lectura y la presenta a profesionales autorizados (portal web) y a pacientes (app móvil). El paciente controla quién accede mediante consentimientos, y todo acceso queda auditado con evidencia verificable.

Es un proyecto académico (curso Arquitecturas Emergentes, UPC) que se desarrolla **como si fuera real**. El entregable es un **MVP demostrable**: las fuentes FHIR son servidores simulados y **todos los datos son ficticios**.

Arquitectura: 5 microservicios .NET (uno por bounded context), cada uno con su **propia base de datos PostgreSQL**, comunicados por REST (síncrono) y eventos en RabbitMQ con patrón Outbox (asíncrono), detrás de un API Gateway (YARP).

| Servicio | Responsabilidad |
|---|---|
| `saludconecta-iam-service` | Cuentas, sesiones, roles, establecimientos, emisión de JWT |
| `saludconecta-consent-service` | Solicitudes de acceso, consentimientos (event sourcing), acceso de emergencia, auditoría de accesos, cadena de hashes, anclaje blockchain, notificaciones |
| `saludconecta-integration-service` | Conectores FHIR, normalización, ODS por red, hash por recurso, documentos |
| `saludconecta-consultation-service` | Búsqueda de pacientes, resumen, historial, resultados y tendencias, documentos y referencias, asistente de IA, glosario |
| `saludconecta-alerts-service` | Reglas de inconsistencia, alertas priorizadas, revisión profesional |
| `saludconecta-api-gateway` | Enrutamiento, validación de JWT, rate limiting, CORS |
| `saludconecta-anchoring-contract` | Contrato Solidity de anclaje de hashes raíz (Hardhat) |
| `saludconecta-web-app` | Portal Clínico Web (Angular) para profesionales y administradores |
| `saludconecta-mobile-app` | App del paciente (Flutter, Android) |
| `saludconecta-contracts` | **Fuente de verdad compartida**: OpenAPI, eventos, features Gherkin, inventario de pantallas, datos semilla y entorno local (Docker Compose) |

Todos los repos se clonan lado a lado en una misma carpeta; los contratos están en `../saludconecta-contracts/`.

## Este servicio
**Clinical Consultation & Continuity (CCC)** es un dominio core. Presenta la información clínica integrada mediante:
- búsqueda de pacientes;
- resumen consolidado;
- historial cronológico;
- procedencia de cada dato;
- resultados y tendencias;
- documentos clínicos y referencias o contrarreferencias;
- **asistente de IA** (servicio de aplicación interno, no un microservicio aparte);
- glosario validado.

**No le corresponde** conectarse a FHIR (CI), decidir permisos (C&T) ni generar alertas (Alerts).

Trazabilidad: EP004, EP006, EP008 · US015–US018, US020, US024–US026, US030–US032, US036 · TS009, TS014, TS015, TS018, TS019 · RF-05, RF-08–RF-11, RF-14, RF-18, RF-23.

## Modelo
- Read models construidos a partir de los eventos de CI y los recursos de `/internal/.../integrated-resources`:
  - **`ClinicalSummaryView`**: alergias, diagnósticos, medicamentos y últimos resultados por paciente, con la cobertura y la fecha de actualización de cada categoría;
  - **`HistoryView`**: atenciones (`Encounter`) en orden cronológico;
  - **`ObservationSeries`**: valores por código, fecha y unidad, con su rango de referencia;
  - **`DocumentView`**: tipo (`DISCHARGE_SUMMARY`, `REFERRAL`, `COUNTER_REFERRAL`), fecha, autor, establecimiento y vínculo.
- **`ContinuityLink`**: vínculo explícito entre una referencia y su contrarreferencia (por `relatesTo`; TS014).
- **`GlossaryEntry`**: término validado y su explicación en lenguaje sencillo (seed del MVP con unos 50 términos).
- Value objects: `ClinicalSource`, `PatientReference`, `ClinicalRecordReference`. Enum `ClinicalInformationStatus` (`AVAILABLE`, `PARTIAL`, `NOT_AVAILABLE`).

## Reglas de negocio
- **Cada lectura clínica** sigue estos pasos: `authorizations/check` (por categoría) → `access-records` → respuesta. Las categorías no autorizadas se omiten y se indica "No autorizado", distinguiéndolo de "No disponible".
- La búsqueda (`patients/search`) resuelve al paciente en IAM y devuelve solo datos mínimos: nombre, documento enmascarado (`****5678`), edad y estado de autorización del profesional (`AUTHORIZED`, `PENDING`, `NONE`, `EMERGENCY_ACTIVE`). Nunca devuelve datos clínicos.
- Si IAM devuelve `hasAccount=false`, la respuesta lo indica (`hasAccount=false`) y el frontend solo ofrece el acceso de emergencia. Si IAM no conoce el documento, `found=false`.
- El estado de autorización de la búsqueda se obtiene de C&T (`authorizations/check` o `authorization-status`).
- Una categoría sin datos se muestra como `NOT_AVAILABLE`; nunca como "sin antecedentes".
- Cada dato lleva su procedencia: establecimiento, fecha, autor y estado de validación (RF-10).
- Las tendencias incluyen la unidad, la fecha y el rango de referencia. No se mezclan unidades distintas en una misma serie.
- El documento se entrega solo si el alcance autorizado incluye `DOCUMENTS` (TS015). Por eso un acceso de emergencia no ve documentos.
- Rendimiento: el resumen se sirve desde los read models en ≤ 3 s en el p95 (RNF-04, sujeto a revisión).

### Asistente de IA (AD15, CON07)
- Puerto `IClinicalAIProvider` con dos adaptadores: `ExternalClinicalAIAdapter` (Anti-Corruption Layer hacia el proveedor elegido; **pendiente de definir**) y `FakeClinicalAIAdapter` (para desarrollo y tests).
- Flujo:
  1. Clasificar la pregunta (`LOCATE_DATA`, `EXPLAIN_TERM`, `OUT_OF_SCOPE`).
  2. Recuperar el **contexto mínimo autorizado** (TS018).
  3. Sanitizar: quitar nombres, documentos e identificadores.
  4. Llamar al proveedor.
  5. Validar la respuesta (que cite fuentes y no diagnostique).
  6. Responder con las fuentes citadas.
- Una pregunta diagnóstica o terapéutica recibe el mensaje de límite (US032). Si no hay datos suficientes, se responde así sin inventar.
- Resiliencia: timeout y circuit breaker. Si el proveedor falla, se responde 503 con un mensaje descriptivo; **el resumen y el historial siguen funcionando** (QAS06, TS019).
- El contenido de los PDF **no** se envía al asistente.
- Hay tope de consumo mensual configurable (CON16).

## Contrato
### Endpoints públicos
| Método | Ruta | Rol | US |
|---|---|---|---|
| GET | `/api/v1/patients/search?documentType=&documentNumber=` | PROFESSIONAL | US015 |
| GET | `/api/v1/patients/{patientId}/summary` | PROFESSIONAL | US016 |
| GET | `/api/v1/patients/{patientId}/clinical-records/{recordId}/provenance` | PROFESSIONAL, PATIENT | US018 |
| GET | `/api/v1/patients/{patientId}/history?from=&to=&establishmentId=` | PROFESSIONAL, PATIENT | US017 |
| GET | `/api/v1/patients/{patientId}/observations?code=&from=&to=` | PROFESSIONAL, PATIENT | RF-11 |
| GET | `/api/v1/patients/{patientId}/observations/series?code=` | PROFESSIONAL, PATIENT | RF-11 |
| GET | `/api/v1/patients/{patientId}/documents?type=` | PROFESSIONAL, PATIENT | US036 |
| GET | `/api/v1/patients/{patientId}/documents/{documentId}` | PROFESSIONAL, PATIENT | US036 |
| GET | `/api/v1/patients/{patientId}/documents/{documentId}/content` | PROFESSIONAL, PATIENT | US036, TS015 |
| GET | `/api/v1/patients/{patientId}/references` | PROFESSIONAL, PATIENT | US024, US026 |
| GET | `/api/v1/patients/{patientId}/references/{referenceId}` | PROFESSIONAL, PATIENT | US024, US026 |
| GET | `/api/v1/patients/{patientId}/references/{referenceId}/counter-reference` | PROFESSIONAL, PATIENT | US025 |
| POST | `/api/v1/clinical-assistant/questions` | PROFESSIONAL, PATIENT | US030–US032 |
| GET | `/api/v1/glossary?term=` | PROFESSIONAL, PATIENT | US031 |

### Endpoints internos
| Método | Ruta | Consumidor | Propósito |
|---|---|---|---|
| GET | `/internal/v1/patients/{patientId}/clinical-evidence?resourceIds=` | Alerts | Valores, fechas y fuentes de los recursos de una alerta |

### Dependencias
- IAM: `GET /internal/v1/patient-accounts` (búsqueda) y `GET /internal/v1/users/{userId}`.
- C&T: `authorizations/check` y `access-records`.
- CI: `integrated-resources` y `documents/{id}/content`.

### Eventos
- **Publica:** `ClinicalSummaryUpdatedEvent` (patientId y tipos actualizados).
- **Consume:** `ResourcesIntegratedEvent`, `SourceUnavailableEvent`, `IntegrityDiscrepancyDetectedEvent`, `DocumentsLinkedEvent` (CI).

## Tablas
`clinical_summary_views`, `history_entries`, `observation_points`, `document_views`, `continuity_links`, `glossary_entries`, `assistant_usage` (conteo de consumo, sin contenido), `outbox_messages`, `inbox_messages`.

## Documentos de referencia (en `../saludconecta-contracts/`)
Léelos antes de implementar. Son la fuente de verdad; este archivo solo los resume.

| Archivo | Para qué |
|---|---|
| `openapi/consultation-service.yaml` | **Tu contrato**: impleméntalo tal cual |
| `openapi/iam-service.yaml` | Contrato que consumes (solo lectura) |
| `openapi/consent-service.yaml` | Contrato que consumes (solo lectura) |
| `openapi/integration-service.yaml` | Contrato que consumes (solo lectura) |
| `events/events.md` | Sobre, routing keys y payloads de eventos |
| `features/clinical-consultation.feature` | Escenarios de aceptación: cada uno debe tener al menos un test |
| `docs/normalized-resources.md` | Formato de los recursos que recibes de Integration |
| `seed/` y `local-env/README.md` | Datos demo, puertos y convención de configuración |

## Stack
- C# / **.NET 10 (LTS)**, ASP.NET Core Web API con controllers.
- **EF Core + Npgsql**, PostgreSQL 16 (base de datos propia de este servicio). Migraciones con `dotnet ef`.
- **RabbitMQ** con el cliente oficial `RabbitMQ.Client` y patrón **Outbox** propio. No se usan MediatR ni MassTransit (licencia).
- OpenAPI con `Microsoft.AspNetCore.OpenApi`, UI en `/swagger`.
- Tests: **xUnit + Moq** (unitarias) y **Testcontainers** (integración con PostgreSQL y RabbitMQ reales).
- Errores en formato **ProblemDetails (RFC 9457)**.
- Logging estructurado con `ILogger` y `correlationId` (cabecera `X-Correlation-Id`, propagada en llamadas y eventos).

## Estructura (Clean Architecture)
```
src/
  SaludConecta.Consultation.Domain/          # Agregados, entidades, value objects, enums, eventos de dominio, interfaces de repositorio. Sin dependencias externas.
  SaludConecta.Consultation.Application/     # Commands, Queries, Handlers, puertos (interfaces) hacia infraestructura. Sin HTTP ni EF.
  SaludConecta.Consultation.Infrastructure/  # EF Core (DbContext, configuraciones, repositorios), Outbox, consumidores RabbitMQ, clientes HTTP, adaptadores.
  SaludConecta.Consultation.Interfaces/      # API: Controllers, Resources (DTO), Assemblers, Program.cs, middlewares.
tests/
  SaludConecta.Consultation.UnitTests/
  SaludConecta.Consultation.IntegrationTests/
Dockerfile                            # multi-stage, expone 8080 (lo usa el perfil "apps" de local-env)
```
Reglas de dependencia: `Domain` ← `Application` ← `Infrastructure` / `Interfaces`. Domain no referencia a nadie. Application no contiene lógica HTTP. Los controllers solo traducen (Resource → Command/Query → Resource) y delegan.

Patrón de casos de uso (sin librería): `ICommandHandler<TCommand, TResult>` y `IQueryHandler<TQuery, TResult>` propios, registrados por inyección de dependencias.

## Comandos
```bash
(cd ../saludconecta-contracts/local-env && docker compose up -d)   # infraestructura compartida
dotnet restore
dotnet build
dotnet test                               # unitarias + integración (requiere Docker para Testcontainers)
dotnet ef migrations add <Name> -p src/SaludConecta.Consultation.Infrastructure -s src/SaludConecta.Consultation.Interfaces
dotnet run --project src/SaludConecta.Consultation.Interfaces
```
Configuración por variables de entorno, siguiendo la convención de `../saludconecta-contracts/local-env/README.md` (`ConnectionStrings__Default`, `RabbitMq__*`, `Auth__*`, `Services__*`, `ServiceClient__*`). `appsettings.Development.json` solo lleva valores locales ficticios que apuntan a `localhost`. Puerto local: **5104** (en Docker, 8080).

## Autenticación y autorización (contrato común)
- JWT firmado con **RS256** por IAM. Los servicios lo validan con las claves de `GET <IAM_BASE_URL>/.well-known/jwks.json` (issuer `saludconecta-iam`, audience `saludconecta-api`).
- Claims: `sub` (accountId), `role` (`PATIENT` | `PROFESSIONAL` | `ADMIN`), `establishmentId` (solo profesionales y administradores), `patientId` (solo pacientes), `sid` (sessionId).
- Access token de 10 min y refresh token de 8 h (rotativo).
- El Gateway valida el JWT, pero **cada servicio lo vuelve a validar** (defensa en profundidad).
- Rol `PATIENT`: solo puede consultar recursos con su propio `patientId` (titularidad).
- Rol `PROFESSIONAL`: requiere un consentimiento vigente o un acceso de emergencia vigente sobre el paciente (lo decide C&T).
- Rol `ADMIN`: gestiona el personal y revisa los accesos de emergencia; **no** ve datos clínicos.
- Llamadas internas (`/internal/v1/*`): token de servicio (client credentials emitido por IAM, claim `role=SERVICE`). El Gateway nunca expone `/internal`.

## Reglas que nunca se rompen
1. **Ningún dato clínico se entrega sin autorización y auditoría confirmadas.** Antes de responder con información clínica se llama a `POST /internal/v1/authorizations/check` y a `POST /internal/v1/access-records` (Consent & Traceability). Si la auditoría falla, la consulta se rechaza. Una sesión válida **no** reemplaza esta verificación.
2. **"No disponible" no significa ausencia clínica.** Si una fuente no respondió o no hay datos, se informa "Información no disponible", nunca "Sin alergias" o similar. La cobertura parcial se marca como `PARTIAL`.
3. **Los registros de origen nunca se modifican.** SaludConecta solo lee FHIR; las observaciones y revisiones se guardan aparte.
4. **El asistente de IA no diagnostica ni recomienda tratamientos.** Solo localiza datos autorizados y explica términos del glosario.
5. **Los datos clínicos nunca se escriben en logs**, eventos ni mensajes de error. En los logs solo van identificadores y el `correlationId`.
6. **Ningún servicio accede a la base de datos de otro.** Solo se usan sus APIs o eventos.
7. **Solo datos ficticios.** No se suben secretos, credenciales ni datos reales al repositorio.

## Formato de eventos (RabbitMQ)
Exchange `saludconecta.events` (tipo topic). Routing key = nombre del evento en kebab-case (`consent-granted`). Cola por consumidor: `<servicio>.<evento>`.
```json
{ "eventId": "uuid", "eventType": "ConsentGrantedEvent", "version": 1,
  "occurredAt": "2026-12-01T15:00:00Z", "correlationId": "uuid",
  "producer": "consent-service", "payload": { } }
```
El `payload` solo lleva identificadores y metadatos, **nunca datos clínicos**. Para cambiar un evento se crea una nueva `version`; no se rompe la anterior.

## Convenciones de código (cap. VII, 7.1.3 del informe)
- Todo el código, rutas, tablas y commits en **inglés**. Textos para el usuario y documentación funcional en español.
- Nombres de clases y métodos públicos en PascalCase; interfaces con `I`; campos privados en `_camelCase`; métodos asíncronos con sufijo `Async`.
- Sufijos: `Controller`, `Resource` (DTO HTTP), `Command`, `Query`, `CommandHandler`, `QueryHandler`, `Repository`, `Event` (sustantivo + verbo en pasado: `ConsentGrantedEvent`).
- Tablas y columnas en `snake_case`.
- No se usan abreviaturas ambiguas (`cmd`, `svc`, `mgr`, `dataObj`).
- Los eventos de integración se publican **solo** mediante la Outbox (tabla `outbox_messages`, en la misma transacción que el cambio). Ningún handler publica directamente en RabbitMQ.
- Los consumidores son **idempotentes**: tabla `inbox_messages` con el `eventId` procesado.
- Códigos HTTP: 200, 201, 204, 400 (validación), 401 (sin autenticar), 403 (sin permiso o consentimiento), 404, 409 (conflicto de estado), 503 (fuente FHIR o IA no disponible).
- Tests: clase `<Clase>Tests`, método `Should_<Resultado>_When_<Condición>`. Las pruebas unitarias no usan base de datos ni servicios reales.

## Git y flujo de trabajo
- **GitFlow**: `main`, `develop`, `feature/<id>-<descripcion>` (ej. `feature/US008-consent-grant`), `release/<semver>`, `hotfix/<descripcion>`. Las ramas feature se crean desde `develop`.
- **Conventional Commits** en inglés: `feat(consent): add revoke endpoint`. No se aceptan mensajes como "cambios" o "update".
- Toda integración a `develop` o `main` es por pull request, con build y tests en verde en GitHub Actions.

## Definición de terminado
- [ ] Cumple los escenarios de la US/TS en `../saludconecta-contracts/features/`.
- [ ] Respeta exactamente `../saludconecta-contracts/openapi/` y `events/events.md` (nombres, tipos, códigos HTTP).
- [ ] Tiene tests unitarios del dominio y de los handlers, y un test de integración del endpoint.
- [ ] No hay datos clínicos en logs ni secretos en el código.
- [ ] `dotnet build` y `dotnet test` pasan sin advertencias nuevas.

## Lo que el agente NO debe hacer
- **Editar `../saludconecta-contracts/`.** Si el contrato no alcanza o tiene un error, detente y descríbelo; el equipo lo cambia allí.
- Implementar rutas, campos o eventos que no estén en el contrato.
- Acceder a la base de datos de otro servicio o duplicar sus reglas de negocio.
- Agregar dependencias con licencia comercial o no revisada.
- Inventar campos que no existen en el contrato o en el informe. Ante una duda de negocio, **preguntar** en vez de suponer.
- Desactivar validaciones de seguridad, auditoría o integridad para que un test pase.
