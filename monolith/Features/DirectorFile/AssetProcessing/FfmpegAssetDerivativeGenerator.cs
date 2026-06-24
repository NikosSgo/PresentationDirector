using System.Diagnostics;
using System.Globalization;
using LooselyCoupledMonolith.Features.DirectorFile.Models;
using Microsoft.Extensions.Logging;

namespace LooselyCoupledMonolith.Features.DirectorFile.AssetProcessing;

public sealed class FfmpegAssetDerivativeGenerator(
    ILogger<FfmpegAssetDerivativeGenerator> logger
) : IAssetDerivativeGenerator
{
    private const int SpriteFrameCount = 16;
    private const int PeakBuckets = 400;

    public async Task<AssetDerivatives> GenerateAsync(
        string inputPath, MediaProbeResult probe, string workDir, CancellationToken ct)
    {
        string? posterPath = null;
        string? spritePath = null;
        var spriteFrames = 0;
        float[]? peaks = null;

        var duration = probe.DurationSeconds ?? 0;

        if (probe.HasVideo && duration > 0)
        {
            posterPath = await TryGeneratePosterAsync(inputPath, duration, workDir, ct);
            (spritePath, spriteFrames) = await TryGenerateSpriteAsync(inputPath, duration, workDir, ct);
        }

        if (probe.HasAudio)
        {
            peaks = await TryGeneratePeaksAsync(inputPath, ct);
        }

        return new AssetDerivatives
        {
            PosterPath = posterPath,
            SpritePath = spritePath,
            SpriteFrames = spriteFrames,
            Peaks = peaks,
        };
    }

    private async Task<string?> TryGeneratePosterAsync(string input, double duration, string workDir, CancellationToken ct)
    {
        var output = Path.Combine(workDir, "poster.jpg");
        var seek = Math.Max(0, Math.Min(duration * 0.25, duration - 0.1)).ToString("0.###", CultureInfo.InvariantCulture);
        var ok = await RunFfmpegAsync(
            $"-y -ss {seek} -i \"{input}\" -frames:v 1 -vf scale=320:-2 -q:v 4 \"{output}\"", ct);
        return ok && File.Exists(output) ? output : null;
    }

    private async Task<(string?, int)> TryGenerateSpriteAsync(string input, double duration, string workDir, CancellationToken ct)
    {
        var output = Path.Combine(workDir, "sprite.jpg");
        // Spread SpriteFrameCount frames across the whole clip into one horizontal strip.
        var fps = (SpriteFrameCount / duration).ToString("0.######", CultureInfo.InvariantCulture);
        var ok = await RunFfmpegAsync(
            $"-y -i \"{input}\" -vf \"fps={fps},scale=160:-2,tile={SpriteFrameCount}x1\" -frames:v 1 -q:v 5 \"{output}\"", ct);
        return ok && File.Exists(output) ? (output, SpriteFrameCount) : (null, 0);
    }

    private async Task<float[]?> TryGeneratePeaksAsync(string input, CancellationToken ct)
    {
        try
        {
            // Decode to mono 16-bit PCM at a low rate and bucket abs-max amplitudes.
            using var process = NewFfmpeg($"-i \"{input}\" -ac 1 -ar 4000 -f s16le -");
            process.StartInfo.RedirectStandardOutput = true;
            process.Start();

            await using var stdout = process.StandardOutput.BaseStream;
            using var ms = new MemoryStream();
            await stdout.CopyToAsync(ms, ct);
            await process.WaitForExitAsync(ct);
            if (process.ExitCode != 0) return null;

            var bytes = ms.GetBuffer();
            var sampleCount = (int)(ms.Length / 2);
            if (sampleCount <= 0) return null;

            var peaks = new float[PeakBuckets];
            var samplesPerBucket = Math.Max(1, sampleCount / PeakBuckets);
            for (var b = 0; b < PeakBuckets; b++)
            {
                var start = b * samplesPerBucket;
                if (start >= sampleCount) break;
                var end = Math.Min(start + samplesPerBucket, sampleCount);
                short max = 0;
                for (var i = start; i < end; i++)
                {
                    var s = (short)(bytes[i * 2] | (bytes[i * 2 + 1] << 8));
                    var abs = (short)Math.Abs((int)s);
                    if (abs > max) max = abs;
                }
                peaks[b] = max / 32768f;
            }
            return peaks;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Audio peak generation failed");
            return null;
        }
    }

    private async Task<bool> RunFfmpegAsync(string arguments, CancellationToken ct)
    {
        try
        {
            using var process = NewFfmpeg(arguments);
            process.Start();
            // Drain stderr so the pipe buffer never blocks the process.
            _ = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            return process.ExitCode == 0;
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ffmpeg derivative command failed: {Args}", arguments);
            return false;
        }
    }

    private static Process NewFfmpeg(string arguments) => new()
    {
        StartInfo = new ProcessStartInfo
        {
            FileName = "ffmpeg",
            Arguments = arguments,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        }
    };
}
