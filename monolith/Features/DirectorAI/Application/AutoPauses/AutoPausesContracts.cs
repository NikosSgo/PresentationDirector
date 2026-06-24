namespace LooselyCoupledMonolith.Features.DirectorAI.Application.AutoPauses;

public sealed record AutoPausesRequest(Guid ProjectId, Guid AssetId, Guid? UserId, double Threshold = 0.5, string AccessToken = "");

public sealed record DetectedPause(double StartSeconds, double EndSeconds, double GapSeconds);

public sealed record TranscriptWord(string Text, double Start, double End);

public sealed record TranscriptSegment(double Start, double End, string Text);

public sealed record PauseAnalysisResult(
    string AssetId,
    string AssetName,
    double TotalDuration,
    double DefaultThreshold,
    int PauseCount,
    double RemovedSeconds,
    List<DetectedPause> Pauses,
    List<TranscriptWord> TranscriptWords,
    List<TranscriptSegment> TranscriptSegments);
