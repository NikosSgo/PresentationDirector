namespace DirectorWorkers;

/// <summary>
/// Timeline state models reconstructed from execution plan nodes.
/// Mirror of the monolith's TimelineState but without dependencies on it.
/// </summary>
public sealed class WorkerTimelineState
{
    public List<WorkerTrackState> Tracks { get; set; } = [];
    public List<WorkerTransitionState> Transitions { get; init; } = [];
    public List<WorkerMotionGraphicState> MotionGraphics { get; set; } = [];
    public List<WorkerTextOverlayState> TextOverlays { get; set; } = [];
    public WorkerWorkAreaState? WorkArea { get; set; }
    public string? SubtitlesSrt { get; set; }
    public string SubtitleMode { get; set; } = "hard";
    public WorkerSubtitleStyle? SubtitleStyle { get; set; }
    public int CanvasWidth { get; set; } = 1920;
    public int CanvasHeight { get; set; } = 1080;
    public double FrameRate { get; set; } = 30.0;
}

public sealed record WorkerTrackState
{
    public string TrackId { get; init; } = string.Empty;
    public string Kind { get; init; } = "video";
    public int SortOrder { get; init; }
    public List<WorkerClipState> Clips { get; init; } = [];
}

public sealed record WorkerClipState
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
    public WorkerSpatialConformMode SpatialConform { get; init; } = WorkerSpatialConformMode.Fit;
    // Frame-averaging motion blur (0 = off, 1 = strongest) — smears fast camera/clip
    // movement so punch-ins and pans feel less staccato. Applied during render via tmix.
    public double MotionBlur { get; init; }
    // Fade in/out durations (clip-local seconds, 0 = none). Video fades from/to black,
    // audio fades silence; applied at the end of the per-clip render chain.
    public double FadeInSeconds { get; init; }
    public double FadeOutSeconds { get; init; }
    public WorkerClipTransformState? Transform { get; init; }
    public double? SplitTime { get; init; }
    public string? SourceNodeId { get; init; }
    // Keyframes are mutable so they can be added by subsequent add-keyframe operations;
    // the property has no init setter so `with` copies leave it as a fresh list (correct
    // for split/merge, where the derived clip starts keyframe-free).
    public List<WorkerKeyframe> Keyframes { get; } = [];
    // Spotlight (focus-blur) effects attached to this clip — same mutability rationale.
    public List<WorkerSpotlightState> Spotlights { get; } = [];
}

// Focus-blur "spotlight": everything outside the region is blurred + darkened, with a
// feathered edge, optionally only during a clip-local time window. Region is normalised
// to the clip frame (0..1): (X,Y) top-left, (W,H) size. Feather is a fraction of the
// frame short edge; Intensity 0..1 scales blur strength + darkening.
public sealed record WorkerSpotlightState
{
    public string Id { get; init; } = string.Empty;
    public double X { get; init; } = 0.3;
    public double Y { get; init; } = 0.3;
    public double W { get; init; } = 0.4;
    public double H { get; init; } = 0.4;
    public double Feather { get; init; } = 0.1;
    public double Intensity { get; init; } = 0.6;
    public double? StartSeconds { get; init; }
    public double? DurationSeconds { get; init; }
}

// Timeline-level text overlay rendered with drawtext (lower-thirds, titles, callouts),
// independent of the subtitle (ASS) and motion-graphic layers. Position is normalised
// 0..1 of the canvas; Start/Duration are absolute timeline seconds.
public sealed record WorkerTextOverlayState
{
    public string TextId { get; init; } = string.Empty;
    public string Text { get; init; } = string.Empty;
    public int FontSize { get; init; } = 48;
    public string Color { get; init; } = "#FFFFFF";
    public double X { get; init; } = 0.5;
    public double Y { get; init; } = 0.85;
    public double StartSeconds { get; init; }
    public double DurationSeconds { get; init; } = 3;
    public string? BackgroundColor { get; init; }
    public double BackgroundOpacity { get; init; } = 0.5;
    public double OutlineWidth { get; init; } = 2;
    public string OutlineColor { get; init; } = "#000000";
    public bool Bold { get; init; }
    public string Animation { get; init; } = "none"; // none | fade | slide-up
}

public sealed record WorkerKeyframe
{
    public string Id { get; init; } = string.Empty;
    public string Property { get; init; } = string.Empty;
    public double TimeSeconds { get; init; }
    public double Value { get; init; }
    public string Easing { get; init; } = "linear";
    public double Cp1X { get; init; } = 0.4;
    public double Cp1Y { get; init; }
    public double Cp2X { get; init; } = 0.2;
    public double Cp2Y { get; init; } = 1.0;
}

public sealed record WorkerTransitionState
{
    public string TransitionId { get; init; } = string.Empty;
    public string Type { get; init; } = "fade";
    public double DurationSeconds { get; init; }
    public string FromClipId { get; init; } = string.Empty;
    public string ToClipId { get; init; } = string.Empty;
}

public sealed record WorkerWorkAreaState
{
    public double StartTime { get; init; }
    public double EndTime { get; init; }
}

public enum WorkerSpatialConformMode
{
    Fit = 0,
    Fill = 1,
    Stretch = 2,
    None = 3
}

public sealed record WorkerClipTransformState
{
    public double ScaleX { get; init; } = 1.0;
    public double ScaleY { get; init; } = 1.0;
    public double PositionX { get; init; }
    public double PositionY { get; init; }
    public double Rotation { get; init; }
    public double AnchorX { get; init; } = 0.5;
    public double AnchorY { get; init; } = 0.5;
}

public sealed record WorkerSubtitleStyle
{
    public int FontSize { get; init; } = 22;
    public string FontName { get; init; } = "Arial";
    public string PrimaryColor { get; init; } = "#FFFFFF";
    public string OutlineColor { get; init; } = "#000000";
    public double OutlineWidth { get; init; } = 2;
    public string Position { get; init; } = "bottom-center";
    public int MarginBottom { get; init; } = 30;
    public bool Bold { get; init; }
}

public sealed record WorkerMotionGraphicState
{
    public string GraphicId { get; init; } = string.Empty;
    public string CompositionId { get; init; } = string.Empty;
    public double StartSeconds { get; init; }
    public double DurationSeconds { get; init; }
    public string StorageKey { get; init; } = string.Empty;
    public string Prompt { get; init; } = string.Empty;
}
