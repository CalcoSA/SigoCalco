using Library.Domain.Dtos;

namespace Library.Application.Interfaces
{
    public interface ITrashApplication
    {
        Task<PaginatedResultDto<TrashItemDto>> GetAll(int page, int take);
        Task Restore(int trashId, int? documentVersionId, string userLogin);
        Task<List<int>> GetPurgeCandidates(CancellationToken cancellationToken = default);
        Task<TrashPurgeResultDto> Purge(int trashId, int? documentVersionId, int? userId, string userLogin, bool automatic, CancellationToken cancellationToken = default);
    }
}