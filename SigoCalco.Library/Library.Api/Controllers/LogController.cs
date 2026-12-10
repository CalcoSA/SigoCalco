using Microsoft.AspNetCore.Authorization;
using Library.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Library.Domain.Responses;

namespace Library.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    [Authorize]
    public class LogController : ControllerBase
    {
        private readonly ILogApplication _logApplication;
        private readonly ILogger<LogController> _logger;

        public LogController(ILogApplication logApplication,
            ILogger<LogController> logger)
        {
            _logApplication = logApplication;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] int page = 1, [FromQuery] int take = 10, [FromQuery] DateOnly? from = null, [FromQuery] DateOnly? to = null)
        {
            try
            {
                var logs = await _logApplication.GetAll(page, take, from, to);

                return Ok(new ResponseApi
                {
                    IsSuccess = true,
                    Message = logs.items.Any() ? "Registros de auditoría consultados correctamente." : "No se encontraron registros de auditoría para los filtros indicados.",
                    Result = logs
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
                _logger.LogError(ex, "Error al consultar los registros de auditoría.");
                return StatusCode(500, new ResponseApi
                {
                    IsSuccess = false,
                    Message = "Ocurrió un error al consultar los registros de auditoría.",
                    Result = new { }
                });
            }
        }
    }
}