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
        private readonly IFolderApplication _folderApplication;
        private readonly ILogger<FolderController> _logger;

        public FolderController(IValidator<CreateFolderDto> createFolderValidator,
            IFolderApplication folderApplication,
            ILogger<FolderController> logger)
        {
            _createFolderValidator = createFolderValidator;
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
    }
}