namespace LooselyCoupledMonolith.Features.DirectorFile.Models;

public sealed record MediaProbeResult
{
    public bool IsSuccess => Error is null;
    public string? Error { get; init; }
    public double? DurationSeconds { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public double? FrameRate { get; init; }
    public string? Codec { get; init; }
    public long? SizeBytes { get; init; }

    // Extended technical metadata (plan 06 #9). Stored in the asset MetadataJson
    // — no schema migration needed.
    public string? VideoCodec { get; init; }
    public string? AudioCodec { get; init; }
    public long? BitRate { get; init; }
    public int? AudioChannels { get; init; }
    public int? SampleRate { get; init; }
    public bool HasAudio { get; init; }
    public bool HasVideo { get; init; }
}
