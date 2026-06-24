namespace LooselyCoupledMonolith.Features.DirectorAI.Application.AutoSubtitles;

public sealed record AutoSubtitlesRequest(Guid ProjectId, Guid AssetId, Guid? UserId, string AccessToken = "");

public sealed record SubtitlePlanResult(
    Guid PatchId,
    string SrtContent,
    int SegmentCount,
    double DurationSeconds,
    string AssetName,
    string? VttContent = null);
