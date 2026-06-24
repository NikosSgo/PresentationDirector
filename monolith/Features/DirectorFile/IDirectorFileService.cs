using LooselyCoupledMonolith.Features.DirectorFile.Models;

namespace LooselyCoupledMonolith.Features.DirectorFile;

public interface IDirectorFileService
{
    Task<StoredFileInfo> StoreAsync(
        ProjectFileRef destination,
        Stream content,
        string? originalFileName = null,
        string contentType = "application/octet-stream",
        bool probe = false,
        CancellationToken ct = default);

    Task<Stream> OpenReadAsync(
        ProjectFileRef fileRef,
        CancellationToken ct = default);

    Task DeleteAsync(
        ProjectFileRef fileRef,
        CancellationToken ct = default);

    Task<StoredFileInfo> CopyAsync(
        ProjectFileRef source,
        ProjectFileRef destination,
        bool probe = false,
        CancellationToken ct = default);

    Task<string?> GetUploadUrlAsync(
        ProjectFileRef destination,
        TimeSpan expiry,
        CancellationToken ct = default);

    Task<string?> GetDownloadUrlAsync(
        ProjectFileRef fileRef,
        TimeSpan expiry,
        CancellationToken ct = default);

    ITempDirectory CreateTempDirectory(string context);

    Task<MediaProbeResult> ProbeAsync(
        string filePath,
        string originalFileName,
        string contentType,
        CancellationToken ct = default);
}
