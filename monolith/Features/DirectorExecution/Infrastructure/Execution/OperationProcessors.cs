using System.Diagnostics;
using System.Globalization;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorFile;
using LooselyCoupledMonolith.Features.DirectorFile.Models;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class FfmpegRunner(
    IDirectorExecutionRepository executionRepository)
{
    public async Task RunFfmpegAsync(
        string arguments,
        double durationSeconds,
        Guid executionId,
        Guid nodeId,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct)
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

        var stderrBuilder = new StringBuilder();
        var progressRegex = new System.Text.RegularExpressions.Regex(
            @"time=(\d{2}):(\d{2}):(\d{2}(?:\.\d+)?)");
        double lastReportedProgress = 0;

        while (!process.StandardError.EndOfStream)
        {
            var line = await process.StandardError.ReadLineAsync(ct);

            if (string.IsNullOrWhiteSpace(line))
                continue;

            stderrBuilder.AppendLine(line);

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
                        await progressCallback(progressValue, ct);
                    }
                }
            }

            if (ct.IsCancellationRequested || await IsNodeCanceledAsync(executionId, nodeId, ct))
            {
                TryKillProcess(process);
                throw new OperationCanceledException("Execution node was canceled.");
            }
        }

        await process.WaitForExitAsync(CancellationToken.None);

        var stderr = stderrBuilder.ToString();

        if (process.ExitCode != 0)
        {
            throw new InvalidOperationException($"ffmpeg failed: {TrimForError(stderr)}");
        }
    }

    private static double ParseFfmpegTime(System.Text.RegularExpressions.Match match)
    {
        var hours = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var minutes = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        var seconds = double.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
        return TimeSpan.FromHours(hours).TotalSeconds
             + TimeSpan.FromMinutes(minutes).TotalSeconds
             + seconds;
    }

    private async Task<bool> IsNodeCanceledAsync(Guid executionId, Guid nodeId, CancellationToken ct)
    {
        var current = await executionRepository.GetByIdAsync(executionId, ct);
        if (current is null)
            return true;

        if (current.Status == DirectorExecutionModel.ExecutionStatus.Canceled)
            return true;

        var node = current.Nodes.FirstOrDefault(n => n.Id == nodeId);
        return node?.Status == DirectorExecutionNodeModel.NodeStatus.Canceled;
    }

    internal static void TryKillProcess(Process process)
    {
        try
        {
            if (!process.HasExited)
                process.Kill(entireProcessTree: true);
        }
        catch
        {
        }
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

public sealed class FfmpegTrimOperationProcessor(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorFileService fileService,
    FfmpegRunner ffmpeg
) : IOperationProcessor
{
    private static readonly HttpClient UploadClient = new();

    public string OperationType => "add-asset-to-timeline";

    public IReadOnlyList<string> GetOutputKeys(string instructionJson) => ["default"];

    public async Task<IReadOnlyList<DirectorArtifactModel>> ExecuteAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls = null,
        IReadOnlyDictionary<string, string?>? outputStorageKeys = null)
    {
        var outputUploadUrl = outputUploadUrls?.GetValueOrDefault("default");
        var outputStorageKey = outputStorageKeys?.GetValueOrDefault("default");
        var payload = ReadPayload(node.InstructionJson);
        if (!payload.TryGetProperty("assetId", out var assetIdElement) ||
            assetIdElement.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(assetIdElement.GetString(), out var assetId))
        {
            throw new InvalidOperationException("Execution node payload must contain assetId.");
        }

        var asset = await projectReadQueries.GetAssetAsync(execution.ProjectId, assetId, ct);
        if (asset is null)
            throw new InvalidOperationException("Source asset not found.");

        var sourceInSeconds = ReadDouble(payload, "sourceInSeconds", 0.0);
        var durationSeconds = Math.Min(
            ReadDouble(payload, "durationSeconds", asset.DurationSeconds ?? 10.0),
            asset.DurationSeconds ?? ReadDouble(payload, "durationSeconds", 10.0));

        if (durationSeconds <= 0)
            durationSeconds = 1.0;

        using var workDir = fileService.CreateTempDirectory($"{execution.Id:N}/{node.Id:N}");

        var inputPath = workDir.CreateFilePath(SafeFileName(asset.OriginalFileName));
        var outputPath = workDir.CreateFilePath("preview.mp4");

        var sourceRef = new ProjectFileRef
        {
            ProjectId = execution.ProjectId,
            Category = FileCategory.Asset,
            RelativePath = $"{asset.AssetId:D}/{SafeFileName(asset.OriginalFileName)}"
        };

        await using (var source = await fileService.OpenReadAsync(sourceRef, ct))
        await using (var target = File.Create(inputPath))
        {
            await source.CopyToAsync(target, ct);
        }

        var arguments =
            $"-y -ss {FfmpegRunner.FormatInvariant(sourceInSeconds)} -i {FfmpegRunner.Quote(inputPath)} " +
            $"-t {FfmpegRunner.FormatInvariant(durationSeconds)} " +
            "-map 0:v:0 -map 0:a? -vf scale='min(1280,iw)':-2 " +
            "-c:v libx264 -preset veryfast -crf 28 -c:a aac -movflags +faststart " +
            FfmpegRunner.Quote(outputPath);

        await ffmpeg.RunFfmpegAsync(
            arguments, durationSeconds,
            execution.Id, node.Id,
            progressCallback, ct);

        if (!File.Exists(outputPath))
            throw new InvalidOperationException("ffmpeg produced no output file.");

        var effectiveStorageKey = outputStorageKey
            ?? $"projects/{execution.ProjectId:D}/generated/{node.OperationType}/{execution.Id:N}_{node.Id:N}/preview.mp4";

        if (outputUploadUrl is not null)
        {
            // Upload directly to project storage via presigned URL — no temp bucket hop.
            await using var output = File.OpenRead(outputPath);
            using var httpContent = new StreamContent(output);
            httpContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
            var response = await UploadClient.PutAsync(outputUploadUrl, httpContent, ct);
            response.EnsureSuccessStatusCode();
        }
        else
        {
            var outputRef = new ProjectFileRef
            {
                ProjectId = execution.ProjectId,
                Category = FileCategory.Generated,
                RelativePath = $"{node.OperationType}/{execution.Id:N}_{node.Id:N}/preview.mp4"
            };
            await using var output = File.OpenRead(outputPath);
            var stored = await fileService.StoreAsync(outputRef, output, "preview.mp4", "video/mp4", ct: ct);
            effectiveStorageKey = stored.StorageKey;
        }

        var metadataJson = JsonSerializer.Serialize(new
        {
            sourceAssetId = asset.AssetId,
            sourceAssetName = asset.Name,
            sourceFileName = asset.OriginalFileName,
            node.OperationType,
            sourceInSeconds,
            durationSeconds,
            contentType = "video/mp4"
        });

        return [DirectorArtifactModel.Create(
            execution.Id,
            $"{node.OperationType}-preview.mp4",
            "preview-video",
            node.Id,
            effectiveStorageKey,
            metadataJson)];
    }

    private static JsonElement ReadPayload(string instructionJson)
    {
        using var document = JsonDocument.Parse(instructionJson);
        if (!document.RootElement.TryGetProperty("payload", out var payload) ||
            payload.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("Execution instruction must contain payload object.");
        }

        return payload.Clone();
    }

    private static double ReadDouble(JsonElement payload, string propertyName, double fallback)
    {
        if (!payload.TryGetProperty(propertyName, out var value))
            return fallback;

        return value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            ? number
            : fallback;
    }

    private static string SafeFileName(string fileName) =>
        FfmpegRunner.SafeFileName(fileName);
}

public sealed class MergeClipsOperationProcessor(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorFileService fileService,
    FfmpegRunner ffmpeg
) : IOperationProcessor
{
    private static readonly HttpClient UploadClient = new();

    public string OperationType => "merge-clips";

    public IReadOnlyList<string> GetOutputKeys(string instructionJson) => ["default"];

    public async Task<IReadOnlyList<DirectorArtifactModel>> ExecuteAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls = null,
        IReadOnlyDictionary<string, string?>? outputStorageKeys = null)
    {
        var outputUploadUrl = outputUploadUrls?.GetValueOrDefault("default");
        var outputStorageKey = outputStorageKeys?.GetValueOrDefault("default");
        var (clipIds, mergedDuration) = ParseMergePayload(node.InstructionJson);
        var clipInfos = ResolveClipInfos(execution, clipIds);

        if (clipInfos.Count < 2)
            throw new InvalidOperationException("Merge requires at least 2 clips.");

        using var workDir = fileService.CreateTempDirectory($"{execution.Id:N}/{node.Id:N}");

        var tempPaths = new List<string>();
        try
        {
            foreach (var info in clipInfos)
            {
                var tempPath = workDir.CreateFilePath($"{info.AssetId:N}.mp4");
                var asset = await projectReadQueries.GetAssetAsync(execution.ProjectId, info.AssetId, ct);
                if (asset is null)
                    throw new InvalidOperationException($"Asset {info.AssetId} not found for merged clip.");

                var assetRef = new ProjectFileRef
                {
                    ProjectId = execution.ProjectId,
                    Category = FileCategory.Asset,
                    RelativePath = $"{asset.AssetId:D}/{FfmpegRunner.SafeFileName(asset.OriginalFileName)}"
                };

                await using (var source = await fileService.OpenReadAsync(assetRef, ct))
                await using (var target = File.Create(tempPath))
                {
                    await source.CopyToAsync(target, ct);
                }

                tempPaths.Add(tempPath);
            }

            var filterParts = new List<string>();
            var concatInputs = new List<string>();

            for (int i = 0; i < clipInfos.Count; i++)
            {
                var info = clipInfos[i];
                var dur = FfmpegRunner.FormatInvariant(info.DurationSeconds);

                filterParts.Add(
                    $"[{i}:v]trim=start_frame=0:duration={dur},setpts=PTS-STARTPTS," +
                    $"scale=1280:720:force_original_aspect_ratio=decrease," +
                    $"pad=1280:720:(ow-iw)/2:(oh-ih)/2," +
                    $"setsar=1,format=yuv420p[v{i}]");
                filterParts.Add($"[{i}:a]atrim=start=0:duration={dur},asetpts=PTS-STARTPTS[a{i}]");
                concatInputs.Add($"[v{i}][a{i}]");
            }

            var inputArgs = string.Join(" ", tempPaths.Select(p => $"-i {FfmpegRunner.Quote(p)}"));
            var filterGraph = string.Join("; ", filterParts);
            var concatSection = $"{string.Join("", concatInputs)}concat=n={clipInfos.Count}:v=1:a=1[v][a]";

            var outputPath = workDir.CreateFilePath("merged.mp4");
            var arguments =
                $"-y {inputArgs} " +
                $"-filter_complex {FfmpegRunner.Quote($"{filterGraph}; {concatSection}")} " +
                "-map \"[v]\" -map \"[a]\" " +
                "-c:v libx264 -preset veryfast -crf 28 -c:a aac -movflags +faststart " +
                FfmpegRunner.Quote(outputPath);

            var totalDuration = clipInfos.Sum(info => info.DurationSeconds);
            await ffmpeg.RunFfmpegAsync(
                arguments, totalDuration,
                execution.Id, node.Id,
                progressCallback, ct);

            if (!File.Exists(outputPath))
                throw new InvalidOperationException("ffmpeg produced no output file for merge.");

            var effectiveStorageKey = outputStorageKey
                ?? $"projects/{execution.ProjectId:D}/generated/{node.OperationType}/{execution.Id:N}_{node.Id:N}/merged.mp4";

            if (outputUploadUrl is not null)
            {
                await using var output = File.OpenRead(outputPath);
                using var httpContent = new StreamContent(output);
                httpContent.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("video/mp4");
                var response = await UploadClient.PutAsync(outputUploadUrl, httpContent, ct);
                response.EnsureSuccessStatusCode();
            }
            else
            {
                var outputRef = new ProjectFileRef
                {
                    ProjectId = execution.ProjectId,
                    Category = FileCategory.Generated,
                    RelativePath = $"{node.OperationType}/{execution.Id:N}_{node.Id:N}/merged.mp4"
                };
                await using var output = File.OpenRead(outputPath);
                var stored = await fileService.StoreAsync(outputRef, output, "merged.mp4", "video/mp4", ct: ct);
                effectiveStorageKey = stored.StorageKey;
            }

            var metadataJson = JsonSerializer.Serialize(new
            {
                node.OperationType,
                clipCount = clipInfos.Count,
                totalDuration,
                contentType = "video/mp4",
                clipIds
            });

            return [DirectorArtifactModel.Create(
                execution.Id,
                "merge-clips-output.mp4",
                "merged-video",
                node.Id,
                effectiveStorageKey,
                metadataJson)];
        }
        finally
        {
            foreach (var tempPath in tempPaths)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); }
                catch { }
            }
        }
    }

    private sealed record ClipInfo(Guid AssetId, double SourceInSeconds, double DurationSeconds);

    private static (IReadOnlyList<string> ClipIds, double MergedDuration) ParseMergePayload(
        string instructionJson)
    {
        using var document = JsonDocument.Parse(instructionJson);
        var root = document.RootElement;

        if (!root.TryGetProperty("payload", out var payload) || payload.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("Merge instruction must contain payload object.");

        if (!payload.TryGetProperty("clipIds", out var clipIdsProp) ||
            clipIdsProp.ValueKind != JsonValueKind.Array)
            throw new InvalidOperationException("Merge payload must contain clipIds array.");

        var clipIds = new List<string>();
        foreach (var item in clipIdsProp.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(item.GetString()))
                continue;
            clipIds.Add(item.GetString()!);
        }

        if (clipIds.Count < 2)
            throw new InvalidOperationException("Merge requires at least 2 clip IDs.");

        var mergedDuration = 10.0;
        if (payload.TryGetProperty("mergedDurationSeconds", out var durProp) &&
            durProp.ValueKind == JsonValueKind.Number)
        {
            durProp.TryGetDouble(out mergedDuration);
        }

        return (clipIds.AsReadOnly(), mergedDuration);
    }

    private static List<ClipInfo> ResolveClipInfos(
        DirectorExecutionModel execution,
        IReadOnlyList<string> clipIds)
    {
        var results = new List<ClipInfo>();

        foreach (var clipId in clipIds)
        {
            results.Add(ResolveClipInfo(execution, clipId));
        }

        return results;
    }

    private static ClipInfo ResolveClipInfo(
        DirectorExecutionModel execution,
        string clipId)
    {
        if (clipId.EndsWith(".split"))
        {
            return ResolveSplitRightHalf(execution, clipId);
        }

        var clipNode = execution.Nodes.FirstOrDefault(n =>
            n.Metadata.TryGetValue("patchOperationId", out var opId) &&
            opId == clipId);

        if (clipNode is null)
            throw new InvalidOperationException(
                $"Clip operation {clipId} not found in execution plan.");

        var info = ParseClipNode(clipNode);

        var splitTarget = execution.Nodes.FirstOrDefault(n =>
            n.OperationType == "split-clip" &&
            n.Metadata.TryGetValue("patchOperationId", out _) &&
            GetSplitTargetOperationId(n) == clipId);

        if (splitTarget is not null)
        {
            using var sDoc = JsonDocument.Parse(splitTarget.InstructionJson);
            info = info with
            {
                DurationSeconds = sDoc.RootElement
                    .GetProperty("payload")
                    .GetProperty("splitTime")
                    .GetDouble()
            };
        }

        return info;
    }

    private static ClipInfo ResolveSplitRightHalf(
        DirectorExecutionModel execution,
        string clipId)
    {
        var splitOpIdStr = clipId[..^6];
        if (!Guid.TryParse(splitOpIdStr, out _))
            throw new InvalidOperationException($"Invalid split clip ID: {clipId}.");

        var splitNode = execution.Nodes.FirstOrDefault(n =>
            n.OperationType == "split-clip" &&
            n.Metadata.TryGetValue("patchOperationId", out var opId) &&
            opId == splitOpIdStr);

        if (splitNode is null)
            throw new InvalidOperationException(
                $"Split operation {splitOpIdStr} not found in execution plan.");

        using var splitDoc = JsonDocument.Parse(splitNode.InstructionJson);
        var splitPayload = splitDoc.RootElement.GetProperty("payload");
        var targetOpId = splitPayload.GetProperty("targetOperationId").GetString()
            ?? throw new InvalidOperationException("Split payload missing targetOperationId.");
        var splitTime = splitPayload.GetProperty("splitTime").GetDouble();

        var originalClip = FindClipNode(execution, targetOpId);

        return new ClipInfo(
            originalClip.AssetId,
            originalClip.SourceInSeconds + splitTime,
            originalClip.DurationSeconds - splitTime);
    }

    private static string? GetSplitTargetOperationId(DirectorExecutionNodeModel splitNode)
    {
        try
        {
            using var doc = JsonDocument.Parse(splitNode.InstructionJson);
            return doc.RootElement
                .GetProperty("payload")
                .GetProperty("targetOperationId")
                .GetString();
        }
        catch
        {
            return null;
        }
    }

    private static ClipInfo ParseClipNode(DirectorExecutionNodeModel clipNode)
    {
        using var doc = JsonDocument.Parse(clipNode.InstructionJson);
        var payload = doc.RootElement.GetProperty("payload");

        if (!payload.TryGetProperty("assetId", out var assetIdEl) ||
            assetIdEl.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(assetIdEl.GetString(), out var assetId))
        {
            throw new InvalidOperationException(
                $"Clip node {clipNode.Id} instruction does not contain a valid assetId.");
        }

        var sourceInSeconds = 0.0;
        if (payload.TryGetProperty("sourceInSeconds", out var sourceEl) &&
            sourceEl.ValueKind == JsonValueKind.Number)
            sourceEl.TryGetDouble(out sourceInSeconds);

        var durationSeconds = 5.0;
        if (payload.TryGetProperty("durationSeconds", out var durEl) &&
            durEl.ValueKind == JsonValueKind.Number)
            durEl.TryGetDouble(out durationSeconds);

        return new ClipInfo(assetId, sourceInSeconds, durationSeconds);
    }

    private static ClipInfo FindClipNode(DirectorExecutionModel execution, string patchOperationId)
    {
        var node = execution.Nodes.FirstOrDefault(n =>
            n.Metadata.TryGetValue("patchOperationId", out var opId) &&
            opId == patchOperationId);

        if (node is null)
            throw new InvalidOperationException(
                $"Clip operation {patchOperationId} not found in execution plan.");

        return ParseClipNode(node);
    }
}
