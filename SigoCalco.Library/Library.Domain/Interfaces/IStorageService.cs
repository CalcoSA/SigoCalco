namespace Library.Domain.Interfaces
{
    public interface IStorageService
    {
        Task<string> Upload(Guid versionUuid, Stream content, string contentType, CancellationToken cancellationToken = default);
        Task Download(string objectKey, Stream destination, CancellationToken cancellationToken = default);
        Task Delete(string objectKey, CancellationToken cancellationToken = default);
    }
}