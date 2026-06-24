using LooselyCoupledMonolith.Features.DirectorFile.Models;

namespace LooselyCoupledMonolith.Features.DirectorFile.AssetProcessing;

public sealed record AssetDerivatives
{
    /// <summary>Local path to a poster JPEG, if one was generated.</summary>
    public string? PosterPath { get; init; }
    /// <summary>Local path to a horizontal sprite sheet JPEG, if generated.</summary>
    public string? SpritePath { get; init; }
    public int SpriteFrames { get; init; }
    /// <summary>Normalised (0..1) audio peaks, if the asset has audio.</summary>
    public float[]? Peaks { get; init; }
}

public interface IAssetDerivativeGenerator
{
    /// <summary>
    /// Generates poster / sprite / audio-peaks derivatives for a media file using
    /// ffmpeg. Best-effort: any individual derivative that fails is simply omitted
    /// so probing never fails because of it (plan 06 #7).
    /// </summary>
    Task<AssetDerivatives> GenerateAsync(string inputPath, MediaProbeResult probe, string workDir, CancellationToken ct);
}
