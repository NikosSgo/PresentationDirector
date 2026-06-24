using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Application;

internal static class DirectorExecutionContractConversions
{
    public static DirectorExecutionNodeDto ToDto(this DirectorExecutionNodeModel node) =>
        new()
        {
            ExecutionNodeId = node.Id,
            OperationType = node.OperationType,
            OperationVersion = node.OperationVersion,
            PluginKey = node.PluginKey,
            WorkerCapability = node.WorkerCapability,
            Status = node.Status.ToString().ToLowerInvariant(),
            InstructionJson = node.InstructionJson,
            ErrorMessage = node.ErrorMessage,
            Progress = node.Progress,
            RetryCount = node.RetryCount,
            DependsOn = node.DependsOn.ToArray(),
            Metadata = node.Metadata,
            CreatedAt = node.CreatedAt,
            UpdatedAt = node.UpdatedAt
        };

    public static DirectorArtifactDto ToDto(this DirectorArtifactModel artifact) =>
        new()
        {
            ArtifactId = artifact.Id,
            ExecutionNodeId = artifact.ExecutionNodeId,
            Name = artifact.Name,
            Kind = artifact.Kind,
            StorageKey = artifact.StorageKey,
            MetadataJson = artifact.MetadataJson,
            CreatedAt = artifact.CreatedAt,
            UpdatedAt = artifact.UpdatedAt
        };

    public static DirectorExecutionDto ToDto(this DirectorExecutionModel execution) =>
        new()
        {
            ExecutionId = execution.Id,
            ProjectId = execution.ProjectId,
            PatchId = execution.PatchId,
            RetryOfExecutionId = execution.RetryOfExecutionId,
            AttemptNumber = execution.AttemptNumber,
            MaxRetryAttempts = execution.MaxRetryAttempts,
            RetryBackoffBaseMs = execution.RetryBackoffBaseMs,
            Status = execution.Status.ToString().ToLowerInvariant(),
            Progress = execution.Progress,
            ErrorSummary = execution.ErrorSummary,
            SubmittedByUserId = execution.SubmittedByUserId,
            CreatedAt = execution.CreatedAt,
            UpdatedAt = execution.UpdatedAt,
            Nodes = execution.Nodes.Select(node => node.ToDto()).ToArray(),
            Artifacts = execution.Artifacts.Select(artifact => artifact.ToDto()).ToArray()
        };

    public static DirectorExecutionSnapshotDto ToSnapshotDto(this DirectorExecutionModel execution) =>
        new()
        {
            ExecutionId = execution.Id,
            ProjectId = execution.ProjectId,
            PatchId = execution.PatchId,
            RetryOfExecutionId = execution.RetryOfExecutionId,
            AttemptNumber = execution.AttemptNumber,
            MaxRetryAttempts = execution.MaxRetryAttempts,
            RetryBackoffBaseMs = execution.RetryBackoffBaseMs,
            Status = execution.Status.ToString().ToLowerInvariant(),
            Progress = execution.Progress,
            ErrorSummary = execution.ErrorSummary,
            SubmittedByUserId = execution.SubmittedByUserId,
            CreatedAt = execution.CreatedAt,
            UpdatedAt = execution.UpdatedAt,
            Nodes = execution.Nodes.Select(node => node.ToDto()).ToArray(),
            Artifacts = execution.Artifacts.Select(artifact => artifact.ToDto()).ToArray()
        };

    public static DirectorExecutionSnapshot ToContract(this DirectorExecutionSnapshotDto dto) =>
        new(
            dto.ExecutionId,
            dto.ProjectId,
            dto.PatchId,
            dto.RetryOfExecutionId,
            dto.AttemptNumber,
            dto.MaxRetryAttempts,
            dto.RetryBackoffBaseMs,
            dto.Status,
            dto.Progress,
            dto.ErrorSummary,
            dto.SubmittedByUserId,
            dto.CreatedAt,
            dto.UpdatedAt,
            dto.Nodes.Select(node => node.ToContract()).ToArray(),
            dto.Artifacts.Select(artifact => artifact.ToContract()).ToArray(),
            dto.Leases.Select(lease => lease.ToContract()).ToArray());

    public static DirectorExecutionSnapshot ToContract(this DirectorExecutionDto dto) =>
        new(
            dto.ExecutionId,
            dto.ProjectId,
            dto.PatchId,
            dto.RetryOfExecutionId,
            dto.AttemptNumber,
            dto.MaxRetryAttempts,
            dto.RetryBackoffBaseMs,
            dto.Status,
            dto.Progress,
            dto.ErrorSummary,
            dto.SubmittedByUserId,
            dto.CreatedAt,
            dto.UpdatedAt,
            dto.Nodes.Select(node => node.ToContract()).ToArray(),
            dto.Artifacts.Select(artifact => artifact.ToContract()).ToArray(),
            dto.Leases.Select(lease => lease.ToContract()).ToArray());

    public static DirectorExecutionNodeSnapshot ToContract(this DirectorExecutionNodeDto dto) =>
        new(
            dto.ExecutionNodeId,
            dto.OperationType,
            dto.OperationVersion,
            dto.PluginKey,
            dto.WorkerCapability,
            dto.Status,
            dto.InstructionJson,
            dto.ErrorMessage,
            dto.Progress,
            dto.DependsOn,
            dto.Metadata,
            dto.CreatedAt,
            dto.UpdatedAt,
            dto.RetryCount);

    public static DirectorExecutionArtifactSnapshot ToContract(this DirectorArtifactDto dto) =>
        new(
            dto.ArtifactId,
            dto.ExecutionNodeId,
            dto.Name,
            dto.Kind,
            dto.StorageKey,
            dto.MetadataJson,
            dto.CreatedAt,
            dto.UpdatedAt);

    public static DirectorExecutionNodeLeaseSnapshot ToContract(this DirectorExecutionNodeLeaseDto dto) =>
        new(
            dto.LeaseId,
            dto.ExecutionNodeId,
            dto.AttemptNumber,
            dto.WorkerCapability,
            dto.QueueName,
            dto.Status,
            dto.WorkerId,
            dto.WorkerName,
            dto.LeaseExpiresAt,
            dto.ClaimedAt,
            dto.LastProgressAt,
            dto.CompletedAt,
            dto.ErrorSummary,
            dto.CreatedAt,
            dto.UpdatedAt);

    public static DirectorWorkerSnapshot ToContract(this DirectorWorkerSnapshotDto dto) =>
        new(
            dto.WorkerId,
            dto.WorkerName,
            dto.WorkerKind,
            dto.WorkerVersion,
            dto.Status,
            dto.LastSeenAt,
            dto.CurrentTaskCount,
            dto.Capabilities,
            dto.Metadata,
            dto.CreatedAt,
            dto.UpdatedAt);

    public static DirectorExecutionActivitySnapshot ToContract(this DirectorExecutionActivityDto dto) =>
        new(
            dto.ActivityId,
            dto.ExecutionId,
            dto.ExecutionNodeId,
            dto.LeaseId,
            dto.ActivityType,
            dto.Summary,
            dto.DetailsJson,
            dto.OccurredAt,
            dto.CreatedAt);
}
