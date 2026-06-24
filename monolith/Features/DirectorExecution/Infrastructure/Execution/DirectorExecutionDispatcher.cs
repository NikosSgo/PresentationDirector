using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Features.DirectorExecution.Application;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using DirectorWorkers.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Realtime;
using LooselyCoupledMonolith.Features.DirectorFile;
using LooselyCoupledMonolith.Features.DirectorFile.Models;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using Wolverine;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public interface IDirectorExecutionDispatcher
{
    Task<Result<DirectorExecutionDto>> DispatchReadyAsync(Guid projectId, Guid executionId, CancellationToken ct);
}

public sealed class BrokerDirectorExecutionDispatcher : IDirectorExecutionDispatcher
{
    private readonly IDirectorExecutionRepository _executionRepository;
    private readonly IDirectorExecutionUnitOfWork _unitOfWork;
    private readonly IDirectorWorkerRuntimeStore _workerRuntimeStore;
    private readonly IDirectorExecutionActivityStore _activityStore;
    private readonly IMessageBus _messageBus;
    private readonly IServiceProvider _serviceProvider;
    private readonly IDirectorFileService _fileService;
    private readonly IDirectorAssetStorage _assetStorage;
    private readonly IDirectorProjectReadQueries _projectReadQueries;
    private readonly IDirectorPatchReadQueries _patchReadQueries;
    private readonly Dictionary<string, IOperationProcessor> _processorMap;

    public BrokerDirectorExecutionDispatcher(
        IDirectorExecutionRepository executionRepository,
        IDirectorExecutionUnitOfWork unitOfWork,
        IDirectorWorkerRuntimeStore workerRuntimeStore,
        IDirectorExecutionActivityStore activityStore,
        IMessageBus messageBus,
        IServiceProvider serviceProvider,
        IDirectorFileService fileService,
        IDirectorAssetStorage assetStorage,
        IDirectorProjectReadQueries projectReadQueries,
        IDirectorPatchReadQueries patchReadQueries,
        IEnumerable<IOperationProcessor> processors)
    {
        _executionRepository = executionRepository;
        _unitOfWork = unitOfWork;
        _workerRuntimeStore = workerRuntimeStore;
        _activityStore = activityStore;
        _messageBus = messageBus;
        _serviceProvider = serviceProvider;
        _fileService = fileService;
        _assetStorage = assetStorage;
        _projectReadQueries = projectReadQueries;
        _patchReadQueries = patchReadQueries;
        _processorMap = processors.ToDictionary(p => p.OperationType);
    }

    private IExecutionSignalRNotifier? Notifier => _serviceProvider.GetService<IExecutionSignalRNotifier>();

    public async Task<Result<DirectorExecutionDto>> DispatchReadyAsync(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var execution = await _executionRepository.GetByIdAsync(executionId, ct);
        if (execution is null || execution.ProjectId != projectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        var previousStatus = execution.Status;
        var readyNodes = execution.GetReadyNodes().ToArray();
        if (readyNodes.Length == 0)
        {
            return Result.Ok(execution.ToDto());
        }

        foreach (var node in readyNodes)
        {
            execution.StartNode(node.Id);
            await SaveAsync(execution, ct);

            var notifier = Notifier;
            if (notifier is not null)
            {
                await notifier.NotifyNodeStatusChanged(
                    execution.Id,
                    node.Id,
                    node.OperationType,
                    DirectorExecutionNodeModel.NodeStatus.Running.ToString(),
                    execution.Progress,
                    null,
                    ct);

                if (execution.Status != previousStatus)
                {
                    await notifier.NotifyExecutionStatusChanged(
                        execution.Id,
                        execution.Status.ToString(),
                        execution.Progress,
                        null,
                        ct);
                }
            }

            try
            {
                await DispatchToBrokerAsync(execution, node, ct);
            }
            catch (Exception ex)
            {
                execution = await _executionRepository.GetByIdAsync(executionId, ct) ?? execution;
                execution.FailNode(node.Id, $"Failed to dispatch worker task: {ex.Message}");
                await SaveAsync(execution, ct);
                return Result.Fail<DirectorExecutionDto>(ex.Message);
            }

            execution = await _executionRepository.GetByIdAsync(executionId, ct) ?? execution;
        }

        return Result.Ok((await _executionRepository.GetByIdAsync(executionId, ct) ?? execution).ToDto());
    }

    private static bool IsTimelineRender(string op) => op is "render-preview" or "export-video";

    // Execution-node instruction JSON may carry the asset id either at the root or under a
    // nested "payload" object (the enriched shape), so check both.
    private static bool TryExtractAssetId(string instructionJson, out Guid assetId)
    {
        assetId = Guid.Empty;
        try
        {
            using var doc = JsonDocument.Parse(instructionJson);
            var root = doc.RootElement;
            if (TryReadAssetId(root, out assetId)) return true;
            if (root.TryGetProperty("payload", out var payload) && payload.ValueKind == JsonValueKind.Object)
                return TryReadAssetId(payload, out assetId);
        }
        catch (JsonException) { }
        return false;

        static bool TryReadAssetId(JsonElement el, out Guid id)
        {
            id = Guid.Empty;
            return el.TryGetProperty("assetId", out var a)
                && a.ValueKind == JsonValueKind.String
                && Guid.TryParse(a.GetString(), out id);
        }
    }

    private async Task DispatchToBrokerAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        CancellationToken ct)
    {
        var queueName = DirectorExecutionWorkerRouting.ResolveQueue(node.WorkerCapability);
        var leaseExpiresAt = DateTime.UtcNow.AddMinutes(10);
        var lease = await _workerRuntimeStore.CreateQueuedLeaseAsync(
            execution.Id,
            node.Id,
            execution.AttemptNumber,
            node.WorkerCapability,
            queueName,
            leaseExpiresAt,
            ct);

        // Generate per-output-key storage keys and presigned upload URLs.
        // The worker uploads each result directly to its URL.
        var outputKeys = _processorMap.TryGetValue(node.OperationType, out var processor)
            ? processor.GetOutputKeys(node.InstructionJson)
            : (IReadOnlyList<string>)(["default"]);

        var outputUploadUrls = new Dictionary<string, string?>();
        var outputStorageKeys = new Dictionary<string, string?>();

        foreach (var key in outputKeys)
        {
            var ext = GetExtension(node.OperationType);
            var suffix = key == "default" ? ext : $".{key}{ext}";
            var storageKey = $"projects/{execution.ProjectId:D}/generated/{node.OperationType}/{execution.Id:N}_{node.Id:N}{suffix}";
            var fileRef = new ProjectFileRef
            {
                ProjectId = execution.ProjectId,
                Category = FileCategory.Generated,
                RelativePath = $"{node.OperationType}/{execution.Id:N}_{node.Id:N}{suffix}"
            };
            var uploadUrl = await _fileService.GetUploadUrlAsync(
                fileRef,
                leaseExpiresAt - DateTime.UtcNow + TimeSpan.FromMinutes(1),
                ct);
            outputUploadUrls[key] = uploadUrl;
            outputStorageKeys[key] = storageKey;
        }

        // Parse instruction JSON for source storage key and generate presigned download URL.
        string? inputDownloadUrl = null;
        try
        {
            using var doc = JsonDocument.Parse(node.InstructionJson);
            if (doc.RootElement.TryGetProperty("payload", out var payload) &&
                payload.TryGetProperty("storageKey", out var storageKeyEl) &&
                storageKeyEl.ValueKind == JsonValueKind.String)
            {
                var storageKey = storageKeyEl.GetString();
                if (!string.IsNullOrWhiteSpace(storageKey))
                {
                    inputDownloadUrl = await _assetStorage.GetPresignedDownloadUrlAsync(
                        storageKey,
                        leaseExpiresAt - DateTime.UtcNow + TimeSpan.FromMinutes(1),
                        ct);
                }
            }
        }
        catch (JsonException)
        {
            // Instruction JSON not parseable — skip input download URL generation.
        }

        // For single-output operations, fill legacy params for backward compat
        var firstKey = outputKeys.Count == 1 ? outputKeys[0] : null;
        var singleUploadUrl = firstKey is not null ? outputUploadUrls[firstKey] : null;
        var singleStorageKey = firstKey is not null ? outputStorageKeys[firstKey] : null;

        int? canvasWidth = null, canvasHeight = null;
        double? frameRate = null;
        try
        {
            var projectDto = await _projectReadQueries.GetByIdAsync(execution.ProjectId, ct);
            if (projectDto is not null)
            {
                canvasWidth = projectDto.CanvasWidth;
                canvasHeight = projectDto.CanvasHeight;
                frameRate = projectDto.FrameRate;
            }
        }
        catch
        {
            // non-critical — worker will use defaults
        }

        IReadOnlyList<WorkerTimelineOperationContract>? timelineOps = null;
        IReadOnlyDictionary<string, string?>? inputDownloadUrls = null;

        if (IsTimelineRender(node.OperationType))
        {
            // Snapshot model: the timeline being rendered is exactly the current patch
            // (the same single patch the frontend derives the timeline from). We do NOT
            // replay prior submitted patches — doing so accumulated clips across renders
            // (each render committed the draft and the next render re-summed all of them),
            // which made the export diverge from what the editor shows.
            var renderOpTypes = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                { "render-preview", "export-video", "render-chunk", "merge-chunks" };

            var combinedOps = new List<WorkerTimelineOperationContract>();
            var assetIds = new HashSet<Guid>();

            // Bookkeeping (timeline-mutating) operations are no longer execution nodes — read the
            // timeline straight from the patch (the same single patch the editor derives from) and
            // re-wrap each op in the execution-enriched instruction shape the worker expects.
            var renderPatch = await _patchReadQueries.GetByIdAsync(execution.ProjectId, execution.PatchId, ct);
            foreach (var op in (renderPatch?.Operations ?? []).OrderBy(o => o.SortOrder))
            {
                if (renderOpTypes.Contains(op.OperationType)) continue;
                var enriched = JsonSerializer.Serialize(new
                {
                    patchId = execution.PatchId,
                    patchOperationId = op.PatchOperationId,
                    operation = op.OperationType,
                    payload = JsonSerializer.Deserialize<JsonElement>(op.PayloadJson)
                });
                combinedOps.Add(new WorkerTimelineOperationContract(
                    op.PatchOperationId, op.OperationType, enriched, op.SortOrder));

                if (string.Equals(op.OperationType, "add-asset-to-timeline", StringComparison.OrdinalIgnoreCase)
                    && TryExtractAssetId(enriched, out var aid))
                    assetIds.Add(aid);
            }

            // If the current patch has no add-subtitle-track, pull the most recent one from
            // prior committed patches so subtitles survive across patch boundaries.
            if (!combinedOps.Any(op => string.Equals(op.OperationType, "add-subtitle-track", StringComparison.OrdinalIgnoreCase)))
            {
                var allPatches = await _patchReadQueries.ListByProjectAsync(execution.ProjectId, ct);
                var latestSubtitleOp = allPatches
                    .Where(p => p.PatchId != execution.PatchId && !string.Equals(p.Status, "draft", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(p => p.UpdatedAt)
                    .SelectMany(p => p.Operations)
                    .FirstOrDefault(op => string.Equals(op.OperationType, "add-subtitle-track", StringComparison.OrdinalIgnoreCase));

                if (latestSubtitleOp is not null)
                {
                    var maxSort = combinedOps.Count > 0 ? combinedOps.Max(o => o.SortOrder) + 1 : 0;
                    combinedOps.Add(new WorkerTimelineOperationContract(
                        latestSubtitleOp.PatchOperationId,
                        "add-subtitle-track",
                        latestSubtitleOp.PayloadJson,
                        maxSort));
                }
            }

            timelineOps = combinedOps;

            var urls = new Dictionary<string, string?>();
            foreach (var aid in assetIds)
            {
                var asset = await _projectReadQueries.GetAssetAsync(execution.ProjectId, aid, ct);
                if (asset?.StorageKey is null) continue;
                var url = await _assetStorage.GetPresignedDownloadUrlAsync(
                    asset.StorageKey, leaseExpiresAt - DateTime.UtcNow + TimeSpan.FromMinutes(1), ct);
                if (url is null) continue; // leave absent → worker throws a clear "No download URL for asset" error
                urls[aid.ToString()] = url;
            }

            // Also generate presigned download URLs for motion graphic WebM files (keyed by graphicId).
            // add-motion-graphic is timeline-mutating → read from the patch ops (raw payload), not nodes.
            foreach (var op in (renderPatch?.Operations ?? []).Where(o => o.OperationType == "add-motion-graphic"))
            {
                try
                {
                    using var d = JsonDocument.Parse(op.PayloadJson);
                    var pl = d.RootElement;

                    if (!pl.TryGetProperty("storageKey", out var skEl) || skEl.ValueKind != JsonValueKind.String) continue;
                    var storageKey = skEl.GetString();
                    if (string.IsNullOrWhiteSpace(storageKey)) continue;

                    var graphicId = pl.TryGetProperty("graphicId", out var gEl) && gEl.ValueKind == JsonValueKind.String
                        ? gEl.GetString()
                        : op.PatchOperationId.ToString();
                    if (string.IsNullOrWhiteSpace(graphicId)) continue;

                    var mgUrl = await _assetStorage.GetPresignedDownloadUrlAsync(
                        storageKey, leaseExpiresAt - DateTime.UtcNow + TimeSpan.FromMinutes(1), ct);
                    if (mgUrl is not null)
                        urls[graphicId] = mgUrl;
                }
                catch (JsonException) { }
            }

            inputDownloadUrls = urls;
        }

        var task = new WorkerExecutionTaskContract(
            execution.ProjectId,
            execution.Id,
            node.Id,
            lease.LeaseId,
            node.OperationType,
            node.OperationVersion,
            node.PluginKey,
            node.WorkerCapability,
            node.InstructionJson,
            node.Metadata,
            execution.AttemptNumber,
            lease.LeaseExpiresAt,
            singleUploadUrl,
            singleStorageKey,
            outputUploadUrls,
            outputStorageKeys,
            inputDownloadUrl,
            inputDownloadUrls,
            canvasWidth,
            canvasHeight,
            frameRate,
            timelineOps);

        var endpointUri = new Uri($"rabbitmq://queue/{queueName}");
        await _messageBus.EndpointFor(endpointUri).SendAsync(task);
        await _activityStore.AppendAsync(
            execution.Id,
            "worker.dispatch.sent",
            $"Dispatched node {node.Id} to queue '{queueName}' with {outputKeys.Count} output(s).",
            node.Id,
            lease.LeaseId,
            new
            {
                queueName,
                node.OperationType,
                node.WorkerCapability,
                execution.AttemptNumber,
                outputKeys,
                hasPresignedUrl = singleUploadUrl is not null
            },
            ct);
    }

    private static string GetExtension(string operationType)
        => operationType switch
        {
            "merge-clips" or "render-preview" or "export-video" => ".mp4",
            "generate-thumbnail" => ".jpg",
            "add-subtitle-track" => ".vtt",
            _ => ".bin"
        };

    private async Task SaveAsync(
        DirectorExecutionModel execution,
        CancellationToken ct)
    {
        await using var scope = await _unitOfWork.BeginAsync(ct);
        await _executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);
    }
}
