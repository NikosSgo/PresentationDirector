using LooselyCoupledMonolith.Features.DirectorFile.Models;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;

namespace LooselyCoupledMonolith.Features.DirectorFile;

public sealed class DirectorFileService : IDirectorFileService
{
    private readonly IDirectorAssetStorage _storage;
    private readonly DirectorFileStorageKeyBuilder _keyBuilder;
    private readonly IMediaProbeService _probeService;

    public DirectorFileService(
        IDirectorAssetStorage storage,
        DirectorFileStorageKeyBuilder keyBuilder,
        IMediaProbeService probeService)
    {
        _storage = storage;
        _keyBuilder = keyBuilder;
        _probeService = probeService;
    }

    public async Task<StoredFileInfo> StoreAsync(
        ProjectFileRef destination, Stream content,
        string? originalFileName, string contentType,
        bool probe, CancellationToken ct)
    {
        var storageKey = _keyBuilder.BuildKey(destination);
        await _storage.UploadAsync(storageKey, content, ct);

        MediaProbeResult? probeResult = null;
        if (probe)
        {
            using var temp = CreateTempDirectory("probe");
            var tempPath = System.IO.Path.Combine(temp.Path, "file");
            await using (var fs = File.Create(tempPath))
            {
                content.Position = 0;
                await content.CopyToAsync(fs, ct);
            }
            probeResult = await _probeService.ProbeAsync(tempPath, originalFileName ?? "file", contentType, ct);
        }

        return new StoredFileInfo
        {
            StorageKey = storageKey,
            Name = originalFileName ?? Path.GetFileName(storageKey),
            ContentType = contentType,
            DurationSeconds = probeResult?.DurationSeconds,
            Width = probeResult?.Width,
            Height = probeResult?.Height,
        };
    }

    public async Task<Stream> OpenReadAsync(ProjectFileRef fileRef, CancellationToken ct)
    {
        var storageKey = _keyBuilder.BuildKey(fileRef);
        return await _storage.OpenReadAsync(storageKey, ct);
    }

    public Task DeleteAsync(ProjectFileRef fileRef, CancellationToken ct)
    {
        var storageKey = _keyBuilder.BuildKey(fileRef);
        return _storage.DeleteAsync(storageKey, ct);
    }

    public async Task<StoredFileInfo> CopyAsync(
        ProjectFileRef source, ProjectFileRef destination,
        bool probe, CancellationToken ct)
    {
        var sourceKey = _keyBuilder.BuildKey(source);
        var destKey = _keyBuilder.BuildKey(destination);

        await using var stream = await _storage.OpenReadAsync(sourceKey, ct);
        await _storage.UploadAsync(destKey, stream, ct);

        MediaProbeResult? probeResult = null;
        if (probe)
        {
            stream.Position = 0;
            using var temp = CreateTempDirectory("copy-probe");
            var tempPath = await temp.WriteStreamAsync("source", stream, ct);
            probeResult = await _probeService.ProbeAsync(tempPath, "copy", "video/mp4", ct);
        }

        return new StoredFileInfo
        {
            StorageKey = destKey,
            Name = Path.GetFileName(destination.RelativePath),
            ContentType = "application/octet-stream",
            DurationSeconds = probeResult?.DurationSeconds,
            Width = probeResult?.Width,
            Height = probeResult?.Height,
        };
    }

    public Task<string?> GetUploadUrlAsync(ProjectFileRef destination, TimeSpan expiry, CancellationToken ct)
    {
        var key = _keyBuilder.BuildKey(destination);
        return _storage.GetPresignedUploadUrlAsync(key, expiry, ct);
    }

    public Task<string?> GetDownloadUrlAsync(ProjectFileRef fileRef, TimeSpan expiry, CancellationToken ct)
    {
        var key = _keyBuilder.BuildKey(fileRef);
        return _storage.GetPresignedDownloadUrlAsync(key, expiry, ct);
    }

    public ITempDirectory CreateTempDirectory(string context)
        => new TempDirectory(context);

    public Task<MediaProbeResult> ProbeAsync(string filePath, string originalFileName, string contentType, CancellationToken ct)
        => _probeService.ProbeAsync(filePath, originalFileName, contentType, ct);
}
