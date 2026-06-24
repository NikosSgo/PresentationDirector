namespace LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;

public class DirectorExecutionDto
{
    public Guid ExecutionId { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PatchId { get; set; }
    public Guid? RetryOfExecutionId { get; set; }
    public int AttemptNumber { get; set; } = 1;
    public int MaxRetryAttempts { get; set; } = 3;
    public int RetryBackoffBaseMs { get; set; } = 5_000;
    public string Status { get; set; } = string.Empty;
    public double Progress { get; set; }
    public string? ErrorSummary { get; set; }
    public Guid? SubmittedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public IReadOnlyCollection<DirectorExecutionNodeDto> Nodes { get; set; } = [];
    public IReadOnlyCollection<DirectorArtifactDto> Artifacts { get; set; } = [];
    public IReadOnlyCollection<DirectorExecutionNodeLeaseDto> Leases { get; set; } = [];
}

public sealed class DirectorExecutionSnapshotDto : DirectorExecutionDto
{
}

public sealed class DirectorExecutionNodeDto
{
    public Guid ExecutionNodeId { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public int OperationVersion { get; set; }
    public string? PluginKey { get; set; }
    public string WorkerCapability { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string InstructionJson { get; set; } = "{}";
    public string? ErrorMessage { get; set; }
    public double Progress { get; set; }
    public int RetryCount { get; set; }
    public IReadOnlyCollection<Guid> DependsOn { get; set; } = [];
    public IReadOnlyDictionary<string, string> Metadata { get; set; } = new Dictionary<string, string>();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DirectorArtifactDto
{
    public Guid ArtifactId { get; set; }
    public Guid? ExecutionNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? StorageKey { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DirectorExecutionNodeLeaseDto
{
    public Guid LeaseId { get; set; }
    public Guid ExecutionNodeId { get; set; }
    public int AttemptNumber { get; set; }
    public string WorkerCapability { get; set; } = string.Empty;
    public string QueueName { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? WorkerId { get; set; }
    public string? WorkerName { get; set; }
    public DateTime LeaseExpiresAt { get; set; }
    public DateTime? ClaimedAt { get; set; }
    public DateTime? LastProgressAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public string? ErrorSummary { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DirectorWorkerSnapshotDto
{
    public string WorkerId { get; set; } = string.Empty;
    public string WorkerName { get; set; } = string.Empty;
    public string WorkerKind { get; set; } = string.Empty;
    public string WorkerVersion { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public DateTime LastSeenAt { get; set; }
    public int CurrentTaskCount { get; set; }
    public IReadOnlyCollection<string> Capabilities { get; set; } = [];
    public IReadOnlyDictionary<string, string>? Metadata { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DirectorExecutionActivityDto
{
    public Guid ActivityId { get; set; }
    public Guid ExecutionId { get; set; }
    public Guid? ExecutionNodeId { get; set; }
    public Guid? LeaseId { get; set; }
    public string ActivityType { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? DetailsJson { get; set; }
    public DateTime OccurredAt { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class ExecutionArtifactLinkDto
{
    public Guid ArtifactId { get; set; }
    public Guid? ExecutionNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = string.Empty;
    public string? StorageKey { get; set; }
    public string? DownloadUrl { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAt { get; set; }
}

public sealed class DirectorArtifactDownloadResult
{
    public required Stream Content { get; init; }
    public required string ContentType { get; init; }
    public required string FileName { get; init; }
}

public sealed class PromoteExecutionArtifactResult
{
    public Guid AssetId { get; init; }
}
