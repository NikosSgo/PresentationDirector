using LooselyCoupledMonolith.Features.DirectorFile.Models;

namespace LooselyCoupledMonolith.Features.DirectorFile;

public interface IMediaProbeService
{
    Task<MediaProbeResult> ProbeAsync(
        string filePath,
        string originalFileName,
        string contentType,
        CancellationToken ct = default);
}
