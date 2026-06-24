namespace LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Dto;

public sealed record CreateExecutionRequest(Guid PatchId);

public sealed class ApplyExecutionPlanRequest
{
    public IReadOnlyCollection<ApplyExecutionPlanNodeRequest> Nodes { get; set; } = [];
}

public sealed class ApplyExecutionPlanNodeRequest
{
    public Guid? ExecutionNodeId { get; set; }
    public required string OperationType { get; set; }
    public int OperationVersion { get; set; } = 1;
    public string? PluginKey { get; set; }
    public required string WorkerCapability { get; set; }
    public required string InstructionJson { get; set; }
    public IReadOnlyCollection<Guid> DependsOn { get; set; } = [];
    public IReadOnlyDictionary<string, string>? Metadata { get; set; }
}

public sealed record UpdateExecutionNodeStateRequest(
    string Status,
    string? ErrorMessage = null);

public sealed record UpdateExecutionNodeProgressRequest(
    double Progress);

public sealed record RegisterExecutionArtifactRequest(
    string Name,
    string Kind,
    string? StorageKey = null,
    string? MetadataJson = null);
