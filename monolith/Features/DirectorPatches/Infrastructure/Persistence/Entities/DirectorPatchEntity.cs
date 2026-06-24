namespace LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Entities;

public sealed class DirectorPatchEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public int Status { get; set; }
    public Guid? ExecutionId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<DirectorPatchOperationEntity> Operations { get; set; } = [];
}

public sealed class DirectorPatchOperationEntity
{
    public Guid Id { get; set; }
    public Guid PatchId { get; set; }
    public DirectorPatchEntity? Patch { get; set; }
    public int SortOrder { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public int OperationVersion { get; set; }
    public string? PluginKey { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public string? OutputsJson { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
