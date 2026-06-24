namespace LooselyCoupledMonolith.Features.DirectorPatches.Contracts;

public sealed record DirectorPatchOperationSnapshot(
    Guid PatchOperationId,
    int SortOrder,
    string OperationType,
    int OperationVersion,
    string? PluginKey,
    string PayloadJson,
    IReadOnlyDictionary<string, string> Outputs,
    DateTime CreatedAt,
    DateTime UpdatedAt);

public sealed record DirectorPatchSnapshot(
    Guid PatchId,
    Guid ProjectId,
    string Status,
    Guid? ExecutionId,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyCollection<DirectorPatchOperationSnapshot> Operations);

public sealed record DirectorPatchSnapshotRequest(
    Guid ProjectId,
    Guid PatchId);

public sealed record DirectorPatchValidationRequest(
    Guid ProjectId,
    Guid PatchId);
