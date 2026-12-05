# Meetings: centros, fecha automática, TABLA y LISTA

Contrato de los requerimientos 6, 7, 9, 10 y 11. Los ejemplos son solicitudes completas para Swagger o `Meetings.Api.http`; los identificadores son ilustrativos y deben reemplazarse por los devueltos por la API. No se ejecutaron estos ejemplos sobre la base real ni se cambiaron asignaciones de permisos.

## Identidad y permisos

Todas las rutas conservan JWT y respuestas `isSuccess`, `message`, `result`. Authentication no emite un claim de centro: Meetings valida `idUser`, `sub`, `idRole`, `nameRole` y resuelve la asignación vigente con `MeetingsIdentityAccessor` y `AuthenticationDirectory`. El directorio devuelve `solution_center_code` del catálogo, nunca el ID numérico convertido a texto. No se modificó Authentication.

| Acción | Permiso | Centro |
|---|---|---|
| Consultar GLOBAL | PLANTILLAS_GLOBALES_LECTURA o PLANTILLAS_GLOBALES_GESTION | GLOBAL |
| Consultar CENTRO | PLANTILLAS_CENTRO_LECTURA o PLANTILLAS_CENTRO_GESTION | El propio centro |
| Gestionar GLOBAL | PLANTILLAS_GLOBALES_GESTION | GLOBAL |
| Gestionar CENTRO | PLANTILLAS_CENTRO_GESTION | El propio centro |
| Crear acta | ACTAS_GESTION y autorización de lectura de la plantilla | Centro canónico del usuario; coincide con la plantilla cuando es CENTRO |

No existe excepción AllCenters, tampoco para Administrador. Se conservan las seis claves; ACTAS_LECTURA no se convierte en un permiso de lectura transversal. Mis actas conserva propiedad y ACTAS_GESTION; Mis compartidas conserva participación INTERNO por userLogin validado, incluso entre centros y sin necesitar permisos de plantillas.

## 6 y 7: consultas para Swagger

Sin body:

```http
GET /api/v1/templates?Page=1&PageSize=10&ActaTypeId=1&LatestVersionOnly=true
GET /api/v1/actas/available-templates?Page=1&PageSize=100&LatestVersionOnly=true
GET /api/v1/templates/1/versions
GET /api/v1/template-versions/1
```

Use `GET /api/v1/acta-types` para obtener los IDs de tipos vigentes. `Scope=GLOBAL` o `Scope=CENTRO` y `ActaTypeId` filtran dentro del conjunto autorizado. El centro se toma de la identidad; enviar filtros adicionales no concede acceso. Conteo, orden y paginación se aplican en el repositorio sobre el conjunto autorizado. No hay consultas individuales por plantilla.

El endpoint available-templates exige ACTAS_GESTION y siempre devuelve la última versión, incluso si se pide `LatestVersionOnly=false`. Las plantillas autorizadas sin versiones mantienen `canCreateActa=false`, IDs de versión nulos y sections vacío. POST verifica también un templateVersionId enviado directamente; una versión anterior autorizada conserva su validez.

Sin permiso de lectura: 403. Sin coincidencias dentro del conjunto autorizado: 200 con items vacío y totalCount 0. Una versión existente de otro centro: 403. Un identificador inexistente: 404. Cambiar filtros no cambia esas reglas.

## 9 y 11: crear una plantilla con ambos tipos

`POST /api/v1/templates/with-version`, con permiso de gestión global:

```json
{
  "actaTypeId": 1,
  "name": "Seguimiento con tabla y lista",
  "scope": "GLOBAL",
  "solutionCenterCode": null,
  "sections": [
    {
      "title": "Compromisos",
      "contentType": "TABLA",
      "sortOrder": 1,
      "isRequired": true,
      "configurationJson": {
        "columns": [
          { "key": "actividad", "label": "Actividad" },
          { "key": "responsable", "label": "Responsable" }
        ]
      }
    },
    {
      "title": "Agenda",
      "contentType": "LISTA",
      "sortOrder": 2,
      "isRequired": true,
      "configurationJson": { "mode": "BULLET" }
    }
  ]
}
```

Para una plantilla CENTRO, cambie scope a CENTRO y solutionCenterCode por el código real de su centro. Ese campo sigue existiendo al diseñar plantillas. Requiere gestión de centro; gestión global no la sustituye. El nombre de la plantilla debe ser globalmente único (409 si ya existe).

La respuesta 201 proporciona `result.templateId`, `templateVersionId` y `sections[].templateSectionId`. Copie esos IDs antes de crear el acta. Las columnas se definen exclusivamente en la versión; no se envían columnas nuevas al diligenciar contenido.

TABLA admite entre 1 y 100 columnas. Cada columna tiene únicamente key y label. key es única con comparación ordinal sensible a mayúsculas, de 1 a 64 caracteres: letra ASCII inicial seguida de letras ASCII, dígitos o _. label es una cadena no vacía de hasta 200 caracteres. Las etiquetas no identifican columnas; dos etiquetas iguales no sustituyen la unicidad de key.

contentJson es un arreglo de objetos. Cada fila incluye exactamente todas las claves configuradas y sus valores son cadenas. Se permiten celdas vacías, pero no filas completamente vacías. No hay tipos de columna, fórmulas, coerción numérica ni validación especial para una columna llamada fecha. Se conservan el orden de columnas/filas y los textos.

LISTA admite exclusivamente `{"mode":"BULLET"}` o `{"mode":"NUMBERED"}`. Su contenido es un arreglo de cadenas no vacías ni compuestas únicamente por espacios. Conserva orden, espacios de textos no vacíos y elementos repetidos; el frontend representa las viñetas o numerales sin insertarlos en los textos.

En ambos tipos configurados, isRequired=true exige al menos una fila/elemento válido; false admite omisión, null o []. Los JSON conservan el límite existente de 65.536 caracteres por configuración/contenido y el rechazo de propiedades duplicadas y Unicode inválido.

## 10: crear acta con fecha y centro automáticos

`POST /api/v1/actas`. Añadir `Idempotency-Key: <UUID nuevo>` y Bearer JWT en Swagger. El siguiente ejemplo supone que la versión devuelta es 1 y que TABLA/LISTA recibieron IDs 1 y 2: reemplácelos por los reales.

```json
{
  "templateVersionId": 1,
  "title": "Seguimiento del equipo",
  "sections": [
    {
      "templateSectionId": 1,
      "contentJson": [
        { "actividad": "Actualizar documentación", "responsable": "Tecnología" },
        { "actividad": "Revisar pendientes", "responsable": "" }
      ]
    },
    {
      "templateSectionId": 2,
      "contentJson": [
        "Revisión de pendientes",
        "Presentación de resultados",
        "Asignación de compromisos"
      ]
    }
  ],
  "participants": [],
  "meeting": null
}
```

No enviar documentDate ni solutionCenterCode: cualquiera de esos campos, incluso con un valor correcto o null, provoca 400 por propiedad ajena al DTO. El frontend debe retirar los campos únicamente del POST de actas. Las respuestas de consulta siguen devolviendo fecha y centro.

La fecha se obtiene de un único instante del reloj TimeProvider, convertido a America/Bogota. CreatedAt y UpdatedAt se guardan en UTC. Debe existir exactamente un código canónico válido en la identidad; no se toma el primer elemento ni se inventa un centro si falta. Identidad válida sin asignación utilizable: 403. JWT/claims de identidad inválidos: 401. Una configuración del servidor que falle de forma inesperada mantiene el tratamiento global de errores.

Respuesta de creación: 201 con el contrato CreatedActaDto existente. Copie result.actaId y consulte `GET /api/v1/actas/{actaId}` para comprobar documentDate, solutionCenterCode y los contenidos. El ejemplo sin participantes y sin reunión no solicita reservas ni envíos.

Idempotency-Key mantiene su comportamiento: repetir el UUID devuelve 409 sin modificar el acta ni repetir integraciones/notificaciones, incluso después de medianoche o de un cambio de fecha. El código del acta depende del UUID, no de la fecha. La autorización y las validaciones siguen aplicándose en cada petición.

## Editar el acta y configurar numerales

`PUT /api/v1/actas/{actaId}` conserva la edición de fecha por el propietario con ACTAS_GESTION, únicamente en BORRADOR. sections sigue sustituyendo el contenido. No cambia centro, versión ni plantilla.

```json
{
  "title": "Seguimiento actualizado",
  "documentDate": "2026-12-04",
  "sections": [
    {
      "templateSectionId": 1,
      "contentJson": [
        { "actividad": "Documentación revisada", "responsable": "Tecnología" }
      ]
    },
    {
      "templateSectionId": 2,
      "contentJson": ["Presentación de resultados", "Cierre de compromisos"]
    }
  ]
}
```

Para usar numerales cree una nueva versión, sin mutar la anterior. Ejemplo completo de `POST /api/v1/templates/{templateId}/versions` con una única sección:

```json
{
  "sections": [
    {
      "title": "Orden del día",
      "contentType": "LISTA",
      "sortOrder": 1,
      "isRequired": true,
      "configurationJson": { "mode": "NUMBERED" }
    }
  ]
}
```

Esta versión tiene sus propios IDs. Las actas existentes siguen utilizando la anterior, incluso al editarlas. Una validación fallida devuelve 400 antes de persistir cambios y no guarda parcialmente otras secciones.

## Historia, errores y alcance

TABLA/LISTA con configurationJson nulo siguen siendo marcadores históricos: admiten contenido omitido/null solo si son opcionales; incluso [] es contenido y se rechaza en un marcador sin configuración. No se deducen columnas ni un modo predeterminado. Para diligenciar ese tipo se necesita una nueva versión configurada. Las consultas continúan mostrando los JSON históricos sin reescribirlos. TEXTO FIXED/EDITABLE, FORMULARIO y SUBTITULO editable conservan sus reglas.

Ejemplo de error de contenido:

```json
{
  "isSuccess": false,
  "message": "El elemento 2 de LISTA debe ser un texto no vacío.",
  "result": null
}
```

MeetingsExceptionHandler conserva 400/401/403/404/409 y 500 para fallos inesperados, con el mismo formato y diagnóstico seguro. No se añadieron try-catch en controladores. Una pausa de primera oportunidad del depurador no indica por sí sola una caída del servidor.

No se agregan tablas, columnas, SQL ni migraciones. No se cambian Authentication, Reservations, frontend, SMTP, CORS, appsettings o asignaciones reales de permisos.

## Verificación aislada

Ejecutar Release sobre `SigoCalco.Meetings.sln`. La suite ordinaria utiliza SQLite en memoria y servicios simulados. Las cuatro pruebas MySQL son opt-in: para esta entrega se mantienen en 0 MEETINGS_APPROVED_MYSQL_VERIFICATION, MEETINGS_APPROVED_ACTAS_MYSQL, MEETINGS_APPROVED_PERMISSION_MYSQL y MEETINGS_APPROVED_TEMPLATE_MYSQL. No se ejecutan sus migraciones ni escrituras temporales. El resultado de la suite indica explícitamente esas omisiones.

Las pruebas cubren matriz de permisos, listado/conteo/paginación, acceso directo y POST, fecha colombiana antes/después de medianoche, fin de año, centro canónico inválido/ausente/ambiguo, campos retirados, reintentos al día siguiente, Swagger, contratos TABLA/LISTA, edición atómica e historia. La suite también conserva regresiones de participantes entre centros, texto/subtítulos, excepciones, reservas y notificaciones simuladas.

Resultado del 01/12/2026: compilación Release sin errores ni advertencias; suite completa descubierta de 431 casos, 427 aprobados, 0 fallidos y 4 omitidos por requerir MySQL. Resultado TRX local: `artifacts/requirements-6-7-9-10-11/meetings-requirements-6-7-9-10-11.trx`. No se verificó el despliegue contra una base real. Se comprobó también que los cinco ejemplos JSON de esta guía y los cuerpos JSON de Meetings.Api.http son sintácticamente válidos, sin ejecutar peticiones.

## Archivos de la entrega

Rutas relativas a SigoCalco.Meetings; no se modificaron archivos de otros servicios.

| Área | Archivos |
|---|---|
| `01.Meetings.Api/Meetings.Api` | `Program.cs`, `Controllers/ActasController.cs`, `Controllers/TemplatesController.cs`, `Meetings.Api.http` |
| `02.Meetings.Application/Meetings.Application` | `Dtos/ActaDtos.cs`, `Services/ActaApplication.cs`, `Services/MeetingsPermissions.cs`; nuevos `Services/TableSectionValidator.cs` y `Services/ListSectionValidator.cs` |
| `04.Meetings.Infrastructure/Meetings.Infrastructure.Persistence` | `Repositories/TemplateStore.cs` |
| `05.Meetings.Test/Meetings.Test`, nuevos | `AutomaticActaHeaderTests.cs`, `TableListValidationTests.cs`, `TableListActaTests.cs` |
| Pruebas de permisos/Swagger/validación ajustadas | `TemplateManagementTests.cs`, `TemplateApiTests.cs`, `MyActasTests.cs`, `SectionValidationTests.cs`, `ActaApiTests.cs` |
| Fixtures y expectativas adaptadas al nuevo DTO | `MyActasMySqlTests.cs`, `MySqlVerificationTests.cs`, `MySqlConflictHandlingTests.cs`, `NotificationTests.cs`, `ResponseEnvelopeTests.cs`, `SharedActasTests.cs`, `SubtitleActaTests.cs`, `TemplateSectionEvolutionTests.cs`, `UnicodeExceptionTests.cs` |
| `docs` | Nuevo `CENTROS_TABLA_LISTA.md`; actualizados `MIS_ACTAS.md`, `MIS_PLANTILLAS_Y_SMTP.md`, `PLANTILLAS_TEXTO_SUBTITULO.md` |
