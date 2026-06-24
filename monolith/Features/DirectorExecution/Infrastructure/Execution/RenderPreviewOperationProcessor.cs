using System.Net.Http.Headers;
using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorFile;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class RenderPreviewOperationProcessor : IOperationProcessor
{
    private readonly TimelineAssembler _timelineAssembler;
    private readonly FfmpegFilterGraphBuilder _filterGraphBuilder;
    private readonly IDirectorProjectReadQueries _projectReadQueries;
    private readonly IDirectorFileService _fileService;
    private readonly IDirectorAssetStorage _assetStorage;
    private readonly FfmpegRunner _ffmpeg;
    private readonly IHttpClientFactory _httpClientFactory;

    public string OperationType => "render-preview";

    public RenderPreviewOperationProcessor(
        TimelineAssembler timelineAssembler,
        FfmpegFilterGraphBuilder filterGraphBuilder,
        IDirectorProjectReadQueries projectReadQueries,
        IDirectorFileService fileService,
        IDirectorAssetStorage assetStorage,
        FfmpegRunner ffmpeg,
        IHttpClientFactory httpClientFactory)
    {
        _timelineAssembler = timelineAssembler;
        _filterGraphBuilder = filterGraphBuilder;
        _projectReadQueries = projectReadQueries;
        _fileService = fileService;
        _assetStorage = assetStorage;
        _ffmpeg = ffmpeg;
        _httpClientFactory = httpClientFactory;
    }

    public IReadOnlyList<string> GetOutputKeys(string instructionJson) => ["preview"];

    public async Task<IReadOnlyList<DirectorArtifactModel>> ExecuteAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls,
        IReadOnlyDictionary<string, string?>? outputStorageKeys)
    {
        var timeline = _timelineAssembler.Assemble(execution.Nodes);
        if (timeline.Tracks.Count == 0 || timeline.Tracks.All(t => t.Clips.Count == 0))
            return [];

        var project = await _projectReadQueries.GetByIdAsync(execution.ProjectId, ct);
        if (project is not null)
        {
            timeline.CanvasWidth = project.CanvasWidth;
            timeline.CanvasHeight = project.CanvasHeight;
            timeline.FrameRate = project.FrameRate;
        }

        var filterGraph = _filterGraphBuilder.Build(timeline, preview: true);

        using var workDir = _fileService.CreateTempDirectory($"{execution.Id:N}/{node.Id:N}/render");

        var assetStorageKeys = new List<string>();
        foreach (var assetIdStr in filterGraph.InputFiles)
        {
            if (!Guid.TryParse(assetIdStr, out var assetId))
                continue;

            var asset = await _projectReadQueries.GetAssetAsync(execution.ProjectId, assetId, ct);
            if (asset?.StorageKey is null)
                continue;

            var localPath = workDir.CreateFilePath($"{assetId:N}.mp4");
            await using (var stream = await _assetStorage.OpenReadAsync(asset.StorageKey, ct))
            await using (var fs = File.Create(localPath))
            {
                await stream.CopyToAsync(fs, ct);
            }
            assetStorageKeys.Add(localPath);
        }

        if (assetStorageKeys.Count == 0)
            return [];

        var inputArgs = string.Join(" ", assetStorageKeys.Select(p => $"-i \"{p}\""));
        var outputPath = workDir.CreateFilePath("preview.mp4");
        var filterArgs = filterGraph.FilterArgs;

        var ffmpegArgs = $"{inputArgs} -filter_complex \"{filterArgs}\" "
            + $"-map \"[v_scaled]\" -map \"[a_mix]\"? "
            + $"-c:v libx264 -preset ultrafast -crf 28 "
            + $"-c:a aac -b:a 128k "
            + $"\"{outputPath}\"";

        double totalDuration = timeline.Tracks
            .SelectMany(t => t.Clips)
            .Sum(c => c.DurationSeconds * (1.0 / c.Speed));

        await _ffmpeg.RunFfmpegAsync(ffmpegArgs, totalDuration, execution.Id, node.Id, progressCallback, ct);

        var previewKey = outputStorageKeys?.GetValueOrDefault("preview");
        var previewUrl = outputUploadUrls?.GetValueOrDefault("preview");

        string? storageKey;
        if (previewUrl is not null && previewKey is not null)
        {
            var client = _httpClientFactory.CreateClient();
            await using var fs = File.OpenRead(outputPath);
            var content = new StreamContent(fs);
            content.Headers.ContentType = new MediaTypeHeaderValue("video/mp4");
            var response = await client.PutAsync(previewUrl, content, ct);
            response.EnsureSuccessStatusCode();
            storageKey = previewKey;
        }
        else
        {
            storageKey = $"{execution.Id:N}/{node.Id:N}/preview.mp4";
            await using var fs = File.OpenRead(outputPath);
            await _assetStorage.UploadAsync(storageKey, fs, ct);
        }

        return [DirectorArtifactModel.Create(
            execution.Id,
            "preview.mp4",
            "preview-video",
            node.Id,
            storageKey,
            $"{{\"width\":{filterGraph.OutputWidth},\"height\":{filterGraph.OutputHeight},\"durationSeconds\":{totalDuration}}}")];
    }
}
