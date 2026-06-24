namespace LooselyCoupledMonolith.Features.DirectorFile.Storage;

public sealed class LocalDirectorAssetStorage(
    string rootPath
) : IDirectorAssetStorage
{
    public async Task UploadAsync(string storageKey, Stream content, CancellationToken ct)
    {
        var filePath = ResolvePath(storageKey);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

        await using var target = File.Create(filePath);
        await content.CopyToAsync(target, ct);
    }

    public Task<Stream> OpenReadAsync(string storageKey, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var filePath = ResolvePath(storageKey);
        Stream stream = File.OpenRead(filePath);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storageKey, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var filePath = ResolvePath(storageKey);
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }

        return Task.CompletedTask;
    }

    public Task<string?> GetPresignedUploadUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct)
        => Task.FromResult<string?>(null);

    public Task<string?> GetPresignedDownloadUrlAsync(string storageKey, TimeSpan expiry, CancellationToken ct)
        => Task.FromResult<string?>(null);

    private string ResolvePath(string storageKey) =>
        Path.Combine(rootPath, storageKey.Replace('/', Path.DirectorySeparatorChar));
}
