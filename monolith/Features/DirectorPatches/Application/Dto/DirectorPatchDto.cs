namespace LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;

public class DirectorPatchDto
{
    public Guid PatchId { get; set; }
    public Guid ProjectId { get; set; }
    public string Status { get; set; } = string.Empty;
    public Guid? ExecutionId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public IReadOnlyCollection<DirectorPatchOperationDto> Operations { get; set; } = [];
    public bool CanEdit { get; set; }
}

public sealed class DirectorPatchSnapshotDto : DirectorPatchDto
{
}

public sealed class DirectorPatchOperationDto
{
    public Guid PatchOperationId { get; set; }
    public int SortOrder { get; set; }
    public string OperationType { get; set; } = string.Empty;
    public int OperationVersion { get; set; }
    public string? PluginKey { get; set; }
    public string PayloadJson { get; set; } = "{}";
    public IReadOnlyDictionary<string, string> Outputs { get; set; } = new Dictionary<string, string>();
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
