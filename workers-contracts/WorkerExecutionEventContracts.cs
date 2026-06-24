namespace DirectorWorkers.Contracts;

public sealed record WorkerExecutionProgressContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    Guid LeaseId,
    string WorkerId,
    double Progress,
    string? Phase = null,
    double? PhaseProgress = null,
    double? EtaSeconds = null);

public sealed record WorkerExecutionArtifactContract(
    string Name,
    string Kind,
    string? StorageKey = null,
    string? MetadataJson = null);

public sealed record WorkerExecutionCompletionContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    Guid LeaseId,
    string WorkerId,
    IReadOnlyCollection<WorkerExecutionArtifactContract> Artifacts);

public sealed record WorkerExecutionFailureContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    Guid LeaseId,
    string WorkerId,
    string ErrorMessage);
