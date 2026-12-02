using Meetings.Api.Responses;
using Meetings.Application.Dtos;
using Meetings.Application.Interfaces;
using Meetings.Domain.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meetings.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/v1/actas")]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status500InternalServerError)]
public sealed class ActasController(IActaApplication application) : ControllerBase
{
    private const string CollectionContent = """

        TABLA recibe contentJson como [{"actividad":"Actualizar documentación","responsable":"Tecnología"}]: cada fila contiene exactamente las claves configuradas y todas las celdas son strings; una celda puede estar vacía, una fila completa no. LISTA recibe ["Revisión de pendientes","Asignación de compromisos"]: solo strings no vacíos, conservando el orden. Una sección configurada obligatoria requiere al menos una fila/elemento; una opcional admite omisión, null o []. Se conservan las versiones originales; configurationJson nulo histórico solo admite contenido nulo y opcional. JSON máximo: 65536 caracteres por configuración o contenido.
        """;
    [HttpGet]
    [EndpointSummary("Mis actas: solo actas propias con ACTAS_GESTION")]
    [ProducesResponseType(typeof(ApiResponse<PagedActasDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] ActaQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.GetAsync(query, ct), "Actas consultadas correctamente."));

    [HttpGet("available-templates")]
    [EndpointSummary("Plantillas visibles con su última versión para crear actas")]
    [EndpointDescription("Requiere ACTAS_GESTION y lectura o gestión de plantillas del alcance correspondiente. Solo GLOBAL autorizadas y CENTRO del usuario. Gestión global no habilita centros ajenos. Siempre devuelve la última versión; una plantilla sin versión conserva canCreateActa=false.")]
    [ProducesResponseType(typeof(ApiResponse<PagedAvailableTemplatesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> AvailableTemplates([FromQuery] TemplateQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.GetAvailableTemplatesAsync(query, ct), "Plantillas disponibles consultadas correctamente."));

    [HttpGet("shared-with-me")]
    [EndpointSummary("Mis compartidas: actas de otros creadores donde soy participante interno; solo lectura")]
    [EndpointDescription("Identidad tomada del JWT y verificada en Authentication. No requiere ACTAS_GESTION ni ACTAS_LECTURA. Incluye todos los estados, con paginación y sin duplicados.")]
    [ProducesResponseType(typeof(ApiResponse<PagedActasDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Shared([FromQuery] ActaQuery query, CancellationToken ct)
    {
        ValidateReadRequest(paginated: true);
        return Ok(ApiResponse.Success(await application.GetSharedAsync(query, ct), "Actas compartidas consultadas correctamente."));
    }

    [HttpGet("{actaId:int}")]
    [EndpointSummary("Detalle original: creador con ACTAS_GESTION o participante interno en modo lectura")]
    [EndpointDescription("Un usuario ajeno recibe 404. La participación no habilita edición, asistencia ni cambios de estado. SUBTITULO conserva el título original en title y devuelve el texto particular del acta en contentJson; si el contenido histórico es nulo o no existe, devuelve el título original sin modificar registros.")]
    [ProducesResponseType(typeof(ApiResponse<ActaDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Detail(int actaId, CancellationToken ct)
    {
        ValidateReadRequest(paginated: false);
        return Ok(ApiResponse.Success(await application.GetByIdAsync(actaId, ct), "Acta consultada correctamente."));
    }

    private void ValidateReadRequest(bool paginated)
    {
        if (Request.ContentLength > 0 || Request.Headers.TransferEncoding.Count > 0 || Request.Query.Keys.Any(key =>
            !paginated || !(key.Equals("page", StringComparison.OrdinalIgnoreCase) || key.Equals("pageSize", StringComparison.OrdinalIgnoreCase))))
            throw MeetingsRequestException.Invalid("Esta consulta no acepta body ni parámetros de identidad; solo los parámetros documentados.");
    }

    [HttpPut("{actaId:int}")]
    [EndpointDescription("Solo el propietario con ACTAS_GESTION puede editar un BORRADOR. documentDate sigue siendo editable. sections sustituye el contenido: SUBTITULO admite contentJson como string no vacío; omitirlo o enviar null usa el título de la versión original. No modifica la plantilla. TEXTO FIXED permanece protegido." + CollectionContent)]
    [EndpointSummary("Editar título, fecha y contenido de un acta propia en BORRADOR")]
    [ProducesResponseType(typeof(ApiResponse<ActaDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int actaId, [FromBody] UpdateActaDto request, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.UpdateAsync(actaId, request, ct), "Acta actualizada correctamente."));

    [HttpPut("{actaId:int}/participants")]
    [ProducesResponseType(typeof(ApiResponse<ActaDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Participants(int actaId, [FromBody] UpdateActaParticipantsDto request, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.UpdateParticipantsAsync(actaId, request, ct), "Participantes actualizados correctamente."));

    [HttpPut("{actaId:int}/participants/{participantId:int}/attendance")]
    [ProducesResponseType(typeof(ApiResponse<ActaDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Attendance(int actaId, int participantId, [FromBody] UpdateAttendanceDto request, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.UpdateAttendanceAsync(actaId, participantId, request, ct), "Asistencia actualizada correctamente."));

    [HttpPatch("{actaId:int}/status")]
    [EndpointSummary("Publicar o anular un acta propia; ANULADA es terminal")]
    [ProducesResponseType(typeof(ApiResponse<ActaDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Status(int actaId, [FromBody] UpdateActaStatusDto request, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.ChangeStatusAsync(actaId, request, ct), "Estado actualizado correctamente."));

    [HttpPost]
    [EndpointDescription("documentDate se genera con la fecha actual de America/Bogota; solutionCenterCode se obtiene de la asignación vigente en Authentication validada mediante la identidad del JWT. No enviar esos campos: se rechazan con 400. Se requiere exactamente un centro válido. Idempotency-Key es un UUID: reusarlo devuelve 409 sin modificar el acta, incluso después de medianoche. SUBTITULO admite contentJson como string JSON no vacío; omisión/null usa title original. TEXTO FIXED y EDITABLE mantienen sus reglas." + CollectionContent)]
    [ProducesResponseType(typeof(ApiResponse<CreatedActaDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateActaDto request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse.Success(await application.CreateAsync(request, idempotencyKey, ct),
            "Acta creada. Consulte integration y notifications: una simulación no envía correos ni confirma reservas; ENVIADO indica aceptación SMTP, no entrega final."));
}
