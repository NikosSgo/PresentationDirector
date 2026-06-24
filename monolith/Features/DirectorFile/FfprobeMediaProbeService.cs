using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorFile.Models;

namespace LooselyCoupledMonolith.Features.DirectorFile;

public sealed class FfprobeMediaProbeService : IMediaProbeService
{
    public async Task<MediaProbeResult> ProbeAsync(
        string filePath,
        string originalFileName,
        string contentType,
        CancellationToken ct)
    {
        if (!LooksLikeSupportedMedia(originalFileName, contentType))
        {
            return new MediaProbeResult
            {
                Error = "Unsupported asset type. Director accepts video, audio, and image files."
            };
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "ffprobe",
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        startInfo.ArgumentList.Add("-v");
        startInfo.ArgumentList.Add("error");
        startInfo.ArgumentList.Add("-print_format");
        startInfo.ArgumentList.Add("json");
        startInfo.ArgumentList.Add("-show_format");
        startInfo.ArgumentList.Add("-show_streams");
        startInfo.ArgumentList.Add(filePath);

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return ProbeFailed("Could not start ffprobe.");
            }

            var outputTask = process.StandardOutput.ReadToEndAsync(ct);
            var errorTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);

            var output = await outputTask;
            var error = await errorTask;

            if (process.ExitCode != 0)
            {
                return ProbeFailed(string.IsNullOrWhiteSpace(error) ? "ffprobe failed." : error.Trim());
            }

            return ParseProbeJson(output);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return ProbeFailed($"ffprobe is not available: {exception.Message}");
        }
        catch (JsonException exception)
        {
            return ProbeFailed($"ffprobe returned invalid JSON: {exception.Message}");
        }
    }

    private static MediaProbeResult ParseProbeJson(string output)
    {
        using var document = JsonDocument.Parse(output);
        var root = document.RootElement;

        var duration = TryGetFormatDuration(root);
        int? width = null;
        int? height = null;
        double? frameRate = null;
        string? codec = null;
        string? videoCodec = null;
        string? audioCodec = null;
        int? audioChannels = null;
        int? sampleRate = null;
        var hasAudio = false;
        var hasVideo = false;

        if (root.TryGetProperty("streams", out var streams) && streams.ValueKind == JsonValueKind.Array)
        {
            foreach (var stream in streams.EnumerateArray())
            {
                var codecType = GetString(stream, "codec_type");
                if (codecType == "video")
                {
                    // Skip cover-art / attached pictures masquerading as video streams.
                    if (stream.TryGetProperty("disposition", out var disp) &&
                        disp.ValueKind == JsonValueKind.Object &&
                        GetInt32(disp, "attached_pic") == 1) continue;
                    hasVideo = true;
                    width ??= GetInt32(stream, "width");
                    height ??= GetInt32(stream, "height");
                    frameRate ??= ParseFrameRate(GetString(stream, "avg_frame_rate"))
                                  ?? ParseFrameRate(GetString(stream, "r_frame_rate"));
                    videoCodec ??= GetString(stream, "codec_name");
                    duration ??= GetDoubleFromString(stream, "duration");
                }
                else if (codecType == "audio")
                {
                    hasAudio = true;
                    audioCodec ??= GetString(stream, "codec_name");
                    audioChannels ??= GetInt32(stream, "channels");
                    var sr = GetString(stream, "sample_rate");
                    if (sr is not null && int.TryParse(sr, out var srVal)) sampleRate ??= srVal;
                }
            }
        }

        codec = videoCodec ?? audioCodec;
        long? bitRate = null;
        if (root.TryGetProperty("format", out var fmt))
        {
            var br = GetString(fmt, "bit_rate");
            if (br is not null && long.TryParse(br, out var brVal)) bitRate = brVal;
        }

        return new MediaProbeResult
        {
            DurationSeconds = duration,
            Width = width,
            Height = height,
            FrameRate = frameRate,
            Codec = codec,
            VideoCodec = videoCodec,
            AudioCodec = audioCodec,
            BitRate = bitRate,
            AudioChannels = audioChannels,
            SampleRate = sampleRate,
            HasAudio = hasAudio,
            HasVideo = hasVideo
        };
    }

    private static MediaProbeResult ProbeFailed(string error) =>
        new() { Error = error };

    private static bool LooksLikeSupportedMedia(string fileName, string contentType)
    {
        if (contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase) ||
            contentType.StartsWith("audio/", StringComparison.OrdinalIgnoreCase) ||
            contentType.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var extension = Path.GetExtension(fileName);
        return extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".mov", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".mkv", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".webm", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".avi", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".mp3", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".m4a", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".wav", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".aac", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".flac", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);
    }

    private static double? TryGetFormatDuration(JsonElement root)
    {
        if (!root.TryGetProperty("format", out var format))
        {
            return null;
        }

        return GetDoubleFromString(format, "duration");
    }

    private static string? GetString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.ValueKind == JsonValueKind.String
            ? property.GetString()
            : null;

    private static int? GetInt32(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var property) && property.TryGetInt32(out var value)
            ? value
            : null;

    private static double? GetDoubleFromString(JsonElement element, string propertyName)
    {
        var text = GetString(element, propertyName);
        return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    private static double? ParseFrameRate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || value == "0/0")
        {
            return null;
        }

        var parts = value.Split('/', StringSplitOptions.TrimEntries);
        if (parts.Length == 2 &&
            double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var numerator) &&
            double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var denominator) &&
            denominator != 0)
        {
            return numerator / denominator;
        }

        return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
            ? parsed
            : null;
    }
}
