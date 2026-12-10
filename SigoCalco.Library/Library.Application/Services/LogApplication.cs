using Library.Application.Interfaces;
using Library.Domain.Interfaces;
using Library.Domain.Dtos;
using AutoMapper;

namespace Library.Application.Services
{
    public class LogApplication : ILogApplication
    {
        private readonly ILogRepository _logRepository;
        private readonly IMapper _mapper;

        public LogApplication(ILogRepository logRepository,
            IMapper mapper)
        {
            _logRepository = logRepository;
            _mapper = mapper;
        }

        /// <summary>
        /// Método que recibe la solicitud del controlador para consultar
        /// de manera paginada los registros de auditoría, validando
        /// los parámetros de paginación y el rango de fechas solicitado,
        /// y convirtiendo las fechas de Colombia a UTC para su consulta.
        /// </summary>
        /// <param name="page">Type: int - Número de página a consultar</param>
        /// <param name="take">Type: int - Cantidad de registros por página</param>
        /// <param name="from">Type: DateOnly? - Fecha inicial del rango de consulta</param>
        /// <param name="to">Type: DateOnly? - Fecha final del rango de consulta</param>
        /// <returns>Type: PaginatedResultDto LogDto - Resultado paginado de los registros de auditoría</returns>
        public async Task<PaginatedResultDto<LogDto>> GetAll(int page, int take, DateOnly? from, DateOnly? to)
        {
            if (page <= 0)
                throw new ArgumentException("El número de página debe ser mayor que cero.");

            if (take <= 0)
                throw new ArgumentException("La cantidad de registros debe ser mayor que cero.");

            if (from.HasValue && to.HasValue && from.Value > to.Value)
                throw new ArgumentException("La fecha inicial no puede ser superior a la fecha final.");

            if (from is { Year: < 1000 } || to is { Year: < 1000 } || to == DateOnly.MaxValue)
            {
                throw new ArgumentException("El rango de fechas solicitado no es válido.");
            }

            DateTime? fromUtc = from.HasValue
                ? from.Value
                    .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                    .AddHours(5)
                : null;

            DateTime? toUtc = to.HasValue
                ? to.Value
                    .AddDays(1)
                    .ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
                    .AddHours(5)
                : null;

            var (items, total) = await _logRepository.GetAll(page, take, fromUtc, toUtc);

            var responseLogs = _mapper.Map<List<LogDto>>(items);

            return new PaginatedResultDto<LogDto>
            {
                items = responseLogs,
                total = total,
                page = page,
                take = take,
                pages = (int)Math.Ceiling((double)total / take)
            };
        }
    }
}