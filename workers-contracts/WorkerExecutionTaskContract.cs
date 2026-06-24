namespace DirectorWorkers.Contracts;

/// <summary>
/// Message sent from the Director dispatcher to a worker.
/// The worker downloads input via presigned URLs, processes,
/// uploads output via presigned URLs, and publishes completion/failure events.
/// </summary>
public sealed record WorkerExecutionTaskContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    Guid LeaseId,
    string OperationType,
    int OperationVersion,
    string? PluginKey,
    string WorkerCapability,
    string InstructionJson,
    IReadOnlyDictionary<string, string> Metadata,
    int AttemptNumber,
    DateTime LeaseExpiresAt,
    string? OutputUploadUrl = null,
    string? OutputStorageKey = null,
    IReadOnlyDictionary<string, string?>? OutputUploadUrls = null,
    IReadOnlyDictionary<string, string?>? OutputStorageKeys = null,
    string? InputDownloadUrl = null,
    IReadOnlyDictionary<string, string?>? InputDownloadUrls = null,
    int? CanvasWidth = null,
    int? CanvasHeight = null,
    double? FrameRate = null,
    IReadOnlyList<WorkerTimelineOperationContract>? TimelineOperations = null);
