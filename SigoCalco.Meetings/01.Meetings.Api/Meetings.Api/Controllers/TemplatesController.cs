using Meetings.Application.Dtos;
using Meetings.Api.Responses;
using Meetings.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Meetings.Api.Controllers;

[ApiController]
[Authorize]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status401Unauthorized)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status403Forbidden)]
[ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status500InternalServerError)]
[Route("api/v1/templates")]
public sealed class TemplatesController(ITemplateApplication application) : ControllerBase
{
    private const string SectionContracts = """

        TABLA configura entre 1 y 100 columns: {"columns":[{"key":"actividad","label":"Actividad"},{"key":"responsable","label":"Responsable"}]}. Claves únicas de hasta 64 caracteres (letra ASCII inicial, luego letras, dígitos o _), etiquetas no vacías de hasta 200. LISTA configura {"mode":"BULLET"} o {"mode":"NUMBERED"}. El contenido se diligencia en el acta, no en la plantilla. Las configuraciones históricas nulas permanecen como marcadores opcionales sin contenido; para diligenciarlas cree una nueva versión configurada.
        """;
    [HttpPost]
    [EndpointSummary("Crear plantilla con nombre globalmente único")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<CreatedTemplateDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Create([FromBody] CreateTemplateDto request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse.Success(await application.CreateAsync(request, ct), "Plantilla creada correctamente."));

    [HttpPost("{templateId:int}/versions")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [EndpointDescription("Crea una versión inmutable. TEXTO admite FIXED/EDITABLE; SUBTITULO usa title como valor predeterminado del acta, configurationJson:null e isRequired:false. El subtítulo particular se edita en contentJson del acta, sin modificar esta versión." + SectionContracts)]
    [ProducesResponseType(typeof(ApiResponse<TemplateVersionDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateVersion(int templateId, [FromBody] CreateTemplateVersionDto request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse.Success(await application.CreateVersionAsync(templateId, request, ct), "Versión creada correctamente."));

    [HttpGet]
    [EndpointDescription("GLOBAL requiere lectura o gestión global. CENTRO requiere lectura o gestión de centro y pertenencia a ese centro, también para Administrador. Los filtros se aplican dentro del conjunto autorizado antes del conteo y la paginación.")]
    [ProducesResponseType(typeof(ApiResponse<PagedTemplatesDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Get([FromQuery] TemplateQuery query, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.GetAsync(query, ct), "Plantillas consultadas correctamente."));

    [HttpPost("with-version")]
    [EndpointSummary("Crear plantilla única con primera versión y secciones, de manera atómica")]
    [EndpointDescription("La gestión GLOBAL y CENTRO conserva permisos independientes; CENTRO requiere pertenencia al centro." + SectionContracts)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<CreatedTemplateWithVersionDto>), StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateWithVersion([FromBody] CreateTemplateWithVersionDto request, CancellationToken ct) =>
        StatusCode(StatusCodes.Status201Created, ApiResponse.Success(await application.CreateWithVersionAsync(request, ct), "Plantilla y primera versión creadas correctamente."));

    [HttpGet("{templateId:int}/versions")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<IReadOnlyList<TemplateVersionDto>>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Versions(int templateId, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.GetVersionsAsync(templateId, ct), "Versiones consultadas correctamente."));

    [HttpPut("{templateId:int}")]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ApiResponse<object>), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ApiResponse<TemplateDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int templateId, [FromBody] UpdateTemplateDto request, CancellationToken ct) =>
        Ok(ApiResponse.Success(await application.UpdateAsync(templateId, request, ct), "Metadatos actualizados correctamente."));
}

