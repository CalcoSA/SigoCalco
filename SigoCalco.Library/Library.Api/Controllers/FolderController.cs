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
    public class FolderController : ControllerBase
    {
        private readonly IValidator<CreateFolderDto> _createFolderValidator;
        private readonly IValidator<UpdateFolderDto> _updateFolderValidator;
        private readonly IValidator<MoveFolderDto> _moveFolderValidator;
        private readonly IFolderApplication _folderApplication;
        private readonly ILogger<FolderController> _logger;

        public FolderController(IValidator<CreateFolderDto> createFolderValidator,
            IValidator<UpdateFolderDto> updateFolderValidator,
            IValidator<MoveFolderDto> moveFolderValidator,
            IFolderApplication folderApplication,
            ILogger<FolderController> logger)
        {
            _createFolderValidator = createFolderValidator;
            _updateFolderValidator = updateFolderValidator;
            _moveFolderValidator = moveFolderValidator;
            _folderApplication = folderApplication;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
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

                var folders = (await _folderApplication.GetAll(roleId.Value)).ToList();

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = folders.Any() ? "Carpetas consultadas correctamente." : "No hay carpetas disponibles para el usuario.",
                    Result = folders
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar todas las carpetas.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar las carpetas.",
                    Result = new { }
                });
            }
        }

        [HttpGet("{folderId:int}")]
        public async Task<IActionResult> GetById(int folderId)
        {
            try
            {
                if (folderId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador de la carpeta no es válido.",
                        Result = new { }
                    });
                }

                var folder = await _folderApplication.GetById(folderId);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Carpeta consultada correctamente.",
                    Result = folder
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
                _logger.LogError(ex, "Error al consultar la carpeta.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar la carpeta.",
                    Result = new { }
                });
            }
        }

        [HttpPost]
        public async Task<IActionResult> Create([FromBody] CreateFolderDto request)
        {
            try
            {
                var userId = User.GetUserId();
                var roleId = User.GetRoleId();
                var userLogin = User.GetUserLogin();

                if (userId is null || roleId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
                        Result = new { }
                    });
                }

                var validation = await _createFolderValidator.ValidateAsync(request);

                if (!validation.IsValid)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "La solicitud no es válida.",
                        Result = validation.Errors.Select(x => x.ErrorMessage).ToList()
                    });
                }

                var folderId = await _folderApplication.Create(request, userId.Value, roleId.Value, userLogin);

                return StatusCode(201, new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Carpeta creada correctamente.",
                    Result = new { folder_id = folderId }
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
                _logger.LogError(ex, "Error al crear la carpeta.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al crear la carpeta.",
                    Result = new { }
                });
            }
        }

        [HttpPut("{folderId:int}")]
        public async Task<IActionResult> Update(int folderId, [FromBody] UpdateFolderDto request)
        {
            try
            {
                var userId = User.GetUserId();
                var roleId = User.GetRoleId();
                var userLogin = User.GetUserLogin();

                if (userId is null || roleId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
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

                var validation = await _updateFolderValidator.ValidateAsync(request);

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

                await _folderApplication.Update(folderId, request, userId.Value, roleId.Value, userLogin);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Carpeta actualizada correctamente.",
                    Result = new { folder_id = folderId }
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
                _logger.LogError(ex, "Error al actualizar la carpeta.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al actualizar la carpeta.",
                    Result = new { }
                });
            }
        }

        [HttpPut("{folderId:int}/move")]
        public async Task<IActionResult> Move(int folderId, [FromBody] MoveFolderDto request)
        {
            try
            {
                var userId = User.GetUserId();
                var roleId = User.GetRoleId();
                var userLogin = User.GetUserLogin();

                if (userId is null || roleId is null || string.IsNullOrWhiteSpace(userLogin) || userLogin.Length > 100)
                {
                    return Unauthorized(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El token no contiene los claims requeridos.",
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

                var validation = await _moveFolderValidator.ValidateAsync(request);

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

                await _folderApplication.Move(folderId, request, userId.Value, roleId.Value, userLogin);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Carpeta movida correctamente.",
                    Result = new
                    {
                        folder_id = folderId,
                        parent_folder_id = request.parent_folder_id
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
                _logger.LogError(ex, "Error al mover la carpeta.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al mover la carpeta.",
                    Result = new { }
                });
            }
        }

        [HttpDelete("{folderId:int}")]
        public async Task<IActionResult> Delete(int folderId)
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

                if (folderId <= 0)
                {
                    return BadRequest(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "El identificador de la carpeta no es válido.",
                        Result = new { }
                    });
                }

                var trashId = await _folderApplication.Delete(folderId, userId.Value, roleId.Value, userLogin, userName);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Carpeta enviada correctamente a la papelera.",
                    Result = new
                    {
                        folder_id = folderId,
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
                _logger.LogError(ex, "Error al enviar la carpeta a la papelera.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al enviar la carpeta a la papelera.",
                    Result = new { }
                });
            }
        }
    }
}