namespace LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

public sealed class TimelineState
{
    public List<TrackState> Tracks { get; set; } = [];
    public List<TransitionState> Transitions { get; init; } = [];
    public WorkAreaState? WorkArea { get; set; }
    public int CanvasWidth { get; set; } = 1920;
    public int CanvasHeight { get; set; } = 1080;
    public double FrameRate { get; set; } = 30.0;
}

public sealed record TrackState
{
    public string TrackId { get; init; } = string.Empty;
    public string Kind { get; init; } = "video";
    public int SortOrder { get; init; }
    public List<ClipState> Clips { get; init; } = [];
}

public sealed record ClipState
{
    public string ClipId { get; init; } = string.Empty;
    public Guid? AssetId { get; init; }
    public double SourceInSeconds { get; init; }
    public double DurationSeconds { get; init; }
    public double StartTime { get; init; }
    public double Speed { get; init; } = 1.0;
    public double Volume { get; init; } = 1.0;
    public bool Enabled { get; init; } = true;
    public double? Opacity { get; init; }
    public SpatialConformMode SpatialConform { get; init; } = SpatialConformMode.Fit;
    public ClipTransformState? Transform { get; init; }
    public double? SplitTime { get; init; }
    public string? SourceNodeId { get; init; }
}

public sealed record TransitionState
{
    public string TransitionId { get; init; } = string.Empty;
    public string Type { get; init; } = "fade";
    public double DurationSeconds { get; init; }
    public string FromClipId { get; init; } = string.Empty;
    public string ToClipId { get; init; } = string.Empty;
}

public sealed record WorkAreaState
{
    public double StartTime { get; init; }
    public double EndTime { get; init; }
}

public enum SpatialConformMode
{
    Fit = 0,
    Fill = 1,
    Stretch = 2,
    None = 3
}

public sealed record ClipTransformState
{
    public double ScaleX { get; init; } = 1.0;
    public double ScaleY { get; init; } = 1.0;
    public double PositionX { get; init; }
    public double PositionY { get; init; }
    public double Rotation { get; init; }
    public double AnchorX { get; init; } = 0.5;
    public double AnchorY { get; init; } = 0.5;
}
