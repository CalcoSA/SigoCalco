using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface ILogRepository : IRepository<Log>
    {
        Task<(List<Log> Items, int Total)> GetAll(int page, int take, DateTime? from, DateTime? to);
    }
}