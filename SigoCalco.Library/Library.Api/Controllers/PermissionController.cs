using Microsoft.AspNetCore.Authorization;
using Library.Application.Interfaces;
using Library.Domain.Responses;
using Microsoft.AspNetCore.Mvc;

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
    }
}