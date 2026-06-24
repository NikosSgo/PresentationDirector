using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using DirectorWorkers.Contracts;
using Wolverine;

namespace DirectorWorkers;

/// <summary>
/// Pure RabbitMQ consumer handler for the standard worker.
/// No direct DB access — downloads inputs via presigned URLs, uploads outputs via presigned URLs,
/// publishes progress/completion/failure events to the same queues Python workers use.
/// </summary>
public sealed class StandardWorkerExecutionTaskHandler(
    IMessageBus messageBus,
    WorkerRuntimeInfo runtimeInfo,
    WorkerTaskTracker taskTracker,
    WorkerCancellationMonitor cancellationMonitor,
    ILogger<StandardWorkerExecutionTaskHandler> logger)
{
    // Per-file timeout: enough for large files on local Docker network, short enough to surface MinIO issues fast.
    private static readonly HttpClient DownloadClient = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly HttpClient UploadClient = new() { Timeout = TimeSpan.FromMinutes(5) };
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };
    private static readonly WorkerTimelineAssembler TimelineAssembler = new();
    private static readonly WorkerFilterGraphBuilder FilterGraphBuilder = new();

    /// <summary>
    /// Operations that are purely bookkeeping — no ffmpeg needed, complete immediately.
    /// </summary>
    private static readonly HashSet<string> BookkeepingOperations =
    [
        "add-track", "remove-track", "reorder-track", "update-track",
        "add-asset-to-timeline", "remove-clip", "move-clip", "trim-clip",
        "merge-clips", "split-clip",
        "set-clip-speed", "set-clip-volume", "set-clip-enabled",
        "set-clip-transform", "set-clip-crop", "set-clip-motion-blur",
        "add-transition", "update-transition", "remove-transition",
        "add-marker", "remove-marker",
        "set-work-area",
        "add-keyframe", "remove-keyframe",
        "add-spotlight", "remove-spotlight",   // focus-blur effect; applied during render
        "add-text", "remove-text",             // text overlay; drawtext applied during render
        // "add-subtitle-track" handled separately — uploads VTT asset
        "add-motion-graphic"    // stored as timeline metadata; ffmpeg overlay applied during render
    ];

    private static readonly HashSet<string> ComplexOperations = [];

    private static readonly HashSet<string> FfmpegOperations =
    [
        "render-chunk", "merge-chunks",
        "render-preview", "export-video",
        "add-subtitle-track"
    ];

    public async Task Handle(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        taskTracker.Increment();

        // Span per node — continues the trace from the monolith (Wolverine propagates context).
        // Makes per-node cost visible in Jaeger (bookkeeping vs render).
        using var activity = DirectorWorkers.Contracts.DirectorTelemetry.Source.StartActivity(
            $"node {task.OperationType}");
        activity?.SetTag("execution.id", task.ExecutionId.ToString());
        activity?.SetTag("node.id", task.ExecutionNodeId.ToString());
        activity?.SetTag("operation.type", task.OperationType);

        // Create a linked CTS so the cancellation monitor can abort this operation.
        using var leaseCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var leaseId = task.LeaseId;
        cancellationMonitor.ActiveLeaseCancellers[leaseId] = leaseCts;
        var linkedCt = leaseCts.Token;

        try
        {
            if (!string.Equals(
                    DirectorExecutionWorkerRouting.ResolveQueue(task.WorkerCapability),
                    DirectorExecutionWorkerRouting.StandardQueue,
                    StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"Worker cannot handle capability '{task.WorkerCapability}'.");
            }

            var operation = task.OperationType;

            if (BookkeepingOperations.Contains(operation))
            {
                logger.LogInformation(
                    "Bookkeeping operation {Operation} — completing with no artifacts.",
                    operation);
                await PublishCompletionAsync(task, [], linkedCt);
                return;
            }

            if (ComplexOperations.Contains(operation))
            {
                var msg = $"Operation '{operation}' requires full execution context and is not supported in standalone worker mode yet.";
                logger.LogWarning(msg);
                await PublishFailureAsync(task, msg, linkedCt);
                return;
            }

            if (!FfmpegOperations.Contains(operation))
            {
                var msg = $"Unknown operation: {operation}";
                logger.LogWarning(msg);
                await PublishFailureAsync(task, msg, linkedCt);
                return;
            }

            await PublishProgressAsync(task, 10, linkedCt);

            switch (operation)
            {
                case "add-asset-to-timeline":
                    await HandleTrimAsync(task, linkedCt);
                    break;
                case "merge-clips":
                    await HandleMergeAsync(task, linkedCt);
                    break;
                case "split-clip":
                    await HandleSplitAsync(task, linkedCt);
                    break;
                case "render-chunk":
                    await HandleRenderChunkAsync(task, linkedCt);
                    break;
                case "merge-chunks":
                    await HandleMergeChunksAsync(task, linkedCt);
                    break;
                case "render-preview":
                case "export-video":
                    await HandleTimelineRenderAsync(task, operation == "render-preview", linkedCt);
                    break;
                case "add-subtitle-track":
                    await HandleAddSubtitleTrackAsync(task, linkedCt);
                    break;
            }

            logger.LogInformation(
                "Completed operation {Operation} for node {NodeId}.",
                operation,
                task.ExecutionNodeId);
        }
        catch (OperationCanceledException)
        {
            logger.LogInformation(
                "Operation {Operation} canceled for node {NodeId}.",
                task.OperationType,
                task.ExecutionNodeId);
            await PublishFailureAsync(task, "Operation was canceled.", ct);
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Worker failed execution {ExecutionId} node {ExecutionNodeId}.",
                task.ExecutionId,
                task.ExecutionNodeId);
            await PublishFailureAsync(task, ex.Message, ct);
        }
        finally
        {
            cancellationMonitor.ActiveLeaseCancellers.TryRemove(leaseId, out _);
            taskTracker.Decrement();
        }
    }

    // ---------------------------------------------------------------
    // Operation handlers
    // ---------------------------------------------------------------

    private async Task HandleTrimAsync(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        var payload = ParsePayload(task.InstructionJson);
        var sourceInSeconds = ReadDouble(payload, "sourceInSeconds", 0.0);
        var durationSeconds = ReadDouble(payload, "durationSeconds", 10.0);
        if (durationSeconds <= 0) durationSeconds = 1.0;

        await PublishProgressAsync(task, 20, ct);

        // Download input via presigned URL
        var inputPath = await DownloadInputAsync(task.InputDownloadUrl, "source.mp4", ct);
        if (inputPath is null)
        {
            throw new InvalidOperationException("Input download URL is required for trim operation.");
        }

        await PublishProgressAsync(task, 40, ct);

        // Run ffmpeg trim
        var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);
        var outputPath = Path.Combine(outputDir, "preview.mp4");
        try
        {
            var arguments =
                $"-y -ss {WorkerFfmpegRunner.FormatInvariant(sourceInSeconds)} -i {WorkerFfmpegRunner.Quote(inputPath)} " +
                $"-t {WorkerFfmpegRunner.FormatInvariant(durationSeconds)} " +
                "-map 0:v:0 -map 0:a? -vf scale='min(1280,iw)':-2 " +
                "-c:v libx264 -preset veryfast -crf 28 -c:a aac -movflags +faststart " +
                WorkerFfmpegRunner.Quote(outputPath);

            WorkerFfmpegRunner.RunFfmpeg(arguments, durationSeconds, progress =>
            {
                // Scale progress from 40-80 range
                var scaled = 40 + (progress * 0.4);
                _ = PublishProgressAsync(task, scaled, ct);
            });
        }
        finally
        {
            // Clean up input
            TryDeleteFile(inputPath);
        }

        if (!File.Exists(outputPath))
        {
            throw new InvalidOperationException("ffmpeg produced no output file for trim.");
        }

        await PublishProgressAsync(task, 85, ct);

        // Upload output via presigned URL
        var uploadUrl = GetOutputUploadUrl(task, "default");
        var storageKey = GetOutputStorageKey(task, "default");
        if (uploadUrl is not null)
        {
            await UploadOutputAsync(outputPath, uploadUrl, "video/mp4", ct);
        }

        var metadataJson = JsonSerializer.Serialize(new
        {
            operationType = task.OperationType,
            sourceInSeconds,
            durationSeconds,
            contentType = "video/mp4"
        });

        await PublishProgressAsync(task, 100, ct);

        // Publish completion
        var artifact = new WorkerExecutionArtifactContract(
            $"{task.OperationType}-preview.mp4",
            "preview-video",
            storageKey,
            metadataJson);

        await PublishCompletionAsync(task, [artifact], ct);

        // Clean up output
        TryDeleteDirectory(outputDir);
    }

    private async Task HandleMergeAsync(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        if (task.InputDownloadUrls is null || task.InputDownloadUrls.Count < 2)
        {
            throw new InvalidOperationException(
                "Merge operation requires at least 2 input download URLs. " +
                "The dispatcher must resolve source assets and provide InputDownloadUrls.");
        }

        var (clipIds, mergedDuration) = ParseMergePayload(task.InstructionJson);
        _ = clipIds; // used for metadata

        await PublishProgressAsync(task, 15, ct);

        // Download all input clips
        var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);
        var tempPaths = new List<string>();
        try
        {
            var keyIndex = 0;
            foreach (var kvp in task.InputDownloadUrls.OrderBy(k => k.Key))
            {
                if (kvp.Value is null) continue;
                var tempPath = Path.Combine(outputDir, $"clip_{keyIndex}.mp4");
                await DownloadFileAsync(kvp.Value, tempPath, ct);
                tempPaths.Add(tempPath);
                keyIndex++;
            }

            if (tempPaths.Count < 2)
            {
                throw new InvalidOperationException("Merge requires at least 2 downloadable clips.");
            }

            await PublishProgressAsync(task, 40, ct);

            // Build concat filter and run ffmpeg
            var inputArgs = string.Join(" ", tempPaths.Select(p => $"-i {WorkerFfmpegRunner.Quote(p)}"));
            var filterParts = new List<string>();
            var concatInputs = new List<string>();
            var totalDuration = 0.0;

            for (int i = 0; i < tempPaths.Count; i++)
            {
                var dur = WorkerFfmpegRunner.FormatInvariant(10.0); // fallback per-clip duration
                filterParts.Add(
                    $"[{i}:v]setpts=PTS-STARTPTS,scale=1280:720:force_original_aspect_ratio=decrease," +
                    $"pad=1280:720:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p[v{i}]");
                filterParts.Add($"[{i}:a]asetpts=PTS-STARTPTS[a{i}]");
                concatInputs.Add($"[v{i}][a{i}]");
                totalDuration += 10.0;
            }

            var filterGraph = string.Join("; ", filterParts);
            var concatSection = $"{string.Join("", concatInputs)}concat=n={tempPaths.Count}:v=1:a=1[v][a]";

            var outputPath = Path.Combine(outputDir, "merged.mp4");
            var ffmpegArgs =
                $"-y {inputArgs} " +
                $"-filter_complex {WorkerFfmpegRunner.Quote($"{filterGraph}; {concatSection}")} " +
                "-map \"[v]\" -map \"[a]\" " +
                "-c:v libx264 -preset veryfast -crf 28 -c:a aac -movflags +faststart " +
                WorkerFfmpegRunner.Quote(outputPath);

            WorkerFfmpegRunner.RunFfmpeg(ffmpegArgs, totalDuration, progress =>
            {
                var scaled = 40 + (progress * 0.4);
                _ = PublishProgressAsync(task, scaled, ct);
            });

            if (!File.Exists(outputPath))
            {
                throw new InvalidOperationException("ffmpeg produced no output file for merge.");
            }

            await PublishProgressAsync(task, 85, ct);

            // Upload output
            var uploadUrl = GetOutputUploadUrl(task, "default");
            var storageKey = GetOutputStorageKey(task, "default");
            if (uploadUrl is not null)
            {
                await UploadOutputAsync(outputPath, uploadUrl, "video/mp4", ct);
            }

            var metadataJson = JsonSerializer.Serialize(new
            {
                operationType = task.OperationType,
                clipCount = tempPaths.Count,
                contentType = "video/mp4"
            });

            await PublishProgressAsync(task, 100, ct);

            var artifact = new WorkerExecutionArtifactContract(
                "merge-clips-output.mp4",
                "merged-video",
                storageKey,
                metadataJson);

            await PublishCompletionAsync(task, [artifact], ct);
        }
        finally
        {
            TryDeleteDirectory(outputDir);
        }
    }

    private async Task HandleRenderChunkAsync(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        var payload = ParsePayload(task.InstructionJson);

        await PublishProgressAsync(task, 15, ct, "downloading", 10);

        var inputPath = await DownloadInputAsync(task.InputDownloadUrl, "source.mp4", ct);
        if (inputPath is null)
        {
            throw new InvalidOperationException("Input download URL is required for render-chunk.");
        }

        // Read chunk parameters from the payload (originalInstruction is wrapped by the planner).
        // The chunk boundaries may be in the payload directly or in the originalInstruction.
        var chunkStart = ReadDouble(payload, "chunkStartSeconds", 0.0);
        var chunkDuration = ReadDouble(payload, "chunkDurationSeconds", 30.0);

        await PublishProgressAsync(task, 30, ct, "processing", 20);

        var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);
        var outputPath = Path.Combine(outputDir, "chunk.mp4");
        try
        {
            var arguments =
                $"-y -ss {WorkerFfmpegRunner.FormatInvariant(chunkStart)} " +
                $"-i {WorkerFfmpegRunner.Quote(inputPath)} " +
                $"-t {WorkerFfmpegRunner.FormatInvariant(chunkDuration)} " +
                "-map 0:v:0 -map 0:a? -vf scale='min(1280,iw)':-2 " +
                "-c:v libx264 -preset veryfast -crf 28 -c:a aac -movflags +faststart " +
                WorkerFfmpegRunner.Quote(outputPath);

            WorkerFfmpegRunner.RunFfmpeg(arguments, chunkDuration, progress =>
            {
                // Scale progress from 30-90 range to give room for phases
                var scaled = 30.0 + (progress / 100.0 * 60.0);
                _ = PublishProgressAsync(task, scaled, ct, "processing", progress);
            });

            await PublishProgressAsync(task, 95, ct, "uploading", 90);

            var uploadUrl = GetOutputUploadUrl(task, "default");
            if (uploadUrl is not null)
            {
                await UploadOutputAsync(outputPath, uploadUrl, "video/mp4", ct);
            }

            var storageKey = GetOutputStorageKey(task, "default");
            var artifact = new WorkerExecutionArtifactContract(
                "chunk.mp4",
                "render-chunk",
                storageKey,
                $"{{\"chunkStartSeconds\":{chunkStart},\"chunkDurationSeconds\":{chunkDuration}}}");

            await PublishProgressAsync(task, 100, ct, "uploading", 100);
            await PublishCompletionAsync(task, [artifact], ct);
        }
        finally
        {
            TryDeleteFile(inputPath);
            TryDeleteDirectory(outputDir);
        }
    }

    private async Task HandleMergeChunksAsync(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        await PublishProgressAsync(task, 10, ct, "downloading", 10);

        if (task.InputDownloadUrls is null || task.InputDownloadUrls.Count == 0)
        {
            throw new InvalidOperationException("InputDownloadUrls is required for merge-chunks.");
        }

        var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);
        var concatFilePath = Path.Combine(outputDir, "concat.txt");
        var outputPath = Path.Combine(outputDir, "merged.mp4");

        try
        {
            // Download all chunk outputs in parallel
            var downloadTasks = new List<Task>();
            var chunkFiles = new List<string>();
            var index = 0;
            foreach (var (key, url) in task.InputDownloadUrls)
            {
                if (string.IsNullOrWhiteSpace(url))
                    continue;

                var chunkPath = Path.Combine(outputDir, $"chunk_{index}.mp4");
                chunkFiles.Add(chunkPath);
                var capturedUrl = url;
                downloadTasks.Add(DownloadFileAsync(capturedUrl, chunkPath, ct));
                index++;
            }

            await Task.WhenAll(downloadTasks);

            await PublishProgressAsync(task, 50, ct, "merging", 30);

            // Create concat demuxer file
            await File.WriteAllLinesAsync(concatFilePath,
                chunkFiles.Select(f => $"file '{f.Replace("'", "'\\''")}'"), ct);

            var arguments = $"-y -f concat -safe 0 -i {WorkerFfmpegRunner.Quote(concatFilePath)} " +
                            "-c copy -movflags +faststart " +
                            WorkerFfmpegRunner.Quote(outputPath);

            WorkerFfmpegRunner.RunFfmpegSimple(arguments);

            await PublishProgressAsync(task, 90, ct, "uploading", 80);

            var uploadUrl = GetOutputUploadUrl(task, "default");
            if (uploadUrl is not null)
            {
                await UploadOutputAsync(outputPath, uploadUrl, "video/mp4", ct);
            }

            var storageKey = GetOutputStorageKey(task, "default");
            var artifact = new WorkerExecutionArtifactContract(
                "merged.mp4",
                "merged-video",
                storageKey,
                "{\"type\":\"merged-chunks\"}");

            await PublishProgressAsync(task, 100, ct, "uploading", 100);
            await PublishCompletionAsync(task, [artifact], ct);
        }
        finally
        {
            TryDeleteDirectory(outputDir);
        }
    }

    private async Task HandleTimelineRenderAsync(WorkerExecutionTaskContract task, bool preview, CancellationToken ct)
    {
        if (task.TimelineOperations is null || task.TimelineOperations.Count == 0)
            throw new InvalidOperationException("TimelineOperations is required for render.");

        var nodes = task.TimelineOperations
            .Select(o => new ExecutionNodeInstruction(o.ExecutionNodeId, o.OperationType, o.InstructionJson, o.SortOrder))
            .ToList();

        // Draft mode (render node payload {"quality":"draft"}): cheaper/faster render for
        // iteration — skips the 4K zoom-pan supersample and uses an ultrafast preset.
        var draft = false;
        // Debug overlay (T2): render payload {debugCamera:true, debugRegions:[{label,bbox:[x,y,w,h]}]}
        // draws the camera START/END rects + VLM regions on the full frame instead of cropping.
        var debugCamera = false;
        List<(string Label, double X, double Y, double W, double H)>? debugRegions = null;
        try
        {
            using var dq = JsonDocument.Parse(task.InstructionJson);
            if (dq.RootElement.TryGetProperty("payload", out var pl))
            {
                if (pl.TryGetProperty("quality", out var qEl) && qEl.ValueKind == JsonValueKind.String)
                    draft = string.Equals(qEl.GetString(), "draft", StringComparison.OrdinalIgnoreCase);
                if (pl.TryGetProperty("debugCamera", out var dEl) &&
                    (dEl.ValueKind == JsonValueKind.True || dEl.ValueKind == JsonValueKind.False))
                    debugCamera = dEl.GetBoolean();
                if (pl.TryGetProperty("debugRegions", out var rEl) && rEl.ValueKind == JsonValueKind.Array)
                {
                    debugRegions = new();
                    foreach (var r in rEl.EnumerateArray())
                    {
                        if (!r.TryGetProperty("bbox", out var bb) || bb.ValueKind != JsonValueKind.Array) continue;
                        var n = bb.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number)
                                  .Select(e => e.GetDouble()).ToList();
                        if (n.Count < 4) continue;
                        var label = r.TryGetProperty("label", out var lEl) && lEl.ValueKind == JsonValueKind.String
                            ? lEl.GetString() ?? "" : "";
                        debugRegions.Add((label, n[0], n[1], n[2], n[3]));
                    }
                }
            }
        }
        catch (JsonException) { }

        var state = TimelineAssembler.Assemble(nodes);
        if (task.CanvasWidth is { } cw) state.CanvasWidth = cw;
        if (task.CanvasHeight is { } ch) state.CanvasHeight = ch;
        if (task.FrameRate is { } fr) state.FrameRate = fr;

        if (state.Tracks.Count == 0 || state.Tracks.All(t => t.Clips.Count == 0))
            throw new InvalidOperationException("Timeline has no clips to render.");

        logger.LogInformation("HandleTimelineRender starting. ct.IsCancellationRequested={IsCancelled} node={NodeId}",
            ct.IsCancellationRequested, task.ExecutionNodeId);
        ct.ThrowIfCancellationRequested();

        await PublishProgressAsync(task, 20, ct, "assembling", 20);

        var workDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            // Write SRT to temp file only for hard-subtitle burn-in (soft = player-side track)
            string? subtitleFilePath = null;
            if (!string.IsNullOrWhiteSpace(state.SubtitlesSrt) && state.SubtitleMode == "hard")
            {
                subtitleFilePath = Path.Combine(workDir, "subtitles.srt");
                await File.WriteAllTextAsync(subtitleFilePath, state.SubtitlesSrt, ct);
            }

            // Download motion graphic WebM overlays (keyed by graphicId in InputDownloadUrls)
            var motionGraphicFiles = new List<(WorkerMotionGraphicState Graphic, string LocalPath)>();
            foreach (var graphic in state.MotionGraphics)
            {
                if (task.InputDownloadUrls is null ||
                    !task.InputDownloadUrls.TryGetValue(graphic.GraphicId, out var mgUrl) ||
                    string.IsNullOrWhiteSpace(mgUrl))
                {
                    logger.LogWarning("No download URL for motion graphic {GraphicId} — skipping overlay",
                        graphic.GraphicId);
                    continue;
                }
                var localPath = Path.Combine(workDir, $"mg_{graphic.GraphicId}.webm");
                await DownloadFileAsync(mgUrl, localPath, ct);
                motionGraphicFiles.Add((graphic, localPath));
            }

            // Probe each referenced asset for an audio stream so the filtergraph can emit silence
            // for audioless clips (otherwise ffmpeg aborts: "[N:a] matches no streams"). Downloads
            // are cached in localByAsset and reused by the input loop below.
            var localByAsset = new Dictionary<string, string>(StringComparer.Ordinal);
            var audiolessAssets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var assetId in state.Tracks
                         .SelectMany(t => t.Clips)
                         .Where(c => c.Enabled && c.AssetId.HasValue)
                         .Select(c => c.AssetId!.Value.ToString())
                         .Distinct())
            {
                if (task.InputDownloadUrls is null
                    || !task.InputDownloadUrls.TryGetValue(assetId, out var url)
                    || string.IsNullOrWhiteSpace(url))
                    continue; // no URL — the input loop below raises a clear error
                var local = Path.Combine(workDir, $"{assetId}.mp4");
                await DownloadFileAsync(url, local, ct);
                localByAsset[assetId] = local;
                if (!WorkerFfmpegRunner.HasAudioStream(local))
                    audiolessAssets.Add(assetId);
            }

            var graph = FilterGraphBuilder.Build(state, preview, subtitleFilePath,
                motionGraphicFiles.Count > 0 ? motionGraphicFiles : null,
                state.SubtitleStyle, draft, audiolessAssets, debugCamera, debugRegions);
            if (graph.FinalVideoLabel is null && graph.FinalAudioLabel is null)
                throw new InvalidOperationException("Filter graph produced no output.");

            logger.LogInformation("filter graph ({Clips} clips, {Transitions} transitions) node={NodeId}: {Graph}",
                state.Tracks.SelectMany(t => t.Clips).Count(c => c.Enabled), state.Transitions.Count,
                task.ExecutionNodeId, graph.FilterArgs);

            // Map InputFiles order to local files; assets were already downloaded+probed above,
            // so this reuses localByAsset. PredownloadedFiles[i] != null = already-local (motion gfx).
            var orderedInputs = new List<string>();
            for (int i = 0; i < graph.InputFiles.Count; i++)
            {
                // Check if this input is already a pre-downloaded local file (motion graphic)
                var predownloaded = i < graph.PredownloadedFiles.Count ? graph.PredownloadedFiles[i] : null;
                if (predownloaded is not null)
                {
                    orderedInputs.Add(predownloaded);
                    continue;
                }

                var assetId = graph.InputFiles[i];
                if (!localByAsset.TryGetValue(assetId, out var local))
                {
                    if (task.InputDownloadUrls is null || !task.InputDownloadUrls.TryGetValue(assetId, out var url) || string.IsNullOrWhiteSpace(url))
                        throw new InvalidOperationException($"No download URL for asset {assetId}.");
                    local = Path.Combine(workDir, $"{assetId}.mp4");
                    await DownloadFileAsync(url, local, ct);
                    localByAsset[assetId] = local;
                }
                orderedInputs.Add(local);
            }

            await PublishProgressAsync(task, 50, ct, "rendering", 30);

            // Build final input list. For clips that seek deep into the source (> 0.5s), pre-encode to H264
            // ultrafast so the main filtergraph avoids slow codec seeking (e.g. AV1/VP9).
            // For clips starting at 0, add -ss/-t directly to inputArgs to cap duration without extra encode.
            var finalInputs = new List<string>();
            var finalSeeks = new List<InputSeek?>();
            for (int i = 0; i < orderedInputs.Count; i++)
            {
                var seek = i < graph.InputSeeks.Count ? graph.InputSeeks[i] : null;
                if (seek is not null && seek.StartSeconds > 0.5)
                {
                    var clipPath = Path.Combine(workDir, $"clip_{i}.mp4");
                    var ss = seek.StartSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    var t = seek.DurationSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    logger.LogInformation("Pre-extracting clip {I}: ss={Ss} t={T} from {File} node={NodeId}",
                        i, ss, t, Path.GetFileName(orderedInputs[i]), task.ExecutionNodeId);
                    // Re-encode to H264 ultrafast — clip starts at 0, correct duration, fast decode in main pass.
                    WorkerFfmpegRunner.RunFfmpegSimple(
                        $"-y -ss {ss} -t {t} -i {WorkerFfmpegRunner.Quote(orderedInputs[i])} -c:v libx264 -preset ultrafast -crf 28 -c:a aac -b:a 192k {WorkerFfmpegRunner.Quote(clipPath)}");
                    finalInputs.Add(clipPath);
                    finalSeeks.Add(null); // pre-extracted: starts at 0, no inputArgs seek needed
                }
                else
                {
                    finalInputs.Add(orderedInputs[i]);
                    finalSeeks.Add(seek); // apply -ss/-t in inputArgs to cap duration
                }
            }

            var inputArgs = string.Join(" ", finalInputs.Select((p, i) =>
            {
                // Motion-graphic overlays are VP8 WebM with alpha (alpha_mode=1). The default vp8
                // decoder drops the alpha plane, flattening transparency to black; force libvpx so
                // overlay (format=auto) can alpha-blend the title over the footage.
                var decoder = (i < graph.PredownloadedFiles.Count && graph.PredownloadedFiles[i] is not null)
                    ? "-c:v libvpx "
                    : "";
                var seek = finalSeeks[i];
                if (seek is not null)
                {
                    var ss = seek.StartSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    var t = seek.DurationSeconds.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
                    return $"{decoder}-ss {ss} -t {t} -i {WorkerFfmpegRunner.Quote(p)}";
                }
                return $"{decoder}-i {WorkerFfmpegRunner.Quote(p)}";
            }));
            var maps = $"-map \"[{graph.FinalVideoLabel}]\"" + (graph.FinalAudioLabel is not null ? $" -map \"[{graph.FinalAudioLabel}]\"" : "");
            var quality = draft ? "-preset ultrafast -crf 30"
                : preview ? "-preset veryfast -crf 28" : "-preset fast -crf 23";
            // Only emit audio codec args when the graph actually produced an audio output.
            var audioArgs = graph.FinalAudioLabel is not null
                ? (preview ? "-c:a aac -b:a 192k " : "-c:a aac -b:a 256k ")
                : "";
            var outputPath = Path.Combine(workDir, preview ? "preview.mp4" : "export.mp4");
            var args =
                $"-y {inputArgs} -filter_complex {WorkerFfmpegRunner.Quote(graph.FilterArgs)} " +
                $"{maps} -c:v libx264 {quality} {audioArgs}-movflags +faststart " +
                WorkerFfmpegRunner.Quote(outputPath);

            var totalDuration = state.Tracks.SelectMany(t => t.Clips).Where(c => c.Enabled)
                .Sum(c => c.DurationSeconds / (c.Speed <= 0 ? 1.0 : c.Speed));
            if (totalDuration <= 0) totalDuration = 1.0;

            logger.LogInformation("ffmpeg starting: output={Duration:F1}s inputs={Inputs} node={NodeId}",
                totalDuration, orderedInputs.Count, task.ExecutionNodeId);
            var ffmpegSw = System.Diagnostics.Stopwatch.StartNew();
            double lastLoggedProgress = -1;

            using var watchdogCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var watchdogTask = Task.Run(async () =>
            {
                while (!watchdogCts.Token.IsCancellationRequested)
                {
                    try { await Task.Delay(30_000, watchdogCts.Token); } catch { break; }
                    if (watchdogCts.Token.IsCancellationRequested) break;
                    logger.LogInformation("ffmpeg still running: {Elapsed}s elapsed, {Progress:F0}% done node={NodeId}",
                        ffmpegSw.Elapsed.TotalSeconds, Math.Max(0, lastLoggedProgress), task.ExecutionNodeId);
                }
            }, watchdogCts.Token);

            await Task.Run(() => WorkerFfmpegRunner.RunFfmpeg(args, totalDuration, p =>
            {
                _ = PublishProgressAsync(task, 50 + p * 0.4, ct, "rendering", p);
                if (p - lastLoggedProgress >= 10.0 || p >= 100.0)
                {
                    lastLoggedProgress = p;
                    logger.LogInformation("ffmpeg progress: {Progress:F0}% elapsed={Elapsed}s node={NodeId}",
                        p, ffmpegSw.Elapsed.TotalSeconds, task.ExecutionNodeId);
                }
            }, line => logger.LogInformation("ffmpeg stderr: {Line} node={NodeId}", line, task.ExecutionNodeId)), ct);
            await watchdogCts.CancelAsync();

            logger.LogInformation("ffmpeg done: {Duration:F1}s output in {Elapsed}s node={NodeId}",
                totalDuration, ffmpegSw.Elapsed.TotalSeconds, task.ExecutionNodeId);

            if (!File.Exists(outputPath))
                throw new InvalidOperationException("ffmpeg produced no output for render.");

            await PublishProgressAsync(task, 95, ct, "uploading", 90);
            logger.LogInformation("Uploading result node={NodeId}", task.ExecutionNodeId);

            var uploadUrl = GetOutputUploadUrl(task, "default");
            var storageKey = GetOutputStorageKey(task, "default");
            if (uploadUrl is not null)
                await UploadOutputAsync(outputPath, uploadUrl, "video/mp4", ct);

            var meta = JsonSerializer.Serialize(new { width = graph.OutputWidth, height = graph.OutputHeight, durationSeconds = totalDuration, preview });
            var artifact = new WorkerExecutionArtifactContract(
                preview ? "preview.mp4" : "export.mp4",
                preview ? "preview-video" : "export-video",
                storageKey, meta);

            await PublishProgressAsync(task, 100, ct, "uploading", 100);
            await PublishCompletionAsync(task, [artifact], ct);
        }
        finally
        {
            TryDeleteDirectory(workDir);
        }
    }

    private async Task HandleAddSubtitleTrackAsync(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        var payload = ParsePayload(task.InstructionJson);

        string? srtContent = null;
        if (payload.TryGetProperty("srtContent", out var srtEl) && srtEl.ValueKind == JsonValueKind.String)
            srtContent = srtEl.GetString();

        if (string.IsNullOrWhiteSpace(srtContent))
        {
            await PublishCompletionAsync(task, [], ct);
            return;
        }

        var vttContent = ConvertSrtToVtt(srtContent);
        var uploadUrl = GetOutputUploadUrl(task, "default");
        var storageKey = GetOutputStorageKey(task, "default");

        if (uploadUrl is not null)
        {
            var vttBytes = Encoding.UTF8.GetBytes(vttContent);
            using var ms = new MemoryStream(vttBytes);
            var content = new StreamContent(ms);
            content.Headers.ContentType = new MediaTypeHeaderValue("text/vtt");
            var response = await UploadClient.PutAsync(uploadUrl, content, ct);
            response.EnsureSuccessStatusCode();
        }

        var metadataJson = JsonSerializer.Serialize(new { contentType = "text/vtt", operationType = task.OperationType });
        var artifact = new WorkerExecutionArtifactContract("subtitles.vtt", "subtitle-vtt", storageKey, metadataJson);
        await PublishCompletionAsync(task, [artifact], ct);
    }

    private static string ConvertSrtToVtt(string srt)
    {
        var sb = new StringBuilder("WEBVTT\n\n");
        foreach (var line in srt.ReplaceLineEndings("\n").Split('\n'))
        {
            sb.AppendLine(line.Contains("-->") ? line.Replace(",", ".") : line);
        }
        return sb.ToString();
    }

    private async Task HandleSplitAsync(WorkerExecutionTaskContract task, CancellationToken ct)
    {
        var payload = ParsePayload(task.InstructionJson);

        await PublishProgressAsync(task, 15, ct);

        // Download input
        var inputPath = await DownloadInputAsync(task.InputDownloadUrl, "source.mp4", ct);
        if (inputPath is null)
        {
            throw new InvalidOperationException("Input download URL is required for split operation.");
        }

        var outputDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outputDir);
        try
        {
            var splitTimes = new List<double> { 0 };
            if (payload.TryGetProperty("splitPoints", out var splitPoints))
            {
                foreach (var sp in splitPoints.EnumerateArray())
                {
                    splitTimes.Add(sp.GetProperty("timeSeconds").GetDouble());
                }
            }

            var totalDuration = ReadDouble(payload, "totalDurationSeconds", 30.0);
            splitTimes.Add(totalDuration);

            await PublishProgressAsync(task, 30, ct);

            var artifacts = new List<WorkerExecutionArtifactContract>();

            for (int i = 0; i < splitTimes.Count - 1; i++)
            {
                var start = splitTimes[i];
                var duration = splitTimes[i + 1] - start;
                var outputKey = $"part_{i}";
                var outputPath = Path.Combine(outputDir, $"segment_{i}.mp4");

                WorkerFfmpegRunner.RunFfmpegSimple(
                    $"-i {WorkerFfmpegRunner.Quote(inputPath)} " +
                    $"-ss {WorkerFfmpegRunner.FormatInvariant(start)} " +
                    $"-t {WorkerFfmpegRunner.FormatInvariant(duration)} " +
                    $"-c copy {WorkerFfmpegRunner.Quote(outputPath)}");

                var uploadUrl = GetOutputUploadUrl(task, outputKey);
                var storageKey = GetOutputStorageKey(task, outputKey);
                if (uploadUrl is not null)
                {
                    await UploadOutputAsync(outputPath, uploadUrl, "video/mp4", ct);
                }

                artifacts.Add(new WorkerExecutionArtifactContract(
                    $"split_{i}_segment.mp4",
                    "split-video",
                    storageKey,
                    $"{{\"splitTime\":{start},\"durationSeconds\":{duration}}}"));
            }

            await PublishProgressAsync(task, 100, ct);
            await PublishCompletionAsync(task, artifacts, ct);
        }
        finally
        {
            TryDeleteFile(inputPath);
            TryDeleteDirectory(outputDir);
        }
    }

    // ---------------------------------------------------------------
    // Input/output helpers
    // ---------------------------------------------------------------

    private async Task<string?> DownloadInputAsync(string? downloadUrl, string fileName, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(downloadUrl))
            return null;

        var tempDir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var path = Path.Combine(tempDir, fileName);

        try
        {
            var response = await DownloadClient.GetAsync(downloadUrl, ct);
            response.EnsureSuccessStatusCode();
            await using var fs = File.Create(path);
            await response.Content.CopyToAsync(fs, ct);
            return path;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Failed to download input from {Url}", downloadUrl);
            TryDeleteDirectory(tempDir);
            return null;
        }
    }

    private async Task DownloadFileAsync(string downloadUrl, string outputPath, CancellationToken ct)
    {
        var fileName = Path.GetFileName(outputPath);
        logger.LogInformation("Download starting: {File}", fileName);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var response = await DownloadClient.GetAsync(downloadUrl, ct);
        response.EnsureSuccessStatusCode();
        await using var fs = File.Create(outputPath);
        await response.Content.CopyToAsync(fs, ct);
        sw.Stop();
        var mb = fs.Length / 1_048_576.0;
        logger.LogInformation("Download done: {File} {MB:F1} MB in {Ms}ms", fileName, mb, sw.ElapsedMilliseconds);
    }

    private async Task UploadOutputAsync(string filePath, string uploadUrl, string contentType, CancellationToken ct)
    {
        await using var fs = File.OpenRead(filePath);
        var content = new StreamContent(fs);
        content.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var response = await UploadClient.PutAsync(uploadUrl, content, ct);
        response.EnsureSuccessStatusCode();
    }

    // ---------------------------------------------------------------
    // Event publishing
    // ---------------------------------------------------------------

    private DateTime _lastProgressPublish = DateTime.MinValue;
    private static readonly TimeSpan ProgressDebounceInterval = TimeSpan.FromMilliseconds(250);
    private readonly WorkerProgressTracker _progressTracker = new();

    private async Task PublishProgressAsync(WorkerExecutionTaskContract task, double progress, CancellationToken ct,
        string? phase = null, double? phaseProgress = null)
    {
        var now = DateTime.UtcNow;
        if ((now - _lastProgressPublish) < ProgressDebounceInterval && progress < 100)
            return;

        _lastProgressPublish = now;

        var (overall, clampedPhase, etaSeconds) = _progressTracker.Track(progress, phase, phaseProgress ?? progress);

        var message = new WorkerExecutionProgressContract(
            task.ProjectId,
            task.ExecutionId,
            task.ExecutionNodeId,
            task.LeaseId,
            runtimeInfo.WorkerId,
            overall,
            phase,
            clampedPhase,
            etaSeconds);

        await messageBus.EndpointFor(new Uri($"rabbitmq://queue/{DirectorExecutionWorkerRouting.ProgressEventQueue}"))
            .SendAsync(message);
    }

    private async Task PublishCompletionAsync(
        WorkerExecutionTaskContract task,
        IReadOnlyCollection<WorkerExecutionArtifactContract> artifacts,
        CancellationToken ct)
    {
        var message = new WorkerExecutionCompletionContract(
            task.ProjectId,
            task.ExecutionId,
            task.ExecutionNodeId,
            task.LeaseId,
            runtimeInfo.WorkerId,
            artifacts);

        await messageBus.EndpointFor(new Uri($"rabbitmq://queue/{DirectorExecutionWorkerRouting.CompletionEventQueue}"))
            .SendAsync(message);
    }

    private async Task PublishFailureAsync(
        WorkerExecutionTaskContract task,
        string errorMessage,
        CancellationToken ct)
    {
        var message = new WorkerExecutionFailureContract(
            task.ProjectId,
            task.ExecutionId,
            task.ExecutionNodeId,
            task.LeaseId,
            runtimeInfo.WorkerId,
            errorMessage);

        await messageBus.EndpointFor(new Uri($"rabbitmq://queue/{DirectorExecutionWorkerRouting.FailureEventQueue}"))
            .SendAsync(message);
    }

    // ---------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------

    private static JsonElement ParsePayload(string instructionJson)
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

    private static (IReadOnlyList<string> ClipIds, double MergedDuration) ParseMergePayload(string instructionJson)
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

        var mergedDuration = 10.0;
        if (payload.TryGetProperty("mergedDurationSeconds", out var durProp) &&
            durProp.ValueKind == JsonValueKind.Number)
        {
            durProp.TryGetDouble(out mergedDuration);
        }

        return (clipIds.AsReadOnly(), mergedDuration);
    }

    private static string? GetOutputUploadUrl(WorkerExecutionTaskContract task, string key)
    {
        if (task.OutputUploadUrls is not null && task.OutputUploadUrls.TryGetValue(key, out var url))
            return url;
        if (key == "default")
            return task.OutputUploadUrl;
        return null;
    }

    private static string? GetOutputStorageKey(WorkerExecutionTaskContract task, string key)
    {
        if (task.OutputStorageKeys is not null && task.OutputStorageKeys.TryGetValue(key, out var sk))
            return sk;
        if (key == "default")
            return task.OutputStorageKey;
        return null;
    }

    private static void TryDeleteFile(string? path)
    {
        try { if (path is not null && File.Exists(path)) File.Delete(path); }
        catch { }
    }

    private static void TryDeleteDirectory(string? path)
    {
        try { if (path is not null && Directory.Exists(path)) Directory.Delete(path, recursive: true); }
        catch { }
    }
}
