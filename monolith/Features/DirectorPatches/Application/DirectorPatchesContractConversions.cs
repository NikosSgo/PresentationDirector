using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Contracts;
using LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Application;

internal static class DirectorPatchesContractConversions
{
    public static DirectorPatchOperationDto ToDto(this DirectorPatchOperationModel operation) =>
        new()
        {
            PatchOperationId = operation.Id,
            SortOrder = operation.SortOrder,
            OperationType = operation.OperationType,
            OperationVersion = operation.OperationVersion,
            PluginKey = operation.PluginKey,
            PayloadJson = operation.PayloadJson,
            Outputs = operation.Outputs,
            CreatedAt = operation.CreatedAt,
            UpdatedAt = operation.UpdatedAt
        };

    public static DirectorPatchDto ToDto(this DirectorPatchModel patch) =>
        new()
        {
            PatchId = patch.Id,
            ProjectId = patch.ProjectId,
            Status = patch.Status.ToString().ToLowerInvariant(),
            ExecutionId = patch.ExecutionId,
            CreatedAt = patch.CreatedAt,
            UpdatedAt = patch.UpdatedAt,
            Operations = patch.Operations.Select(operation => operation.ToDto()).ToArray(),
            CanEdit = patch.CanEdit()
        };

    public static DirectorPatchSnapshotDto ToSnapshotDto(this DirectorPatchModel patch) =>
        new()
        {
            PatchId = patch.Id,
            ProjectId = patch.ProjectId,
            Status = patch.Status.ToString().ToLowerInvariant(),
            ExecutionId = patch.ExecutionId,
            CreatedAt = patch.CreatedAt,
            UpdatedAt = patch.UpdatedAt,
            Operations = patch.Operations.Select(operation => operation.ToDto()).ToArray(),
            CanEdit = patch.CanEdit()
        };

    public static DirectorPatchSnapshot ToContract(this DirectorPatchSnapshotDto dto) =>
        new(
            dto.PatchId,
            dto.ProjectId,
            dto.Status,
            dto.ExecutionId,
            dto.CreatedAt,
            dto.UpdatedAt,
            dto.Operations.Select(operation => operation.ToContract()).ToArray());

    public static DirectorPatchOperationSnapshot ToContract(this DirectorPatchOperationDto dto) =>
        new(
            dto.PatchOperationId,
            dto.SortOrder,
            dto.OperationType,
            dto.OperationVersion,
            dto.PluginKey,
            dto.PayloadJson,
            dto.Outputs,
            dto.CreatedAt,
            dto.UpdatedAt);

    public static DirectorPatchSnapshot ToContract(this DirectorPatchDto dto) =>
        new(
            dto.PatchId,
            dto.ProjectId,
            dto.Status,
            dto.ExecutionId,
            dto.CreatedAt,
            dto.UpdatedAt,
            dto.Operations.Select(operation => operation.ToContract()).ToArray());
}
