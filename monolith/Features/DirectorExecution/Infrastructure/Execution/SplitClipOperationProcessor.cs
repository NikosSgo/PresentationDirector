using System.Net.Http.Headers;
using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorFile;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class SplitClipOperationProcessor : IOperationProcessor
{
    private readonly IDirectorFileService _fileService;
    private readonly IDirectorAssetStorage _assetStorage;
    private readonly FfmpegRunner _ffmpeg;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger<SplitClipOperationProcessor> _logger;

    public string OperationType => "split-clip";

    public SplitClipOperationProcessor(
        IDirectorFileService fileService,
        IDirectorAssetStorage assetStorage,
        FfmpegRunner ffmpeg,
        IHttpClientFactory httpClientFactory,
        ILogger<SplitClipOperationProcessor> logger)
    {
        _fileService = fileService;
        _assetStorage = assetStorage;
        _ffmpeg = ffmpeg;
        _httpClientFactory = httpClientFactory;
        _logger = logger;
    }

    public IReadOnlyList<string> GetOutputKeys(string instructionJson)
    {
        using var doc = JsonDocument.Parse(instructionJson);
        var root = doc.RootElement;

        if (!root.TryGetProperty("splitPoints", out var splitPoints) || splitPoints.GetArrayLength() == 0)
            return ["default"];

        var count = splitPoints.GetArrayLength();
        var keys = new List<string>(count + 1);
        for (int i = 0; i <= count; i++)
            keys.Add($"part_{i}");
        return keys;
    }

    public async Task<IReadOnlyList<DirectorArtifactModel>> ExecuteAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls,
        IReadOnlyDictionary<string, string?>? outputStorageKeys)
    {
        using var doc = JsonDocument.Parse(node.InstructionJson);
        var root = doc.RootElement;

        var targetOpId = TryGetString(root, "targetOperationId");
        if (targetOpId is null) return [];

        var sourceNode = execution.Nodes.FirstOrDefault(n =>
            n.Metadata.TryGetValue("patchOperationId", out var opId) &&
            opId == targetOpId);
        if (sourceNode is null) return [];

        var sourceArtifact = execution.Artifacts.FirstOrDefault(a => a.ExecutionNodeId == sourceNode.Id);
        if (sourceArtifact?.StorageKey is null) return [];

        using var workDir = _fileService.CreateTempDirectory($"{execution.Id:N}/{node.Id:N}/split");

        var sourcePath = workDir.CreateFilePath("source.mp4");
        await using (var sourceStream = await _assetStorage.OpenReadAsync(sourceArtifact.StorageKey, ct))
        await using (var fs = File.Create(sourcePath))
        {
            await sourceStream.CopyToAsync(fs, ct);
        }

        var splitTimes = new List<double> { 0 };
        if (root.TryGetProperty("splitPoints", out var splitPoints))
        {
            foreach (var sp in splitPoints.EnumerateArray())
            {
                splitTimes.Add(sp.GetProperty("timeSeconds").GetDouble());
            }
        }

        double totalDuration = TryGetDouble(root, "totalDurationSeconds") ?? 30.0;
        splitTimes.Add(totalDuration);

        var client = _httpClientFactory.CreateClient();
        var artifacts = new List<DirectorArtifactModel>(splitTimes.Count - 1);

        for (int i = 0; i < splitTimes.Count - 1; i++)
        {
            var start = splitTimes[i];
            var duration = splitTimes[i + 1] - start;
            var outputKey = $"part_{i}";
            var outputPath = workDir.CreateFilePath($"segment_{i}.mp4");

            await _ffmpeg.RunFfmpegAsync(
                $"-i \"{sourcePath}\" -ss {FfmpegRunner.FormatInvariant(start)} -t {FfmpegRunner.FormatInvariant(duration)} -c copy \"{outputPath}\"",
                duration, execution.Id, node.Id, progressCallback, ct);

            var uploadUrl = outputUploadUrls?.GetValueOrDefault(outputKey);
            var storageKey = outputStorageKeys?.GetValueOrDefault(outputKey);

            string? effectiveStorageKey;
            if (uploadUrl is not null && storageKey is not null)
            {
                await using var fs = File.OpenRead(outputPath);
                var content = new StreamContent(fs);
                content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
                var response = await client.PutAsync(uploadUrl, content, ct);
                response.EnsureSuccessStatusCode();
                effectiveStorageKey = storageKey;
            }
            else
            {
                effectiveStorageKey = $"{execution.Id:N}/{node.Id:N}/{outputKey}.mp4";
                await using var fs = File.OpenRead(outputPath);
                await _assetStorage.UploadAsync(effectiveStorageKey, fs, ct);
            }

            artifacts.Add(DirectorArtifactModel.Create(
                execution.Id,
                $"split_{i}_segment.mp4",
                "split-video",
                node.Id,
                effectiveStorageKey,
                $"{{\"sourceNodeId\":\"{sourceNode.Id}\",\"splitTime\":{start},\"durationSeconds\":{duration}}}"));
        }

        return artifacts;
    }

    private static string? TryGetString(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.String)
            return null;
        return el.GetString();
    }

    private static double? TryGetDouble(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Number)
            return null;
        return el.TryGetDouble(out var result) ? result : null;
    }
}
