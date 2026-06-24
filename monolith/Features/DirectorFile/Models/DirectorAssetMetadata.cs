using System.Text.Json;
using System.Text.Json.Serialization;

namespace LooselyCoupledMonolith.Features.DirectorFile.Models;

/// <summary>
/// Rich, structured asset metadata persisted inside the asset's MetadataJson
/// column (jsonb) — this avoids a schema migration while still giving the editor
/// codec/bitrate/derivative info (plan 06 #9). Unknown user-supplied keys are
/// preserved via <see cref="Extra"/>.
/// </summary>
public sealed record DirectorAssetMetadata
{
    [JsonPropertyName("videoCodec")] public string? VideoCodec { get; init; }
    [JsonPropertyName("audioCodec")] public string? AudioCodec { get; init; }
    [JsonPropertyName("bitRate")] public long? BitRate { get; init; }
    [JsonPropertyName("audioChannels")] public int? AudioChannels { get; init; }
    [JsonPropertyName("sampleRate")] public int? SampleRate { get; init; }
    [JsonPropertyName("hasAudio")] public bool? HasAudio { get; init; }
    [JsonPropertyName("hasVideo")] public bool? HasVideo { get; init; }

    /// <summary>uploaded | ai | recorded | derived | url</summary>
    [JsonPropertyName("source")] public string? Source { get; init; }

    /// <summary>User-assigned organisational tags (plan 06 #10).</summary>
    [JsonPropertyName("tags")] public string[]? Tags { get; init; }

    // Storage keys of server-generated derivatives (plan 06 #7).
    [JsonPropertyName("posterKey")] public string? PosterKey { get; init; }
    [JsonPropertyName("spriteKey")] public string? SpriteKey { get; init; }
    [JsonPropertyName("spriteFrames")] public int? SpriteFrames { get; init; }
    [JsonPropertyName("peaksKey")] public string? PeaksKey { get; init; }

    // Round-trips any extra/legacy keys so we never destroy caller-provided JSON.
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static DirectorAssetMetadata Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new DirectorAssetMetadata();
        try { return JsonSerializer.Deserialize<DirectorAssetMetadata>(json, Options) ?? new DirectorAssetMetadata(); }
        catch (JsonException) { return new DirectorAssetMetadata(); }
    }

    public string ToJson() => JsonSerializer.Serialize(this, Options);

    public DirectorAssetMetadata WithProbe(MediaProbeResult probe) => this with
    {
        VideoCodec = probe.VideoCodec ?? VideoCodec,
        AudioCodec = probe.AudioCodec ?? AudioCodec,
        BitRate = probe.BitRate ?? BitRate,
        AudioChannels = probe.AudioChannels ?? AudioChannels,
        SampleRate = probe.SampleRate ?? SampleRate,
        HasAudio = probe.HasAudio,
        HasVideo = probe.HasVideo,
    };
}
