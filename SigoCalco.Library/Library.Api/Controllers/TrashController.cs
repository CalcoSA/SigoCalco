using Microsoft.AspNetCore.Authorization;
using Library.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Library.Domain.Responses;
using Library.Api.Extensions;

namespace Library.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class TrashController : ControllerBase
    {
        private readonly ITrashApplication _trashApplication;
        private readonly ILogger<TrashController> _logger;

        public TrashController(ITrashApplication trashApplication,
            ILogger<TrashController> logger)
        {
            _trashApplication = trashApplication;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] int page = 1, [FromQuery] int take = 10)
        {
            try
            {
                var trash = await _trashApplication.GetAll(page, take);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = trash.items.Any() ? "Elementos de la papelera consultados correctamente." : "No hay elementos disponibles en esta página.",
                    Result = trash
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
                _logger.LogError(ex, "Error al consultar los elementos de la papelera.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar los elementos de la papelera.",
                    Result = new { }
                });
            }
        }

        [HttpPut("{trashId:int}/restore")]
        public async Task<IActionResult> Restore(int trashId, [FromQuery] int? documentVersionId = null)
        {
            try
            {
                var userLogin = User.GetUserLogin();

                if (string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
                        Result = new { }
                    });
                }

                await _trashApplication.Restore(trashId, documentVersionId, userLogin);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Elemento restaurado correctamente.",
                    Result = new
                    {
                        trash_id = trashId,
                        document_version_id = documentVersionId
                    }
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
            catch (ArgumentException ex)
            {
                return BadRequest(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al restaurar el elemento de papelera {TrashId}.", trashId);
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al restaurar el elemento de la papelera.",
                    Result = new { }
                });
            }
        }

        [HttpDelete("{trashId:int}/purge")]
        public async Task<IActionResult> Purge(int trashId, [FromQuery] int? documentVersionId = null, CancellationToken cancellationToken = default)
        {
            try
            {
                var userId = User.GetUserId();
                var userLogin = User.GetUserLogin();

                if (userId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
                        Result = new { }
                    });
                }

                var result = await _trashApplication.Purge(trashId, documentVersionId, userId.Value, userLogin, automatic: false, cancellationToken: cancellationToken);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Elemento eliminado definitivamente.",
                    Result = result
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
            catch (ArgumentException ex)
            {
                return BadRequest(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogWarning(ex, "No se pudo eliminar el elemento de papelera {TrashId}.", trashId);
                return Conflict(new ResponseApi
                {
                    IsSuccess = false,
                    Message = ex.Message,
                    Result = new { }
                });
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al eliminar definitivamente el elemento {TrashId}.", trashId);
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error durante la eliminación definitiva.",
                    Result = new { }
                });
            }
        }
    }
}