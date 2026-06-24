namespace LooselyCoupledMonolith.Features.DirectorAI.Application.AutoChapters;

public sealed record AutoChaptersRequest(Guid ProjectId, Guid AssetId, Guid? UserId, string AccessToken = "");

public sealed record DetectedChapter(string Title, double StartSeconds, double EndSeconds);

public sealed record ChapterPlanResult(
    int ChapterCount, double TotalDuration, string AssetName,
    List<DetectedChapter> Chapters);
