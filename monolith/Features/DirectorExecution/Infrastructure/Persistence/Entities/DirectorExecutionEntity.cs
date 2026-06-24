namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Entities;

public sealed class DirectorExecutionEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid PatchId { get; set; }
    public Guid? RetryOfExecutionId { get; set; }
    public int AttemptNumber { get; set; } = 1;
    public int MaxRetryAttempts { get; set; } = 3;
    public int RetryBackoffBaseMs { get; set; } = 5_000;
    public int Status { get; set; }
    public double Progress { get; set; }
    public string? ErrorSummary { get; set; }
    public Guid? SubmittedByUserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<DirectorExecutionNodeEntity> Nodes { get; set; } = [];
    public List<DirectorArtifactEntity> Artifacts { get; set; } = [];
    public List<DirectorExecutionNodeLeaseEntity> Leases { get; set; } = [];
    public List<DirectorExecutionActivityEntity> Activities { get; set; } = [];
}

public sealed class DirectorExecutionNodeEntity
{
    public Guid Id { get; set; }
    public Guid ExecutionId { get; set; }
    public DirectorExecutionEntity? Execution { get; set; }
    public int SortOrder { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public int OperationVersion { get; set; }
    public string? PluginKey { get; set; }
    public string WorkerCapability { get; set; } = string.Empty;
    public int Status { get; set; }
    public string InstructionJson { get; set; } = "{}";
    public string? ErrorMessage { get; set; }
    public double Progress { get; set; }
    public int RetryCount { get; set; }
    public int RedispatchCount { get; set; }
    public int MaxRedispatchAttempts { get; set; } = 5;
    public string? MetadataJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<DirectorExecutionLinkEntity> Dependencies { get; set; } = [];
}

public sealed class DirectorExecutionLinkEntity
{
    public Guid ExecutionNodeId { get; set; }
    public DirectorExecutionNodeEntity? ExecutionNode { get; set; }
    public Guid DependsOnNodeId { get; set; }
}

public sealed class DirectorArtifactEntity
{
    public Guid Id { get; set; }
    public Guid ExecutionId { get; set; }
    public DirectorExecutionEntity? Execution { get; set; }
    public Guid? ExecutionNodeId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Kind { get; set; } = "output";
    public string? StorageKey { get; set; }
    public string? MetadataJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DirectorExecutionNodeLeaseEntity
{
    public Guid Id { get; set; }
    public Guid ExecutionId { get; set; }
    public DirectorExecutionEntity? Execution { get; set; }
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

public sealed class DirectorExecutionActivityEntity
{
    public Guid Id { get; set; }
    public Guid ExecutionId { get; set; }
    public DirectorExecutionEntity? Execution { get; set; }
    public Guid? ExecutionNodeId { get; set; }
    public Guid? LeaseId { get; set; }
    public string ActivityType { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string? DetailsJson { get; set; }
    public DateTime OccurredAt { get; set; }
    public DateTime CreatedAt { get; set; }
}
