using System.Text.Json;
using FluentResults;
using Microsoft.EntityFrameworkCore;
using LooselyCoupledMonolith.Common.Application;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Persistence.Repositories;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.UseCases;
using LooselyCoupledMonolith.Common.Infrastructure.Redis;
using LooselyCoupledMonolith.Features.DirectorFile.Storage;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;

public sealed class CreateExecutionCommand
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class CreateExecutionHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchReadQueries patchReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IDirectorExecutionRepository executionRepository,
    IDirectorExecutionPlanBuilder planBuilder,
    IDirectorExecutionUnitOfWork unitOfWork,
    IDirectorExecutionActivityStore activityStore,
    DirectorRegistryDbContext registryDbContext
) : IHandler<CreateExecutionCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreateExecutionCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patch = await patchReadQueries.GetSnapshotAsync(command.ProjectId, command.PatchId, ct);
        if (patch is null)
        {
            return Result.Fail("Patch not found");
        }

        if (!string.Equals(patch.Status, "submitted", StringComparison.OrdinalIgnoreCase))
        {
            return Result.Fail("Patch is not submitted");
        }

        var existing = await executionReadQueries.GetByPatchAsync(command.ProjectId, command.PatchId, ct);
        if (existing is not null)
        {
            return Result.Ok(existing.ExecutionId);
        }

        var execution = DirectorExecutionModel.CreatePendingPlanning(command.ProjectId, command.PatchId);

        try
        {
            var nodes = await planBuilder.Build(execution.Id, patch);
            var links = nodes
                .SelectMany(node => node.DependsOn.Select(dependsOnId => DirectorExecutionLinkModel.Create(dependsOnId, node.Id)))
                .ToArray();

            execution.ApplyPlan(nodes, links);
        }
        catch (Exception ex)
        {
            return Result.Fail(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.AddAsync(execution, ct);
        await scope.CommitAsync(ct);
        await activityStore.AppendAsync(
            execution.Id,
            "execution.created",
            $"Created execution for patch {execution.PatchId}.",
            null,
            null,
            new
            {
                execution.ProjectId,
                execution.PatchId,
                execution.AttemptNumber
            },
            ct);
        await activityStore.AppendAsync(
            execution.Id,
            "execution.planned",
            $"Execution plan applied with {execution.Nodes.Count} nodes.",
            null,
            null,
            new
            {
                nodeCount = execution.Nodes.Count,
                execution.AttemptNumber
            },
            ct);

        return Result.Ok(execution.Id);
    }
}

public sealed class GetExecutionQuery
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetExecutionHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries
) : IHandler<GetExecutionQuery, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(GetExecutionQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var execution = await executionReadQueries.GetByIdAsync(query.ProjectId, query.ExecutionId, ct);
        return execution is null ? Result.Fail("Execution not found") : Result.Ok(execution);
    }
}

public sealed class ListExecutionsQuery
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ListExecutionsHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries
) : IHandler<ListExecutionsQuery, Result<IReadOnlyCollection<DirectorExecutionDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorExecutionDto>>> Handle(ListExecutionsQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var executions = await executionReadQueries.ListByProjectAsync(query.ProjectId, ct);
        return Result.Ok(executions);
    }
}

public sealed class GetReadyExecutionNodesQuery
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetReadyExecutionNodesHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries
) : IHandler<GetReadyExecutionNodesQuery, Result<IReadOnlyCollection<DirectorExecutionNodeDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorExecutionNodeDto>>> Handle(GetReadyExecutionNodesQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var readyNodes = await executionReadQueries.GetReadyNodesAsync(query.ProjectId, query.ExecutionId, ct);
        return Result.Ok(readyNodes);
    }
}

public sealed class GetExecutionSnapshotQuery
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetExecutionSnapshotHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries
) : IHandler<GetExecutionSnapshotQuery, Result<DirectorExecutionSnapshotDto>>
{
    public async Task<Result<DirectorExecutionSnapshotDto>> Handle(GetExecutionSnapshotQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var execution = await executionReadQueries.GetSnapshotAsync(query.ProjectId, query.ExecutionId, ct);
        return execution is null ? Result.Fail("Execution not found") : Result.Ok(execution);
    }
}

public sealed class ListExecutionWorkersQuery
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ListExecutionWorkersHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorWorkerInstanceRegistry workerRegistry
) : IHandler<ListExecutionWorkersQuery, Result<IReadOnlyCollection<DirectorWorkerSnapshotDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorWorkerSnapshotDto>>> Handle(ListExecutionWorkersQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var workers = await workerRegistry.ListAliveWorkersAsync(ct);
        return Result.Ok<IReadOnlyCollection<DirectorWorkerSnapshotDto>>(workers.Select(ToDto).ToArray());
    }

    private static DirectorWorkerSnapshotDto ToDto(DirectorWorkerInstanceRecord record) =>
        new()
        {
            WorkerId = record.WorkerId,
            WorkerName = record.WorkerName,
            WorkerKind = record.WorkerKind,
            WorkerVersion = record.WorkerVersion,
            Status = record.Status,
            LastSeenAt = record.LastSeenAt,
            CurrentTaskCount = record.CurrentTaskCount,
            Capabilities = record.Capabilities,
            Metadata = record.Metadata,
            CreatedAt = record.RegisteredAt,
            UpdatedAt = record.LastSeenAt
        };
}

public sealed class ListExecutionActivityQuery
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ListExecutionActivityHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries
) : IHandler<ListExecutionActivityQuery, Result<IReadOnlyCollection<DirectorExecutionActivityDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorExecutionActivityDto>>> Handle(ListExecutionActivityQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var activity = await executionReadQueries.ListActivityAsync(query.ProjectId, query.ExecutionId, ct);
        return Result.Ok(activity);
    }
}

public sealed class ApplyExecutionPlanCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public IReadOnlyCollection<ExecutionPlanNodeInputModel> Nodes { get; init; } = [];
    public Guid? UserId { get; init; }
}

public sealed class ExecutionPlanNodeInputModel
{
    public Guid? ExecutionNodeId { get; init; }
    public required string OperationType { get; init; }
    public int OperationVersion { get; init; } = 1;
    public string? PluginKey { get; init; }
    public required string WorkerCapability { get; init; }
    public required string InstructionJson { get; init; }
    public IReadOnlyCollection<Guid> DependsOn { get; init; } = [];
    public IReadOnlyDictionary<string, string>? Metadata { get; init; }
}

public sealed class ApplyExecutionPlanHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionRepository executionRepository,
    DirectorRegistryDbContext registryDbContext,
    IDirectorExecutionUnitOfWork unitOfWork,
    IDirectorExecutionActivityStore activityStore
) : IHandler<ApplyExecutionPlanCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(ApplyExecutionPlanCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        var execution = await executionRepository.GetByIdAsync(command.ExecutionId, ct);
        if (execution is null || execution.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        try
        {
            var nodes = command.Nodes.Select((node, index) =>
            {
                if (registryDbContext.OperationDefinitions.FirstOrDefault(op => 
                    op.OperationType == node.OperationType && 
                    op.Version == node.OperationVersion && 
                    (node.PluginKey == null ? op.PluginKey == null : op.PluginKey == node.PluginKey)) is null)
                {
                    throw new InvalidOperationException($"Operation '{node.OperationType}' is not registered");
                }

                return DirectorExecutionNodeModel.Create(
                    execution.Id,
                    index + 1,
                    node.OperationType,
                    node.OperationVersion,
                    node.PluginKey,
                    node.WorkerCapability,
                    node.InstructionJson,
                    node.DependsOn,
                    node.Metadata,
                    node.ExecutionNodeId);
            }).ToArray();

            var links = nodes
                .SelectMany(node => node.DependsOn.Select(dependsOnId => DirectorExecutionLinkModel.Create(dependsOnId, node.Id)))
                .ToArray();

            execution.ApplyPlan(nodes, links);
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorExecutionDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);
        await activityStore.AppendAsync(
            execution.Id,
            "execution.planned",
            $"Execution plan updated with {execution.Nodes.Count} nodes.",
            null,
            null,
            new
            {
                nodeCount = execution.Nodes.Count,
                execution.AttemptNumber
            },
            ct);

        return Result.Ok(execution.ToDto());
    }
}

public sealed class UpdateExecutionNodeStateCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid ExecutionNodeId { get; init; }
    public required string Status { get; init; }
    public string? ErrorMessage { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class UpdateExecutionNodeStateHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionRepository executionRepository,
    IDirectorExecutionUnitOfWork unitOfWork
) : IHandler<UpdateExecutionNodeStateCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(UpdateExecutionNodeStateCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        var execution = await executionRepository.GetByIdAsync(command.ExecutionId, ct);
        if (execution is null || execution.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        try
        {
            var node = execution.Nodes.FirstOrDefault(item => item.Id == command.ExecutionNodeId);
            if (node is null)
            {
                return Result.Fail<DirectorExecutionDto>("Execution node not found");
            }

            if (string.Equals(command.Status, "running", StringComparison.OrdinalIgnoreCase))
            {
                execution.StartNode(node.Id);
            }
            else if (string.Equals(command.Status, "succeeded", StringComparison.OrdinalIgnoreCase))
            {
                execution.CompleteNode(node.Id);
            }
            else if (string.Equals(command.Status, "failed", StringComparison.OrdinalIgnoreCase))
            {
                execution.FailNode(node.Id, command.ErrorMessage);
            }
            else if (string.Equals(command.Status, "canceled", StringComparison.OrdinalIgnoreCase))
            {
                execution.Cancel();
            }
            else
            {
                return Result.Fail<DirectorExecutionDto>("Unsupported node status");
            }
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorExecutionDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(execution.ToDto());
    }
}

public sealed class UpdateExecutionNodeProgressCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid ExecutionNodeId { get; init; }
    public double Progress { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class UpdateExecutionNodeProgressHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionRepository executionRepository,
    IDirectorExecutionUnitOfWork unitOfWork
) : IHandler<UpdateExecutionNodeProgressCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(UpdateExecutionNodeProgressCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        var execution = await executionRepository.GetByIdAsync(command.ExecutionId, ct);
        if (execution is null || execution.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        try
        {
            execution.ReportNodeProgress(command.ExecutionNodeId, command.Progress);
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorExecutionDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(execution.ToDto());
    }
}

public sealed class CancelExecutionCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class CancelExecutionHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionRepository executionRepository,
    IDirectorWorkerRuntimeStore workerRuntimeStore,
    IDirectorExecutionUnitOfWork unitOfWork,
    IDirectorExecutionActivityStore activityStore,
    StackExchange.Redis.IDatabase redis
) : IHandler<CancelExecutionCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(CancelExecutionCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        var execution = await executionRepository.GetByIdAsync(command.ExecutionId, ct);
        if (execution is null || execution.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        try
        {
            execution.Cancel();
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorExecutionDto>(ex.Message);
        }

        // Signal running workers to cancel via Redis keys.
        var activeLeases = await workerRuntimeStore.GetActiveLeasesForExecutionAsync(execution.Id, ct);
        foreach (var lease in activeLeases)
        {
            var cancelKey = $"worker:cancel:{lease.LeaseId:N}";
            await redis.StringSetAsync(cancelKey, "user-requested", TimeSpan.FromHours(2));
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);
        await activityStore.AppendAsync(
            execution.Id,
            "execution.canceled",
            $"Execution was canceled. Signaled {activeLeases.Count} active worker(s).",
            null,
            null,
            new
            {
                execution.AttemptNumber,
                signaledLeases = activeLeases.Select(l => l.LeaseId).ToArray()
            },
            ct);

        return Result.Ok(execution.ToDto());
    }
}

public sealed class RetryExecutionCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RetryExecutionHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionRepository executionRepository,
    IDirectorExecutionUnitOfWork unitOfWork,
    IDirectorExecutionActivityStore activityStore
) : IHandler<RetryExecutionCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(RetryExecutionCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        var execution = await executionRepository.GetByIdAsync(command.ExecutionId, ct);
        if (execution is null || execution.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        try
        {
            execution.RetryFailedNodes();
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorExecutionDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);
        await activityStore.AppendAsync(
            execution.Id,
            "execution.retry-requested",
            "Retry requested for failed execution nodes.",
            null,
            null,
            new
            {
                execution.AttemptNumber
            },
            ct);

        return Result.Ok(execution.ToDto());
    }
}

public sealed class RunReadyExecutionNodesCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RunReadyExecutionNodesHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionDispatcher dispatcher
) : IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(RunReadyExecutionNodesCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        return await dispatcher.DispatchReadyAsync(command.ProjectId, command.ExecutionId, ct);
    }
}

public sealed class ListExecutionArtifactLinksQuery
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ListExecutionArtifactLinksHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IDirectorAssetStorage assetStorage
) : IHandler<ListExecutionArtifactLinksQuery, Result<IReadOnlyCollection<ExecutionArtifactLinkDto>>>
{
    public async Task<Result<IReadOnlyCollection<ExecutionArtifactLinkDto>>> Handle(
        ListExecutionArtifactLinksQuery query,
        CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail<IReadOnlyCollection<ExecutionArtifactLinkDto>>("Project not found");
        }

        var execution = await executionReadQueries.GetSnapshotAsync(query.ProjectId, query.ExecutionId, ct);
        if (execution is null)
        {
            return Result.Fail<IReadOnlyCollection<ExecutionArtifactLinkDto>>("Execution not found");
        }

        var results = new List<ExecutionArtifactLinkDto>(execution.Artifacts.Count);
        foreach (var artifact in execution.Artifacts)
        {
            string? downloadUrl = null;
            if (!string.IsNullOrWhiteSpace(artifact.StorageKey))
            {
                // Short expiry for download URLs — client can refresh if needed
                downloadUrl = await assetStorage.GetPresignedDownloadUrlAsync(
                    artifact.StorageKey, TimeSpan.FromHours(1), ct);
            }

            results.Add(new ExecutionArtifactLinkDto
            {
                ArtifactId = artifact.ArtifactId,
                ExecutionNodeId = artifact.ExecutionNodeId,
                Name = artifact.Name,
                Kind = artifact.Kind,
                StorageKey = artifact.StorageKey,
                DownloadUrl = downloadUrl,
                MetadataJson = artifact.MetadataJson,
                CreatedAt = artifact.CreatedAt
            });
        }

        return Result.Ok((IReadOnlyCollection<ExecutionArtifactLinkDto>)results);
    }
}

public sealed class DownloadExecutionArtifactQuery
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid ArtifactId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class DownloadExecutionArtifactHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IDirectorAssetStorage assetStorage
) : IHandler<DownloadExecutionArtifactQuery, Result<DirectorArtifactDownloadResult>>
{
    public async Task<Result<DirectorArtifactDownloadResult>> Handle(DownloadExecutionArtifactQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail<DirectorArtifactDownloadResult>("Project not found");
        }

        var execution = await executionReadQueries.GetSnapshotAsync(query.ProjectId, query.ExecutionId, ct);
        if (execution is null)
        {
            return Result.Fail<DirectorArtifactDownloadResult>("Execution not found");
        }

        var artifact = execution.Artifacts.FirstOrDefault(item => item.ArtifactId == query.ArtifactId);
        if (artifact is null)
        {
            return Result.Fail<DirectorArtifactDownloadResult>("Artifact not found");
        }

        if (string.IsNullOrWhiteSpace(artifact.StorageKey))
        {
            return Result.Fail<DirectorArtifactDownloadResult>("Artifact has no stored file");
        }

        Stream content;
        try
        {
            content = await assetStorage.OpenReadAsync(artifact.StorageKey, ct);
        }
        catch (FileNotFoundException)
        {
            return Result.Fail<DirectorArtifactDownloadResult>("Artifact file not found");
        }
        catch (DirectoryNotFoundException)
        {
            return Result.Fail<DirectorArtifactDownloadResult>("Artifact file not found");
        }

        return Result.Ok(new DirectorArtifactDownloadResult
        {
            Content = content,
            ContentType = DirectorArtifactMetadata.ReadContentType(artifact.MetadataJson),
            FileName = artifact.Name
        });
    }
}

public sealed class PromoteExecutionArtifactCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid ArtifactId { get; init; }
}

public sealed class RegisterExecutionArtifactCommand
{
    public Guid ProjectId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid ExecutionNodeId { get; init; }
    public required string Name { get; init; }
    public required string Kind { get; init; }
    public string? StorageKey { get; init; }
    public string? MetadataJson { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RegisterExecutionArtifactHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionRepository executionRepository,
    IDirectorExecutionUnitOfWork unitOfWork
) : IHandler<RegisterExecutionArtifactCommand, Result<DirectorExecutionDto>>
{
    public async Task<Result<DirectorExecutionDto>> Handle(RegisterExecutionArtifactCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorExecutionDto>("Project not found");
        }

        var execution = await executionRepository.GetByIdAsync(command.ExecutionId, ct);
        if (execution is null || execution.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorExecutionDto>("Execution not found");
        }

        try
        {
            if (!execution.Nodes.Any(node => node.Id == command.ExecutionNodeId))
            {
                return Result.Fail<DirectorExecutionDto>("Execution node not found");
            }

            execution.RegisterArtifact(DirectorArtifactModel.Create(
                execution.Id,
                command.Name,
                command.Kind,
                command.ExecutionNodeId,
                command.StorageKey,
                command.MetadataJson));
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorExecutionDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await executionRepository.UpdateAsync(execution, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(execution.ToDto());
    }
}

public sealed class PromoteExecutionArtifactHandler(
    IDirectorExecutionReadQueries executionReadQueries,
    IHandler<RegisterGeneratedAssetCommand, Result<Guid>> registerGeneratedAsset
) : IHandler<PromoteExecutionArtifactCommand, Result<PromoteExecutionArtifactResult>>
{
    public async Task<Result<PromoteExecutionArtifactResult>> Handle(PromoteExecutionArtifactCommand command, CancellationToken ct)
    {
        var execution = await executionReadQueries.GetSnapshotAsync(command.ProjectId, command.ExecutionId, ct);
        if (execution is null)
        {
            return Result.Fail<PromoteExecutionArtifactResult>("Execution not found");
        }

        var artifact = execution.Artifacts.FirstOrDefault(item => item.ArtifactId == command.ArtifactId);
        if (artifact is null)
        {
            return Result.Fail<PromoteExecutionArtifactResult>("Artifact not found");
        }

        if (string.IsNullOrWhiteSpace(artifact.StorageKey))
        {
            return Result.Fail<PromoteExecutionArtifactResult>("Artifact has no stored file");
        }

        var metadataJson = JsonSerializer.Serialize(new
        {
            generated = true,
            source = "director-execution-artifact",
            executionId = execution.ExecutionId,
            executionNodeId = artifact.ExecutionNodeId,
            artifactId = artifact.ArtifactId,
            artifactKind = artifact.Kind,
            artifactMetadataJson = artifact.MetadataJson
        });

        var result = await registerGeneratedAsset.Handle(new RegisterGeneratedAssetCommand
        {
            ProjectId = command.ProjectId,
            Name = Path.GetFileNameWithoutExtension(artifact.Name),
            OriginalFileName = artifact.Name,
            ContentType = DirectorArtifactMetadata.ReadContentType(artifact.MetadataJson),
            SourceStorageKey = artifact.StorageKey,
            MetadataJson = metadataJson,
            SkipCopy = artifact.StorageKey.StartsWith("projects/", StringComparison.Ordinal)
        }, ct);

        return result.IsFailed
            ? Result.Fail<PromoteExecutionArtifactResult>(result.Errors)
            : Result.Ok(new PromoteExecutionArtifactResult { AssetId = result.Value });
    }
}

internal static class DirectorArtifactMetadata
{
    public static string ReadContentType(string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return "application/octet-stream";
        }

        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            return document.RootElement.TryGetProperty("contentType", out var contentType) &&
                contentType.ValueKind == JsonValueKind.String &&
                !string.IsNullOrWhiteSpace(contentType.GetString())
                ? contentType.GetString()!
                : "application/octet-stream";
        }
        catch (JsonException)
        {
            return "application/octet-stream";
        }
    }
}

public interface IDirectorExecutionPlanBuilder
{
    Task<IReadOnlyCollection<DirectorExecutionNodeModel>> Build(Guid executionId, DirectorPatchDto patch);
}

public sealed class DirectorExecutionPlanBuilder(
    DirectorRegistryDbContext registryDbContext,
    DirectorChunkedRenderPlanner chunkedRenderPlanner
) : IDirectorExecutionPlanBuilder
{
    private enum OperationClass
    {
        ReadOnlyAnalysis,
        TimelineMutating,
        OutputOperation,
        Unknown
    }

    private static OperationClass ClassifyFromIntent(string? operationIntent) => operationIntent switch
    {
        "read-only-analysis" => OperationClass.ReadOnlyAnalysis,
        "timeline-mutating" => OperationClass.TimelineMutating,
        "output-operation" => OperationClass.OutputOperation,
        _ => OperationClass.Unknown
    };

    public async Task<IReadOnlyCollection<DirectorExecutionNodeModel>> Build(
        Guid executionId,
        DirectorPatchDto patch)
    {
        if (patch.Operations.Count == 0)
        {
            throw new InvalidOperationException("Patch has no operations to plan.");
        }

        var definitions = await registryDbContext.OperationDefinitions
            .ToListAsync();

        var defLookup = definitions
            .GroupBy(d => (d.OperationType, d.Version, PluginKey: d.PluginKey ?? string.Empty))
            .ToDictionary(g => g.Key, g => g.First());

        var sorted = patch.Operations
            .OrderBy(op => op.SortOrder)
            .ToList();

        var nodes = new List<DirectorExecutionNodeModel>();

        var allPriorNodeIds = new List<Guid>();
        var hasTimelineMutating = false;

        foreach (var operation in sorted)
        {
            var lookupKey = (
                operation.OperationType,
                operation.OperationVersion,
                PluginKey: operation.PluginKey ?? string.Empty);

            if (!defLookup.TryGetValue(lookupKey, out var definition))
            {
                throw new InvalidOperationException(
                    $"Operation '{operation.OperationType}' v{operation.OperationVersion} " +
                    $"is not registered.");
            }

            var opClass = ClassifyFromIntent(definition.OperationIntent);

            // Timeline-mutating (bookkeeping) operations are pure state — they need no worker.
            // The render node re-derives the entire timeline from the patch, so we DON'T create
            // an execution node per keyframe/clip/text. This removes the dominant execution-graph
            // overhead (each node was a queue + DB + lease + presigned-URL round-trip, ~7s on a
            // busy host; a single reel had ~225 such nodes). The operations stay in the patch and
            // are applied at render time; see BrokerDirectorExecutionDispatcher render path.
            if (opClass == OperationClass.TimelineMutating)
            {
                hasTimelineMutating = true;
                continue;
            }

            var nodeId = Guid.NewGuid();

            IReadOnlyCollection<Guid> dependsOn = opClass switch
            {
                OperationClass.ReadOnlyAnalysis => [],
                OperationClass.OutputOperation =>
                    allPriorNodeIds.Count > 0 ? [.. allPriorNodeIds] : [],
                OperationClass.Unknown =>
                    allPriorNodeIds.Count > 0 ? [.. allPriorNodeIds] : [],
                _ => []
            };

            var metadata = new Dictionary<string, string>
            {
                ["patchOperationId"] = operation.PatchOperationId.ToString(),
                ["sortOrder"] = operation.SortOrder.ToString(),
                ["opClass"] = opClass.ToString(),
                ["planner"] = "dag-aware"
            };

            var instructionJson = JsonSerializer.Serialize(new
            {
                patchId = patch.PatchId,
                patchOperationId = operation.PatchOperationId,
                operation = operation.OperationType,
                payload = JsonSerializer.Deserialize<JsonElement>(operation.PayloadJson)
            });

            nodes.Add(DirectorExecutionNodeModel.Create(
                executionId,
                operation.SortOrder,
                operation.OperationType,
                operation.OperationVersion,
                operation.PluginKey,
                definition.WorkerCapability,
                instructionJson,
                dependsOn,
                metadata,
                nodeId));

            allPriorNodeIds.Add(nodeId);
        }

        // An execution must produce a visible result. Edit patches contain only
        // timeline-mutating (bookkeeping) operations — without an output operation the plan
        // would complete instantly with zero artifacts. Append a render-preview node that
        // depends on every prior node so the assembled timeline gets rendered.
        // Exception: plugin-only patches (generate-motion-graphic, etc.) produce their own
        // artifacts and do not need a timeline render — skip auto-append when there are no
        // timeline-mutating operations.
        var hasOutputOperation = nodes.Any(n =>
            n.OperationType is "render-preview" or "export-video");
        if (!hasOutputOperation && hasTimelineMutating &&
            defLookup.TryGetValue(("render-preview", 1, string.Empty), out var renderDefinition))
        {
            var renderNodeId = Guid.NewGuid();
            var renderSortOrder = nodes.Count > 0 ? nodes.Max(n => n.SortOrder) + 1 : 0;
            nodes.Add(DirectorExecutionNodeModel.Create(
                executionId,
                renderSortOrder,
                "render-preview",
                1,
                null,
                renderDefinition.WorkerCapability,
                JsonSerializer.Serialize(new
                {
                    patchId = patch.PatchId,
                    operation = "render-preview",
                    payload = new { }
                }),
                allPriorNodeIds.ToArray(),
                new Dictionary<string, string>
                {
                    ["sortOrder"] = renderSortOrder.ToString(),
                    ["opClass"] = OperationClass.OutputOperation.ToString(),
                    ["planner"] = "dag-aware",
                    ["autoAppended"] = "true"
                },
                renderNodeId));
        }

        // Expand render-preview / export-video into chunked nodes where applicable.
        // Duration = 0 means unknown — planner falls back to original single node.
        var expandedNodes = new List<DirectorExecutionNodeModel>();
        var sortOrder = 0;
        foreach (var node in nodes)
        {
            var planned = chunkedRenderPlanner.PlanChunks(
                executionId, node, totalDurationSeconds: 0, sortOrder);
            expandedNodes.AddRange(planned);
            sortOrder += planned.Count;
        }

        return expandedNodes.AsReadOnly();
    }
}
