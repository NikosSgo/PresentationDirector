namespace LooselyCoupledMonolith.Features.DirectorFile.Storage;

public interface IDirectorAssetStorage
{
    Task UploadAsync(string storageKey, Stream content, CancellationToken ct);
    Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct);
    Task DeleteAsync(string storageKey, CancellationToken ct);

    /// <summary>
    /// Generates a presigned PUT URL for direct upload by a worker (no permanent credentials needed).
    /// Returns null when the storage provider does not support presigned URLs (e.g. local filesystem).
    /// </summary>
    Task<string?> GetPresignedUploadUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct);

    /// <summary>
    /// Generates a presigned GET URL for direct download.
    /// Returns null when the storage provider does not support presigned URLs.
    /// </summary>
    Task<string?> GetPresignedDownloadUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct);
}
