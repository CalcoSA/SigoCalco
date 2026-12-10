using Library.Domain.Models;

namespace Library.Domain.Interfaces
{
    public interface ITrashRepository : IRepository<Trash>
    {
        Task<(List<Trash> Items, List<Trash> Children, List<DocumentVersion> Versions, int Total)> GetAll(int page, int take);
        Task<List<Trash>> GetTrashedVersions(int documentId);
        Task Restore(int trashId, int? documentVersionId, Log log);
        Task<List<int>> GetPurgeCandidates(CancellationToken cancellationToken = default);
        Task<TrashPurgeBatch> PreparePurge(int trashId, int? documentVersionId, int? userId, string userLogin, bool automatic, CancellationToken cancellationToken = default);
        Task CompletePurge(TrashPurgeBatch batch, string userLogin, bool automatic, CancellationToken cancellationToken = default);
        Task FailPurge(TrashPurgeBatch batch, string userLogin, string error, CancellationToken cancellationToken = default);
    }
}