using Library.Infrastructure.Persistance.Data;
using Microsoft.EntityFrameworkCore;
using Library.Domain.Interfaces;
using Library.Domain.Models;

namespace Library.Infrastructure.Persistance.Repositories
{
    public class LogRepository : Repository<Log>, ILogRepository
    {
        private readonly SigoCalcoContext _context;

        public LogRepository(SigoCalcoContext context) : base(context)
        {
            _context = context;
        }

        /// <summary>
        /// Consulta que obtiene de manera paginada los registros de auditoría,
        /// aplicando opcionalmente un rango de fechas en UTC y ordenando
        /// los resultados desde el registro más reciente hasta el más antiguo.
        /// </summary>
        /// <param name="page">Type: int - Número de página a consultar</param>
        /// <param name="take">Type: int - Cantidad de registros por página</param>
        /// <param name="from">Type: DateTime? - Fecha inicial inclusiva de la consulta en UTC</param>
        /// <param name="to">Type: DateTime? - Fecha final exclusiva de la consulta en UTC</param>
        /// <returns>Type: Tuple - Lista de registros de auditoría y cantidad total de registros que coinciden con los filtros aplicados</returns>
        public async Task<(List<Log> Items, int Total)> GetAll(int page, int take, DateTime? from, DateTime? to)
        {
            var query = _context.Set<Log>()
                .AsNoTracking()
                .AsQueryable();

            if (from.HasValue)
            {
                query = query.Where(x => x.created_at >= from.Value);
            }

            if (to.HasValue)
            {
                query = query.Where(x => x.created_at < to.Value);
            }

            var total = await query.CountAsync();

            var skip = ((long)page - 1) * take;

            if (skip >= total)
            {
                return (new List<Log>(), total);
            }

            var items = await query
                .OrderByDescending(x => x.created_at)
                .ThenByDescending(x => x.log_id)
                .Skip((int)skip)
                .Take(take)
                .ToListAsync();

            return (items, total);
        }
    }
}