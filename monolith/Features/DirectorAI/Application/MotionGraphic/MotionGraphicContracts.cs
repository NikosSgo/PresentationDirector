namespace LooselyCoupledMonolith.Features.DirectorAI.Application.MotionGraphic;

public sealed record MotionGraphicRequest(
    Guid ProjectId,
    Guid? UserId,
    string AccessToken,
    string Prompt,
    double StartSeconds,
    double DurationSeconds,
    int Width,
    int Height,
    int Fps);

/// <summary>
/// Returned when the plugin successfully rendered a motion graphic and registered it as a project asset.
/// The asset can be placed on the timeline at any time via add-asset-to-timeline.
/// </summary>
public sealed record MotionGraphicResult(
    Guid AssetId,
    string AssetName,
    string ComponentCode,
    string CompositionId,
    double DurationSeconds,
    string StorageKey);

/// <summary>
/// Returned when the plugin needs clarification before rendering.
/// </summary>
public sealed record MotionGraphicClarificationResult(string Clarification);
