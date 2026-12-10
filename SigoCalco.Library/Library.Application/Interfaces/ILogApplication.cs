using Library.Domain.Dtos;

namespace Library.Application.Interfaces
{
    public interface ILogApplication
    {
        Task<PaginatedResultDto<LogDto>> GetAll(int page, int take, DateOnly? from, DateOnly? to);
    }
}