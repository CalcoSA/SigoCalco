using Microsoft.AspNetCore.Authorization;
using Library.Application.Interfaces;
using Library.Domain.Responses;
using Microsoft.AspNetCore.Mvc;
using Library.Api.Extensions;
using Library.Domain.Dtos;
using System.Data;

namespace Library.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class PermissionController : ControllerBase
    {
        private readonly IPermissionApplication _permissionApplication;
        private readonly ILogger<PermissionController> _logger;

        public PermissionController(IPermissionApplication permissionApplication,
            ILogger<PermissionController> logger)
        {
            _permissionApplication = permissionApplication;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            try
            {
                var permissions = (await _permissionApplication.GetAll()).ToList();

                if (!permissions.Any())
                {
                    return Ok(new ResponseApi
                    {
                        IsSuccess = false,
                        Message = "No hay permisos registrados.",
                        Result = permissions
                    });
                }

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Permisos consultados correctamente.",
                    Result = permissions
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar todos los permisos.");

                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar los permisos.",
                    Result = new { }
                });
            }
        }

        [HttpGet("roles")]
        public async Task<IActionResult> GetAllWithRoles()
        {
            try
            {
                var permissions = (await _permissionApplication.GetAllWithRoles()).ToList();

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = permissions.Any() ? "Permisos y roles consultados correctamente." : "No hay permisos registrados.",
                    Result = permissions
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error al consultar los permisos globales y sus roles asociados.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar los permisos y sus roles asociados.",
                    Result = new { }
                });
            }
        }

        [HttpPut("{permissionId:int}/roles")]
        public async Task<IActionResult> UpdateRoles(int permissionId, [FromBody] UpdatePermissionRolesDto request)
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

                var roleIds = await _permissionApplication.UpdateRoles(permissionId, request, userId.Value, userLogin);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = "Roles asociados al permiso actualizados correctamente.",
                    Result = new
                    {
                        permission_id = permissionId,
                        role_ids = roleIds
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
                _logger.LogError(ex, "Error al actualizar los roles asociados al permiso {PermissionId}.", permissionId);
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al actualizar los roles asociados al permiso.",
                    Result = new { }
                });
            }
        }
    }
}