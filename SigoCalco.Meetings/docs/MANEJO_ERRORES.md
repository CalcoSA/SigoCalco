# Manejo centralizado de errores de Meetings

Corrección aprobada del 28 de noviembre de 2026. Se conserva `MeetingsExceptionHandler`, las rutas y el contrato de respuesta:

```json
{
  "isSuccess": false,
  "message": "No se pudo completar la operación.",
  "result": null
}
```

| Escenario | Antes | Ahora |
| --- | --- | --- |
| Unicode inválido dentro de `configurationJson` o `contentJson` | Podía producir 500 al decodificar | 400, validado al recorrer cadenas y nombres de propiedades JSON |
| Otra `InvalidOperationException` inesperada | 500 | 500 genérico; no se convierte globalmente en error de entrada |
| Nombre de plantilla duplicado | 409 | 409, conservando el mensaje de negocio |
| MySQL 1062 reconocido, directo o dentro de `DbUpdateException` | Tratamiento incompleto; algunos duplicados ajenos también se clasificaban | 409 solo para los índices de nombre de plantilla, número de versión, código de acta o correo de participante, según la operación |
| MySQL 1205/1213 en escrituras auditadas | Algunos casos producían 500 | 409, con rollback cuando existe una transacción explícita |
| Carrera por correo de participante al agotar tres intentos de edición | 500 | 409; se mantienen los tres intentos existentes |
| MySQL no reconocido, conexión o integridad no prevista | 500 | 500 genérico; no se disfraza como conflicto de negocio |
| JWT ausente/inválido, acceso denegado, recurso inexistente | 401/403/404 | Sin cambios |

La validación Unicode se limita al punto de decodificación de `JsonElement`; no captura como entrada inválida los errores de programación o documentos dispuestos. Los pares de sustitutos válidos, las reglas de TEXTO FIXED/EDITABLE y SUBTITULO editable permanecen vigentes.

## Diagnóstico seguro

El manejador registra una sola entrada por error inesperado, con `TraceId`, tipos de excepción y métodos de la traza obtenidos del runtime. No entrega al logger el objeto de excepción ni sus mensajes, datos arbitrarios, valores SQL, rutas de archivos, encabezados o contenido de solicitudes. Los errores normales de negocio mantienen su estado y mensaje sin registrarse como errores del servidor.

Si una excepción se produce después del commit de creación de un acta, `ActaApplication` adjunta exclusivamente el identificador del acta y la fase `Reservations` o `Notifications`, y relanza la misma excepción. El manejador registra ese contexto; un rechazo de negocio en esa fase genera una advertencia. Los errores inesperados incluyen `CommitConfirmed=true`.

Un 500 posterior al commit **puede corresponder a un acta ya guardada**. Se conservan la idempotencia y el procedimiento operativo existente: repetir la misma clave no crea otra acta ni repite las integraciones. Esta corrección no agrega recuperación, reenvíos ni cambios de estados. Si el cliente aborta la conexión, ASP.NET Core puede terminar la solicitud antes de invocar el manejador; no se altera ese comportamiento.

MySqlConnector no expone un campo independiente con el nombre del índice. Para 1062 se comprueba el token final `for key '…'` del servidor contra los índices admitidos. Un formato o índice desconocido permanece como 500. No se imprime ese mensaje.

## Validación rápida en Swagger

Con un JWT válido y permisos para plantillas, enviar a `POST /api/v1/templates/with-version`:

```json
{
  "actaTypeId": 1,
  "name": "Validación Unicode",
  "scope": "GLOBAL",
  "solutionCenterCode": null,
  "sections": [
    {
      "title": "Texto fijo",
      "contentType": "TEXTO",
      "sortOrder": 1,
      "isRequired": false,
      "configurationJson": { "mode": "FIXED", "defaultText": "\uD800" }
    }
  ]
}
```

Debe responder **400** y no guardar plantilla, versión ni secciones. Sustituir `defaultText` por `Texto válido` permite crearla con 201; repetir el mismo nombre produce 409. La creación válida escribe datos: realizarla únicamente en un entorno de prueba autorizado.

Para un SUBTITULO de una versión propia, usar en `sections` de POST/PUT de actas `{"templateSectionId":33,"contentJson":"\uD800"}`, sustituyendo el identificador por el real de esa versión. Debe devolver 400 y conservar el acta anterior. Enviar un string válido conserva la funcionalidad de subtítulo editable.

Consultar `/api/v1/template-versions/2147483647` con autorización devuelve 404 si no existe. Sin JWT, `/api/v1/templates` devuelve 401; un usuario sin permisos funcionales obtiene 403. Después de cada rechazo se puede consultar el catálogo autorizado normalmente. Los 500 se verifican mediante inyección de fallos en pruebas, sin crear endpoints de diagnóstico.

## Pruebas

Los casos nuevos usan HTTP real de TestServer, SQLite en memoria y excepciones numeradas de MySqlConnector inyectadas directamente o dentro de `DbUpdateException`. Comprueban rollback, límites de reintento, idempotencia, disponibilidad, seguridad de logs y metadatos de Swagger. Esta inyección no sustituye una prueba de bloqueos sobre un servidor MySQL.

Desde la raíz del repositorio:

```powershell
dotnet build SigoCalco.Meetings/SigoCalco.Meetings.sln -c Release --no-restore
dotnet test SigoCalco.Meetings/SigoCalco.Meetings.sln -c Release --no-build --no-restore
```

Las cuatro pruebas MySQL existentes requieren habilitación explícita. Para esta corrección permanecen deshabilitadas: las conexiones de los appsettings locales están vacías y no hay una conexión disponible mediante User Secrets o variables de entorno. No se modificaron configuraciones privadas ni la base real.

Resultado final: compilación Release con **0 errores y 0 advertencias**; suite completa con **359 pruebas aprobadas, 0 fallidas y 4 omitidas** (363 en total). Incluye los 70 casos nuevos y las pruebas existentes de SUBTITULO. El resultado local está en `05.Meetings.Test/Meetings.Test/TestResults/exception-handling/exception-handling-final.trx`, ignorado por Git.

## Archivos de esta corrección

| Archivo | Motivo |
| --- | --- |
| `SectionJsonValidator.cs` | Decodificación anticipada y validación Unicode específica de JSON. |
| `MeetingsExceptionHandler.cs` | Correlación, traza técnica segura y contexto posterior al commit; conserva las respuestas existentes. |
| `ActaApplication.cs`, `CommittedActaFailure.cs` | Adjuntar acta y fase sin envolver la excepción ni cambiar el flujo. |
| `MySqlConflicts.cs` | Clasificación compartida de códigos y de índices reconocidos. |
| `TemplateStore.cs` | Conflictos de nombre, numeración de versiones y bloqueo, directos o envueltos. |
| `ActaStore.cs`, `ActaStore.Management.cs` | Conflictos reconocidos, rollback y 409 al agotar el límite existente de reintentos. |
| `ActaTypesController.cs`, `TemplatesController.cs`, `TemplateVersionsController.cs` | Metadatos Swagger de errores; sin nuevas rutas ni capturas en controladores. |
| `MeetingsApiFactory.cs` | Inyección opcional de interceptores EF exclusivamente para pruebas. |
| `UnicodeExceptionTests.cs` | Unicode en configuración y contenido, creación/edición atómicas y cadenas válidas. |
| `MySqlConflictHandlingTests.cs` | Excepciones MySQL directas/envueltas, índices desconocidos, reintentos, rollback y recuperación del servicio. |
| `ExceptionDiagnosticsTests.cs` | Logs seguros, ausencia de duplicados, errores de negocio y contexto después del commit. |
| `ErrorDocumentationTests.cs` | Swagger de los 20 endpoints y comprobación HTTP de 401/403/404/409. |
| `docs/MANEJO_ERRORES.md` | Comportamiento, límites, resultados y ejemplos para Swagger. |

Los demás cambios visibles de SUBTITULO ya estaban pendientes antes de esta corrección y se conservaron. No hay cambios nuevos en Authentication, Reservations, frontend, permisos, CORS, SMTP, appsettings, gitignore ni SQL.
