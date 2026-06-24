namespace LooselyCoupledMonolith.Features.DirectorExecution.Contracts;

public sealed record DirectorExecutionNodeSnapshot(
    Guid ExecutionNodeId,
    string OperationType,
    int OperationVersion,
    string? PluginKey,
    string WorkerCapability,
    string Status,
    string InstructionJson,
    string? ErrorMessage,
    double Progress,
    IReadOnlyCollection<Guid> DependsOn,
    IReadOnlyDictionary<string, string> Metadata,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    int RetryCount = 0);

public sealed record DirectorExecutionArtifactSnapshot(
    Guid ArtifactId,
    Guid? ExecutionNodeId,
    string Name,
    string Kind,
    string? StorageKey,
    string? MetadataJson,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record DirectorExecutionNodeLeaseSnapshot(
    Guid LeaseId,
    Guid ExecutionNodeId,
    int AttemptNumber,
    string WorkerCapability,
    string QueueName,
    string Status,
    string? WorkerId,
    string? WorkerName,
    DateTime LeaseExpiresAt,
    DateTime? ClaimedAt,
    DateTime? LastProgressAt,
    DateTime? CompletedAt,
    string? ErrorSummary,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record DirectorWorkerSnapshot(
    string WorkerId,
    string WorkerName,
    string WorkerKind,
    string WorkerVersion,
    string Status,
    DateTime LastSeenAt,
    int CurrentTaskCount,
    IReadOnlyCollection<string> Capabilities,
    IReadOnlyDictionary<string, string>? Metadata,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record DirectorExecutionActivitySnapshot(
    Guid ActivityId,
    Guid ExecutionId,
    Guid? ExecutionNodeId,
    Guid? LeaseId,
    string ActivityType,
    string Summary,
    string? DetailsJson,
    DateTime OccurredAt,
    DateTime CreatedAt);

public sealed record DirectorExecutionSnapshot(
    Guid ExecutionId,
    Guid ProjectId,
    Guid PatchId,
    Guid? RetryOfExecutionId,
    int AttemptNumber,
    int MaxRetryAttempts,
    int RetryBackoffBaseMs,
    string Status,
    double Progress,
    string? ErrorSummary,
    Guid? SubmittedByUserId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyCollection<DirectorExecutionNodeSnapshot> Nodes,
    IReadOnlyCollection<DirectorExecutionArtifactSnapshot> Artifacts,
    IReadOnlyCollection<DirectorExecutionNodeLeaseSnapshot> Leases);

public sealed record ApplyExecutionPlanRequestContract(
    Guid ProjectId,
    Guid ExecutionId,
    IReadOnlyCollection<ApplyExecutionPlanNodeContract> Nodes);

public sealed record ApplyExecutionPlanNodeContract(
    Guid? ExecutionNodeId,
    string OperationType,
    int OperationVersion,
    string? PluginKey,
    string WorkerCapability,
    string InstructionJson,
    IReadOnlyCollection<Guid> DependsOn,
    IReadOnlyDictionary<string, string>? Metadata = null);

public sealed record UpdateExecutionNodeStateContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    string Status,
    string? ErrorMessage = null);

public sealed record UpdateExecutionNodeProgressContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    double Progress);

public sealed record RegisterExecutionArtifactContract(
    Guid ProjectId,
    Guid ExecutionId,
    Guid ExecutionNodeId,
    string Name,
    string Kind,
    string? StorageKey = null,
    string? MetadataJson = null);

public sealed record ExecutionSnapshotRequestContract(
    Guid ProjectId,
    Guid ExecutionId);
