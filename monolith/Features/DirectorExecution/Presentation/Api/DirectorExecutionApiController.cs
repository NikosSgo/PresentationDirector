using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorExecution.Application;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorExecution.Contracts;
using LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Presentation.Api;

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/executions")]
public sealed class DirectorExecutionApiController(
    ICurrentUser currentUser,
    IHandler<CreateExecutionCommand, Result<Guid>> createExecution,
    IHandler<ApplyExecutionPlanCommand, Result<DirectorExecutionDto>> applyExecutionPlan,
    IHandler<ListExecutionsQuery, Result<IReadOnlyCollection<DirectorExecutionDto>>> listExecutions,
    IHandler<GetReadyExecutionNodesQuery, Result<IReadOnlyCollection<DirectorExecutionNodeDto>>> getReadyNodes,
    IHandler<GetExecutionSnapshotQuery, Result<DirectorExecutionSnapshotDto>> getExecutionSnapshot,
    IHandler<ListExecutionWorkersQuery, Result<IReadOnlyCollection<DirectorWorkerSnapshotDto>>> listWorkers,
    IHandler<ListExecutionActivityQuery, Result<IReadOnlyCollection<DirectorExecutionActivityDto>>> listActivity,
    IHandler<UpdateExecutionNodeStateCommand, Result<DirectorExecutionDto>> updateNodeState,
    IHandler<UpdateExecutionNodeProgressCommand, Result<DirectorExecutionDto>> updateNodeProgress,
    IHandler<CancelExecutionCommand, Result<DirectorExecutionDto>> cancelExecution,
    IHandler<RetryExecutionCommand, Result<DirectorExecutionDto>> retryExecution,
    IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>> runReadyExecutionNodes,
    IHandler<RegisterExecutionArtifactCommand, Result<DirectorExecutionDto>> registerArtifact,
    IHandler<DownloadExecutionArtifactQuery, Result<DirectorArtifactDownloadResult>> downloadArtifact,
    IHandler<PromoteExecutionArtifactCommand, Result<PromoteExecutionArtifactResult>> promoteArtifact,
    IHandler<ListExecutionArtifactLinksQuery, Result<IReadOnlyCollection<ExecutionArtifactLinkDto>>> listArtifactLinks
) : ControllerBase
{
    // app-admin (incl. the orchestrator service account) bypasses the per-owner scope; null userId
    // means "no owner filter" in the handlers, so it can drive executions on any project.
    private Guid? ScopeUserId => currentUser.IsInRole("app-admin") ? null : currentUser.UserId;

    [HttpPost("")]
    public async Task<ActionResult<CreateExecutionResponse>> Create(
        Guid projectId,
        [FromBody] CreateExecutionRequest request,
        CancellationToken ct)
    {
        var result = await createExecution.Handle(new CreateExecutionCommand
        {
            ProjectId = projectId,
            PatchId = request.PatchId,
            UserId = ScopeUserId
        }, ct);

        return result.ToCreated(this, projectId);
    }

    [HttpGet("")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorExecutionSnapshot>>> List(Guid projectId, CancellationToken ct)
    {
        var result = await listExecutions.Handle(new ListExecutionsQuery
        {
            ProjectId = projectId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(executions => (IReadOnlyCollection<DirectorExecutionSnapshot>)executions.Select(execution => execution.ToContract()).ToArray());
    }

    [HttpGet("{executionId:guid}")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> Get(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var result = await getExecutionSnapshot.Handle(new GetExecutionSnapshotQuery
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpGet("runtime/workers")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorWorkerSnapshot>>> ListWorkers(Guid projectId, CancellationToken ct)
    {
        var result = await listWorkers.Handle(new ListExecutionWorkersQuery
        {
            ProjectId = projectId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this)
            .Convert(workers => (IReadOnlyCollection<DirectorWorkerSnapshot>)workers.Select(worker => worker.ToContract()).ToArray());
    }

    [HttpGet("{executionId:guid}/activity")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorExecutionActivitySnapshot>>> ListActivity(
        Guid projectId,
        Guid executionId,
        CancellationToken ct)
    {
        var result = await listActivity.Handle(new ListExecutionActivityQuery
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this)
            .Convert(items => (IReadOnlyCollection<DirectorExecutionActivitySnapshot>)items.Select(item => item.ToContract()).ToArray());
    }

    [HttpGet("{executionId:guid}/nodes/ready")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorExecutionNodeSnapshot>>> ReadyNodes(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var result = await getReadyNodes.Handle(new GetReadyExecutionNodesQuery
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(nodes => (IReadOnlyCollection<DirectorExecutionNodeSnapshot>)nodes.Select(node => node.ToContract()).ToArray());
    }

    [HttpPost("{executionId:guid}/plan")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> ApplyPlan(
        Guid projectId,
        Guid executionId,
        [FromBody] ApplyExecutionPlanRequest request,
        CancellationToken ct)
    {
        var result = await applyExecutionPlan.Handle(new ApplyExecutionPlanCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            Nodes = request.Nodes.Select(node => new ExecutionPlanNodeInputModel
            {
                ExecutionNodeId = node.ExecutionNodeId,
                OperationType = node.OperationType,
                OperationVersion = node.OperationVersion,
                PluginKey = node.PluginKey,
                WorkerCapability = node.WorkerCapability,
                InstructionJson = node.InstructionJson,
                DependsOn = node.DependsOn,
                Metadata = node.Metadata
            }).ToArray(),
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPut("{executionId:guid}/nodes/{nodeId:guid}/state")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> UpdateNodeState(
        Guid projectId,
        Guid executionId,
        Guid nodeId,
        [FromBody] UpdateExecutionNodeStateRequest request,
        CancellationToken ct)
    {
        var result = await updateNodeState.Handle(new UpdateExecutionNodeStateCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            ExecutionNodeId = nodeId,
            Status = request.Status,
            ErrorMessage = request.ErrorMessage,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPut("{executionId:guid}/nodes/{nodeId:guid}/progress")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> UpdateNodeProgress(
        Guid projectId,
        Guid executionId,
        Guid nodeId,
        [FromBody] UpdateExecutionNodeProgressRequest request,
        CancellationToken ct)
    {
        var result = await updateNodeProgress.Handle(new UpdateExecutionNodeProgressCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            ExecutionNodeId = nodeId,
            Progress = request.Progress,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPost("{executionId:guid}:cancel")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> Cancel(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var result = await cancelExecution.Handle(new CancelExecutionCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPost("{executionId:guid}:retry")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> Retry(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var result = await retryExecution.Handle(new RetryExecutionCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPost("{executionId:guid}:run-ready")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> RunReady(Guid projectId, Guid executionId, CancellationToken ct)
    {
        var result = await runReadyExecutionNodes.Handle(new RunReadyExecutionNodesCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPost("{executionId:guid}/nodes/{nodeId:guid}/artifacts")]
    public async Task<ActionResult<DirectorExecutionSnapshot>> RegisterArtifact(
        Guid projectId,
        Guid executionId,
        Guid nodeId,
        [FromBody] RegisterExecutionArtifactRequest request,
        CancellationToken ct)
    {
        var result = await registerArtifact.Handle(new RegisterExecutionArtifactCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            ExecutionNodeId = nodeId,
            Name = request.Name,
            Kind = request.Kind,
            StorageKey = request.StorageKey,
            MetadataJson = request.MetadataJson,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpGet("{executionId:guid}/artifacts/{artifactId:guid}")]
    public async Task<IActionResult> DownloadArtifact(
        Guid projectId,
        Guid executionId,
        Guid artifactId,
        CancellationToken ct)
    {
        var result = await downloadArtifact.Handle(new DownloadExecutionArtifactQuery
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            ArtifactId = artifactId,
            UserId = ScopeUserId
        }, ct);

        if (result.IsFailed)
        {
            var errors = result.Errors.Select(error => error.Message).ToArray();
            return errors.Contains("Artifact file not found", StringComparer.OrdinalIgnoreCase)
                ? NotFound(new { Errors = errors })
                : BadRequest(new { Errors = errors });
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet("{executionId:guid}/artifacts/links")]
    public async Task<ActionResult<IReadOnlyCollection<ExecutionArtifactLinkDto>>> GetArtifactLinks(
        Guid projectId,
        Guid executionId,
        CancellationToken ct)
    {
        var result = await listArtifactLinks.Handle(new ListExecutionArtifactLinksQuery
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(links => links);
    }

    [HttpPost("{executionId:guid}/artifacts/{artifactId:guid}:promote")]
    public async Task<ActionResult<PromoteExecutionArtifactResult>> PromoteArtifact(
        Guid projectId,
        Guid executionId,
        Guid artifactId,
        CancellationToken ct)
    {
        var result = await promoteArtifact.Handle(new PromoteExecutionArtifactCommand
        {
            ProjectId = projectId,
            ExecutionId = executionId,
            ArtifactId = artifactId
        }, ct);

        return result.IsSuccess
            ? Created($"/api/director/projects/{projectId}/assets/{result.Value.AssetId}", result.Value)
            : BadRequest(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
    }
}
