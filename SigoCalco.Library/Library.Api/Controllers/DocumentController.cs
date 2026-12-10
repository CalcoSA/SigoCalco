using Microsoft.AspNetCore.Authorization;
using Library.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Library.Domain.Responses;
using Library.Api.Extensions;
using Library.Domain.Dtos;
using FluentValidation;
using System.Data;

namespace Library.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class DocumentController : ControllerBase
    {
        private readonly IValidator<CreateDocumentDto> _createDocumentValidator;
        private readonly IDocumentApplication _documentApplication;
        private readonly ILogger<DocumentController> _logger;

        public DocumentController(IValidator<CreateDocumentDto> createDocumentValidator,
            IDocumentApplication documentApplication,
            ILogger<DocumentController> logger)
        {
            _createDocumentValidator = createDocumentValidator;
            _documentApplication = documentApplication;
            _logger = logger;
        }

        [HttpGet("folder/{folderId:int}")]
        public async Task<IActionResult> GetByFolderId(int folderId)
        {
            try
            {
                var roleId = User.GetRoleId();

                if (roleId is null)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene un rol válido.",
                        Result = new { }
                    });
                }

                if (folderId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador de la carpeta no es válido.",
                        Result = new { }
                    });
                }

                var documents = (await _documentApplication.GetByFolderId(folderId, roleId.Value)).ToList();

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = documents.Any()
                        ? "Documentos consultados correctamente."
                        : "No hay documentos disponibles en esta carpeta.",
                    Result = documents
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar los documentos de la carpeta.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar los documentos.",
                    Result = new { }
                });
            }
        }

        [HttpGet("versions/{documentVersionId:int}/preview")]
        public async Task<IActionResult> Preview(int documentVersionId, CancellationToken cancellationToken)
        {
            return await GetFile(documentVersionId, true, cancellationToken);
        }

        [HttpGet("versions/{documentVersionId:int}/download")]
        public async Task<IActionResult> Download(int documentVersionId, CancellationToken cancellationToken)
        {
            return await GetFile(documentVersionId, false, cancellationToken);
        }

        private async Task<IActionResult> GetFile(int documentVersionId, bool preview, CancellationToken cancellationToken)
        {
            try
            {
                var roleId = User.GetRoleId();

                if (roleId is null)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene un rol válido.",
                        Result = new { }
                    });
                }

                if (documentVersionId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador de la versión no es válido.",
                        Result = new { }
                    });
                }

                var document = await _documentApplication.GetFile(documentVersionId, roleId.Value, preview, cancellationToken);

                Response.Headers["Cache-Control"] = "no-store";
                Response.Headers["X-Content-Type-Options"] = "nosniff";

                if (preview)
                {
                    Response.Headers["Content-Disposition"] = "inline";

                    return File(document.content, document.content_type);
                }

                return File(document.content, "application/octet-stream", document.document_name);
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (NotSupportedException ex)
            {
                return StatusCode(415, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (OperationCanceledException)
                when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al recuperar la versión {DocumentVersionId}.", documentVersionId);
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al recuperar el documento.",
                    Result = new { }
                });
            }
        }

        [HttpGet("{documentId:int}")]
        public async Task<IActionResult> GetById(int documentId)
        {
            try
            {
                var roleId = User.GetRoleId();

                if (roleId is null)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene un rol válido.",
                        Result = new { }
                    });
                }

                if (documentId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador del documento no es válido.",
                        Result = new { }
                    });
                }

                var document = await _documentApplication.GetById(documentId, roleId.Value);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Información del documento consultada correctamente.",
                    Result = document
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar la información del documento {DocumentId}.", documentId);
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar la información del documento.",
                    Result = new { }
                });
            }
        }

        [HttpPost]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Create([FromForm] int folder_id, IFormFile? file, CancellationToken cancellationToken)
        {
            try
            {
                var userId = User.GetUserId();
                var roleId = User.GetRoleId();
                var userLogin = User.GetUserLogin();
                var userName = User.GetUserName();

                if (userId is null || roleId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100 || userName is { Length: > 250 })
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
                        Result = new { }
                    });
                }

                if (file is null || file.Length == 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "Debe seleccionar un archivo válido.",
                        Result = new { }
                    });
                }

                using var content = file.OpenReadStream();

                var request = new CreateDocumentDto
                {
                    folder_id = folder_id,
                    document_name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim(),
                    content_type = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType.Trim(),
                    content = content
                };

                var validation = await _createDocumentValidator.ValidateAsync(request, cancellationToken);

                if (!validation.IsValid)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "La solicitud no es válida.",
                        Result = validation.Errors
                            .Select(x => x.ErrorMessage)
                            .ToList()
                    });
                }

                var documentId = await _documentApplication.Create(request, userId.Value, roleId.Value, userLogin, userName, cancellationToken);

                return StatusCode(201, new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Documento cargado correctamente.",
                    Result = new
                    {
                        document_id = documentId,
                        folder_id = folder_id,
                        version_number = 1
                    }
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (DuplicateNameException ex)
            {
                return Conflict(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar el documento.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al cargar el documento.",
                    Result = new { }
                });
            }
        }

        [HttpPost("{documentId:int}/versions")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> CreateVersion(int documentId, IFormFile? file, CancellationToken cancellationToken)
        {
            try
            {
                var userId = User.GetUserId();
                var roleId = User.GetRoleId();
                var userLogin = User.GetUserLogin();
                var userName = User.GetUserName();

                if (userId is null || roleId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100 || userName is { Length: > 250 })
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
                        Result = new { }
                    });
                }

                if (documentId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador del documento no es válido.",
                        Result = new { }
                    });
                }

                if (file is null || file.Length == 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "Debe seleccionar un archivo válido.",
                        Result = new { }
                    });
                }

                var document = await _documentApplication.GetById(documentId, roleId.Value);

                using var content = file.OpenReadStream();

                var request = new CreateDocumentDto
                {
                    folder_id = document.folder_id,
                    document_name = Path.GetFileName(file.FileName.Replace('\\', '/')).Trim(),
                    content_type = string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType.Trim(),
                    content = content
                };

                var validation = await _createDocumentValidator.ValidateAsync(request, cancellationToken);

                if (!validation.IsValid)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "La solicitud no es válida.",
                        Result = validation.Errors
                            .Select(x => x.ErrorMessage)
                            .ToList()
                    });
                }

                var documentVersion = await _documentApplication.CreateVersion(documentId, request, userId.Value, roleId.Value, userLogin, userName, cancellationToken);

                return StatusCode(201, new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Nueva versión cargada correctamente.",
                    Result = documentVersion
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (DuplicateNameException ex)
            {
                return Conflict(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al cargar una nueva versión del documento.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al cargar la nueva versión.",
                    Result = new { }
                });
            }
        }

        [HttpDelete("versions/{documentVersionId:int}")]
        public async Task<IActionResult> DeleteVersion(int documentVersionId)
        {
            try
            {
                var userId = User.GetUserId();
                var roleId = User.GetRoleId();
                var userLogin = User.GetUserLogin();
                var userName = User.GetUserName();

                if (userId is null || roleId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100 || userName is { Length: > 250 })
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
                        Result = new { }
                    });
                }

                if (documentVersionId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador de la versión no es válido.",
                        Result = new { }
                    });
                }

                var trashId = await _documentApplication.DeleteVersion(documentVersionId, userId.Value, roleId.Value, userLogin, userName);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Versión enviada correctamente a la papelera.",
                    Result = new
                    {
                        document_version_id = documentVersionId,
                        trash_id = trashId
                    }
                });
            }
            catch (UnauthorizedAccessException ex)
            {
                return StatusCode(403, new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (DuplicateNameException ex)
            {
                return Conflict(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al enviar la versión a la papelera.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al enviar la versión a la papelera.",
                    Result = new { }
                });
            }
        }
    }
}