using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Repositories;

public sealed class DirectorExecutionRepository(
    DirectorExecutionDbContext dbContext
) : IDirectorExecutionRepository
{
    public async Task<DirectorExecutionModel?> GetByIdAsync(Guid executionId, CancellationToken ct) =>
        ToModel(await QueryExecutions().FirstOrDefaultAsync(execution => execution.Id == executionId, ct));

    public async Task AddAsync(DirectorExecutionModel execution, CancellationToken ct)
    {
        await dbContext.Executions.AddAsync(ToEntity(execution), ct);
        dbContext.EnqueueDomainEvents(execution.PullDomainEvents());
    }

    public async Task UpdateAsync(DirectorExecutionModel execution, CancellationToken ct)
    {
        var entity = await QueryExecutions(track: true)
            .FirstOrDefaultAsync(storedExecution => storedExecution.Id == execution.Id, ct);

        if (entity is null)
        {
            await AddAsync(execution, ct);
            return;
        }

        entity.ProjectId = execution.ProjectId;
        entity.PatchId = execution.PatchId;
        entity.RetryOfExecutionId = execution.RetryOfExecutionId;
        entity.AttemptNumber = execution.AttemptNumber;
        entity.Status = (int)execution.Status;
        entity.Progress = execution.Progress;
        entity.ErrorSummary = execution.ErrorSummary;
        entity.SubmittedByUserId = execution.SubmittedByUserId;
        entity.CreatedAt = execution.CreatedAt;
        entity.UpdatedAt = execution.UpdatedAt;
        SyncNodes(execution, entity);
        SyncArtifacts(execution, entity);
        dbContext.EnqueueDomainEvents(execution.PullDomainEvents());
    }

    public void Remove(DirectorExecutionModel execution) =>
        dbContext.Executions.Remove(ToEntity(execution));

    public async Task<IReadOnlyCollection<DirectorExecutionModel>> GetFailedWithRetryableNodesAsync(CancellationToken ct)
    {
        // Fetch failed executions that have nodes with RetryCount < MaxRetryAttempts.
        var entities = await dbContext.Executions
            .AsNoTracking()
            .Include(e => e.Nodes)
                .ThenInclude(n => n.Dependencies)
            .Where(e => e.Status == (int)DirectorExecutionModel.ExecutionStatus.Failed
                && e.Nodes.Any(n => n.Status == (int)DirectorExecutionNodeModel.NodeStatus.Failed
                    && n.RetryCount < e.MaxRetryAttempts))
            .AsSplitQuery()
            .ToListAsync(ct);

        return entities.Select(ToModel).Where(m => m is not null).Cast<DirectorExecutionModel>().ToArray();
    }

    private IQueryable<DirectorExecutionEntity> QueryExecutions(bool track = false)
    {
        var query = dbContext.Executions
            .Include(execution => execution.Nodes)
                .ThenInclude(node => node.Dependencies)
            .Include(execution => execution.Artifacts)
            .AsSplitQuery();

        return track ? query : query.AsNoTracking();
    }

    private static DirectorExecutionModel? ToModel(DirectorExecutionEntity? entity) =>
        entity is null
            ? null
            : DirectorExecutionModel.Restore(
                entity.Id,
                entity.ProjectId,
                entity.PatchId,
                entity.RetryOfExecutionId,
                entity.AttemptNumber,
                (DirectorExecutionModel.ExecutionStatus)entity.Status,
                entity.Progress,
                entity.ErrorSummary,
                entity.SubmittedByUserId,
                entity.CreatedAt,
                entity.UpdatedAt,
                entity.Nodes.Select(node => DirectorExecutionNodeModel.Restore(
                    node.Id,
                    node.ExecutionId,
                    node.SortOrder,
                    node.OperationType,
                    node.OperationVersion,
                    node.PluginKey,
                    node.WorkerCapability,
                    (DirectorExecutionNodeModel.NodeStatus)node.Status,
                    node.InstructionJson,
                    node.ErrorMessage,
                    node.Progress,
                    node.RetryCount,
                    node.RedispatchCount,
                    node.MaxRedispatchAttempts,
                    node.MetadataJson,
                    node.Dependencies.Select(dep => dep.DependsOnNodeId),
                    node.CreatedAt,
                    node.UpdatedAt)),
                entity.Artifacts.Select(artifact => DirectorArtifactModel.Restore(
                    artifact.Id,
                    artifact.ExecutionId,
                    artifact.ExecutionNodeId,
                    artifact.Name,
                    artifact.Kind,
                    artifact.StorageKey,
                    artifact.MetadataJson,
                    artifact.CreatedAt,
                    artifact.UpdatedAt)));

    private static DirectorExecutionEntity ToEntity(DirectorExecutionModel model)
    {
        var entity = new DirectorExecutionEntity
        {
            Id = model.Id,
            ProjectId = model.ProjectId,
            PatchId = model.PatchId,
            RetryOfExecutionId = model.RetryOfExecutionId,
            AttemptNumber = model.AttemptNumber,
            MaxRetryAttempts = model.MaxRetryAttempts,
            RetryBackoffBaseMs = model.RetryBackoffBaseMs,
            Status = (int)model.Status,
            Progress = model.Progress,
            ErrorSummary = model.ErrorSummary,
            SubmittedByUserId = model.SubmittedByUserId,
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt
        };

        SyncNodes(model, entity);
        SyncArtifacts(model, entity);
        return entity;
    }

    private static void SyncNodes(DirectorExecutionModel model, DirectorExecutionEntity entity)
    {
            entity.Nodes.Clear();

        foreach (var node in model.Nodes.OrderBy(item => item.SortOrder))
        {
            entity.Nodes.Add(ToEntity(node));
        }
    }

    private static void SyncArtifacts(DirectorExecutionModel model, DirectorExecutionEntity entity)
    {
        entity.Artifacts.Clear();

        foreach (var artifact in model.Artifacts)
        {
            entity.Artifacts.Add(ToEntity(artifact));
        }
    }

    private static DirectorExecutionNodeEntity ToEntity(DirectorExecutionNodeModel model) =>
        new()
        {
            Id = model.Id,
            ExecutionId = model.ExecutionId,
            SortOrder = model.SortOrder,
            OperationType = model.OperationType,
            OperationVersion = model.OperationVersion,
            PluginKey = model.PluginKey,
            WorkerCapability = model.WorkerCapability,
            Status = (int)model.Status,
            InstructionJson = model.InstructionJson,
            ErrorMessage = model.ErrorMessage,
            Progress = model.Progress,
            RetryCount = model.RetryCount,
            RedispatchCount = model.RedispatchCount,
            MaxRedispatchAttempts = model.MaxRedispatchAttempts,
            MetadataJson = JsonSerializer.Serialize(model.Metadata),
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt,
            Dependencies = model.DependsOn.Select(dependsOnId => new DirectorExecutionLinkEntity
            {
                ExecutionNodeId = model.Id,
                DependsOnNodeId = dependsOnId
            }).ToList()
        };

    private static DirectorArtifactEntity ToEntity(DirectorArtifactModel model) =>
        new()
        {
            Id = model.Id,
            ExecutionId = model.ExecutionId,
            ExecutionNodeId = model.ExecutionNodeId,
            Name = model.Name,
            Kind = model.Kind,
            StorageKey = model.StorageKey,
            MetadataJson = model.MetadataJson,
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt
        };
}

public sealed class DirectorExecutionReadQueries(
    DirectorExecutionDbContext dbContext
) : IDirectorExecutionReadQueries
{
    public async Task<DirectorExecutionDto?> GetByIdAsync(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var entity = await QueryExecutions()
            .FirstOrDefaultAsync(execution => execution.ProjectId == projectId && execution.Id == executionId, ct);

        return entity is null ? null : ToDto(entity);
    }

    public async Task<DirectorExecutionDto?> GetByPatchAsync(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var entity = await QueryExecutions()
            .Where(execution => execution.ProjectId == projectId && execution.PatchId == patchId)
            .OrderByDescending(execution => execution.AttemptNumber)
            .ThenByDescending(execution => execution.CreatedAt)
            .FirstOrDefaultAsync(ct);

        return entity is null ? null : ToDto(entity);
    }

    public async Task<IReadOnlyCollection<DirectorExecutionDto>> ListByProjectAsync(Guid projectId, CancellationToken ct)
    {
        var executions = await QueryExecutions()
            .Where(execution => execution.ProjectId == projectId)
            .OrderByDescending(execution => execution.CreatedAt)
            .ThenByDescending(execution => execution.AttemptNumber)
            .ToListAsync(ct);

        return executions.Select(ToDto).ToArray();
    }

    public async Task<IReadOnlyCollection<DirectorExecutionNodeDto>> GetReadyNodesAsync(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var execution = await QueryExecutions()
            .FirstOrDefaultAsync(item => item.ProjectId == projectId && item.Id == executionId, ct);

        return execution is null
            ? []
            : execution.Nodes
                .Where(node => node.Status == (int)DirectorExecutionNodeModel.NodeStatus.Pending &&
                    node.Dependencies.All(dep => execution.Nodes.Any(other => other.Id == dep.DependsOnNodeId && other.Status == (int)DirectorExecutionNodeModel.NodeStatus.Succeeded)))
                .OrderBy(node => node.SortOrder)
                .Select(ToNodeDto)
                .ToArray();
    }

    public async Task<DirectorExecutionSnapshotDto?> GetSnapshotAsync(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var entity = await QueryExecutions()
            .FirstOrDefaultAsync(execution => execution.ProjectId == projectId && execution.Id == executionId, ct);

        return entity is null ? null : ToSnapshotDto(entity);
    }

    public async Task<IReadOnlyCollection<DirectorExecutionActivityDto>> ListActivityAsync(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var executionExists = await dbContext.Executions.AsNoTracking()
            .AnyAsync(execution => execution.ProjectId == projectId && execution.Id == executionId, ct);

        if (!executionExists)
        {
            return [];
        }

        var activities = await dbContext.Activities
            .AsNoTracking()
            .Where(activity => activity.ExecutionId == executionId)
            .OrderByDescending(activity => activity.OccurredAt)
            .ThenByDescending(activity => activity.CreatedAt)
            .ToListAsync(ct);

        return activities.Select(ToActivityDto).ToArray();
    }

    private IQueryable<DirectorExecutionEntity> QueryExecutions() =>
        dbContext.Executions
            .AsNoTracking()
            .Include(execution => execution.Nodes)
                .ThenInclude(node => node.Dependencies)
            .Include(execution => execution.Artifacts)
            .Include(execution => execution.Leases)
            .AsSplitQuery();

    private static DirectorExecutionDto ToDto(DirectorExecutionEntity entity) =>
        new()
        {
            ExecutionId = entity.Id,
            ProjectId = entity.ProjectId,
            PatchId = entity.PatchId,
            RetryOfExecutionId = entity.RetryOfExecutionId,
            AttemptNumber = entity.AttemptNumber,
            MaxRetryAttempts = entity.MaxRetryAttempts,
            RetryBackoffBaseMs = entity.RetryBackoffBaseMs,
            Status = ((DirectorExecutionModel.ExecutionStatus)entity.Status).ToString().ToLowerInvariant(),
            Progress = entity.Progress,
            ErrorSummary = entity.ErrorSummary,
            SubmittedByUserId = entity.SubmittedByUserId,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            Nodes = entity.Nodes.OrderBy(node => node.SortOrder).Select(ToNodeDto).ToArray(),
            Artifacts = entity.Artifacts.Select(ToArtifactDto).ToArray(),
            Leases = entity.Leases
                .OrderByDescending(lease => lease.AttemptNumber)
                .ThenByDescending(lease => lease.CreatedAt)
                .Select(ToLeaseDto)
                .ToArray()
        };

    private static DirectorExecutionSnapshotDto ToSnapshotDto(DirectorExecutionEntity entity) =>
        new()
        {
            ExecutionId = entity.Id,
            ProjectId = entity.ProjectId,
            PatchId = entity.PatchId,
            RetryOfExecutionId = entity.RetryOfExecutionId,
            AttemptNumber = entity.AttemptNumber,
            MaxRetryAttempts = entity.MaxRetryAttempts,
            RetryBackoffBaseMs = entity.RetryBackoffBaseMs,
            Status = ((DirectorExecutionModel.ExecutionStatus)entity.Status).ToString().ToLowerInvariant(),
            Progress = entity.Progress,
            ErrorSummary = entity.ErrorSummary,
            SubmittedByUserId = entity.SubmittedByUserId,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            Nodes = entity.Nodes.OrderBy(node => node.SortOrder).Select(ToNodeDto).ToArray(),
            Artifacts = entity.Artifacts.Select(ToArtifactDto).ToArray(),
            Leases = entity.Leases
                .OrderByDescending(lease => lease.AttemptNumber)
                .ThenByDescending(lease => lease.CreatedAt)
                .Select(ToLeaseDto)
                .ToArray()
        };

    private static DirectorExecutionNodeDto ToNodeDto(DirectorExecutionNodeEntity entity) =>
        new()
        {
            ExecutionNodeId = entity.Id,
            OperationType = entity.OperationType,
            OperationVersion = entity.OperationVersion,
            PluginKey = entity.PluginKey,
            WorkerCapability = entity.WorkerCapability,
            Status = ((DirectorExecutionNodeModel.NodeStatus)entity.Status).ToString().ToLowerInvariant(),
            InstructionJson = entity.InstructionJson,
            ErrorMessage = entity.ErrorMessage,
            Progress = entity.Progress,
            RetryCount = entity.RetryCount,
            DependsOn = entity.Dependencies.Select(dependsOn => dependsOn.DependsOnNodeId).ToArray(),
            Metadata = string.IsNullOrWhiteSpace(entity.MetadataJson)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(entity.MetadataJson) ?? new Dictionary<string, string>(),
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };

    private static DirectorArtifactDto ToArtifactDto(DirectorArtifactEntity entity) =>
        new()
        {
            ArtifactId = entity.Id,
            ExecutionNodeId = entity.ExecutionNodeId,
            Name = entity.Name,
            Kind = entity.Kind,
            StorageKey = entity.StorageKey,
            MetadataJson = entity.MetadataJson,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };

    private static DirectorExecutionNodeLeaseDto ToLeaseDto(DirectorExecutionNodeLeaseEntity entity) =>
        new()
        {
            LeaseId = entity.Id,
            ExecutionNodeId = entity.ExecutionNodeId,
            AttemptNumber = entity.AttemptNumber,
            WorkerCapability = entity.WorkerCapability,
            QueueName = entity.QueueName,
            Status = entity.Status,
            WorkerId = entity.WorkerId,
            WorkerName = entity.WorkerName,
            LeaseExpiresAt = entity.LeaseExpiresAt,
            ClaimedAt = entity.ClaimedAt,
            LastProgressAt = entity.LastProgressAt,
            CompletedAt = entity.CompletedAt,
            ErrorSummary = entity.ErrorSummary,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };

    private static DirectorExecutionActivityDto ToActivityDto(DirectorExecutionActivityEntity entity) =>
        new()
        {
            ActivityId = entity.Id,
            ExecutionId = entity.ExecutionId,
            ExecutionNodeId = entity.ExecutionNodeId,
            LeaseId = entity.LeaseId,
            ActivityType = entity.ActivityType,
            Summary = entity.Summary,
            DetailsJson = entity.DetailsJson,
            OccurredAt = entity.OccurredAt,
            CreatedAt = entity.CreatedAt
        };
}
