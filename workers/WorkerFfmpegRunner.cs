using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using DirectorWorkers.Contracts;

namespace DirectorWorkers;

/// <summary>
/// Runs ffmpeg processes and parses progress output.
/// No dependencies on the monolith — works purely with file paths and CancellationToken.
/// </summary>
public sealed class WorkerFfmpegRunner
{
    internal static void RunFfmpeg(
        string arguments,
        double durationSeconds,
        Action<double>? progressCallback,
        Action<string>? debugCallback = null)
    {
        using var activity = DirectorTelemetry.Source.StartActivity("ffmpeg.render");
        activity?.SetTag("ffmpeg.duration_seconds", durationSeconds);
        activity?.SetTag("ffmpeg.args_length", arguments.Length);
        var swatch = Stopwatch.StartNew();

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = arguments,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();

        var stderrBuilder = new StringBuilder();
        var progressRegex = new Regex(@"time=(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)");
        double lastReportedProgress = 0;
        int stderrLineCount = 0;

        while (!process.StandardError.EndOfStream)
        {
            var line = process.StandardError.ReadLine();

            if (string.IsNullOrWhiteSpace(line))
                continue;

            stderrBuilder.AppendLine(line);
            stderrLineCount++;

            // Log stderr lines that don't look like progress stats (filter out frame= fps= q= lines)
            if (!line.StartsWith("frame=") && !line.StartsWith("size=") && !line.StartsWith("video:"))
                debugCallback?.Invoke(line);

            if (progressCallback is not null)
            {
                var match = progressRegex.Match(line);
                if (match.Success)
                {
                    var currentProgress = ParseFfmpegTime(match) / durationSeconds;
                    var progressValue = Math.Min(100.0, Math.Max(0.0, currentProgress * 100.0));

                    if (progressValue > lastReportedProgress + 1.0 || progressValue >= 100.0)
                    {
                        lastReportedProgress = progressValue;
                        progressCallback(progressValue);
                    }
                }
            }
        }

        process.WaitForExit();
        swatch.Stop();

        var stderr = stderrBuilder.ToString();

        activity?.SetTag("ffmpeg.wall_seconds", Math.Round(swatch.Elapsed.TotalSeconds, 1));
        activity?.SetTag("ffmpeg.exit_code", process.ExitCode);
        activity?.SetTag("ffmpeg.stderr_lines", stderrLineCount);
        if (process.ExitCode != 0)
        {
            activity?.SetStatus(ActivityStatusCode.Error, "ffmpeg non-zero exit");
            throw new InvalidOperationException($"ffmpeg failed: {TrimForError(stderr)}");
        }
    }

    /// <summary>True if the media file has at least one audio stream. Used so the filtergraph
    /// can emit silence for audioless clips instead of crashing ("[N:a] matches no streams").
    /// On any probe failure assumes audio IS present (preserves prior behaviour).</summary>
    internal static bool HasAudioStream(string path)
    {
        try
        {
            using var probe = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = "ffprobe",
                    Arguments = $"-v error -select_streams a -show_entries stream=index -of csv=p=0 {Quote(path)}",
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            probe.Start();
            var output = probe.StandardOutput.ReadToEnd();
            probe.WaitForExit();
            return !string.IsNullOrWhiteSpace(output);
        }
        catch
        {
            return true;
        }
    }

    internal static void RunFfmpegSimple(string arguments)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "ffmpeg",
                Arguments = arguments,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };

        process.Start();
        var stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg failed: {TrimForError(stderr)}");
        }
    }

    private static double ParseFfmpegTime(Match match)
    {
        var hours = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var minutes = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var seconds = double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        return TimeSpan.FromHours(hours).TotalSeconds
             + TimeSpan.FromMinutes(minutes).TotalSeconds
             + seconds;
    }

    internal static string Quote(string value) =>
        $"\"{value.Replace("\"", "\\\"")}\"";

    internal static string FormatInvariant(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    internal static string SafeFileName(string fileName)
    {
        var cleaned = string.Join("_", fileName.Split(Path.GetInvalidFileNameChars(), StringSplitOptions.RemoveEmptyEntries));
        return string.IsNullOrWhiteSpace(cleaned) ? "source.bin" : cleaned;
    }

    internal static string TrimForError(string value)
    {
        var trimmed = value.Trim();
        return trimmed.Length <= 1200 ? trimmed : trimmed[^1200..];
    }
}
