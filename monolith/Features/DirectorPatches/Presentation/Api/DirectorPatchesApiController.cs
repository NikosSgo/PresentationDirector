using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorPatches.Application;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Contracts;
using LooselyCoupledMonolith.Features.DirectorPatches.Presentation.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Presentation.Api;

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/patches")]
public sealed class DirectorPatchesApiController(
    ICurrentUser currentUser,
    IHandler<CreatePatchCommand, Result<Guid>> createPatch,
    IHandler<ListPatchesQuery, Result<IReadOnlyCollection<DirectorPatchDto>>> listPatches,
    IHandler<GetPatchSnapshotQuery, Result<DirectorPatchSnapshotDto>> getPatchSnapshot,
    IHandler<AddPatchOperationCommand, Result> addOperation,
    IHandler<RemovePatchOperationCommand, Result> removeOperation,
    IHandler<ValidatePatchCommand, Result<DirectorPatchSnapshotDto>> validatePatch,
    IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>> submitPatch
) : ControllerBase
{
    // app-admin (incl. the orchestrator service account) bypasses the per-owner scope so it can
    // build patches on any project; null userId means "no owner filter" in the handlers.
    private Guid? ScopeUserId => currentUser.IsInRole("app-admin") ? null : currentUser.UserId;

    [HttpPost("")]
    public async Task<ActionResult<CreatePatchResponse>> Create(Guid projectId, [FromBody] CreatePatchApiRequest request, CancellationToken ct)
    {
        var result = await createPatch.Handle(new CreatePatchCommand
        {
            ProjectId = projectId,
            UserId = ScopeUserId
        }, ct);

        return result.ToCreated(this, projectId);
    }

    [HttpGet("")]
    public async Task<ActionResult<IReadOnlyCollection<DirectorPatchSnapshot>>> List(Guid projectId, CancellationToken ct)
    {
        var result = await listPatches.Handle(new ListPatchesQuery
        {
            ProjectId = projectId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(patches => (IReadOnlyCollection<DirectorPatchSnapshot>)patches.Select(patch => patch.ToContract()).ToArray());
    }

    [HttpGet("{patchId:guid}")]
    public async Task<ActionResult<DirectorPatchSnapshot>> Get(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var result = await getPatchSnapshot.Handle(new GetPatchSnapshotQuery
        {
            ProjectId = projectId,
            PatchId = patchId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPost("{patchId:guid}/operations")]
    public async Task<IActionResult> AddOperation(
        Guid projectId,
        Guid patchId,
        [FromBody] AddPatchOperationApiRequest request,
        CancellationToken ct)
    {
        var result = await addOperation.Handle(new AddPatchOperationCommand
        {
            ProjectId = projectId,
            PatchId = patchId,
            OperationType = request.OperationType,
            OperationVersion = request.OperationVersion,
            PluginKey = request.PluginKey,
            PayloadJson = request.PayloadJson,
            Outputs = request.Outputs,
            UserId = ScopeUserId
        }, ct);

        return result.ToNoContent(this);
    }

    [HttpDelete("{patchId:guid}/operations/last")]
    public async Task<IActionResult> RemoveLastOperation(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var result = await removeOperation.Handle(new RemovePatchOperationCommand
        {
            ProjectId = projectId,
            PatchId = patchId,
            UserId = ScopeUserId
        }, ct);

        return result.ToNoContent(this);
    }

    [HttpDelete("{patchId:guid}/operations/{patchOperationId:guid}")]
    public async Task<IActionResult> RemoveOperation(Guid projectId, Guid patchId, Guid patchOperationId, CancellationToken ct)
    {
        var result = await removeOperation.Handle(new RemovePatchOperationCommand
        {
            ProjectId = projectId,
            PatchId = patchId,
            PatchOperationId = patchOperationId,
            UserId = ScopeUserId
        }, ct);

        return result.ToNoContent(this);
    }

    [HttpPost("{patchId:guid}:validate")]
    public async Task<ActionResult<DirectorPatchSnapshot>> Validate(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var result = await validatePatch.Handle(new ValidatePatchCommand
        {
            ProjectId = projectId,
            PatchId = patchId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }

    [HttpPost("{patchId:guid}:submit")]
    public async Task<ActionResult<DirectorPatchSnapshot>> Submit(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var result = await submitPatch.Handle(new SubmitPatchCommand
        {
            ProjectId = projectId,
            PatchId = patchId,
            UserId = ScopeUserId
        }, ct);

        return result.ToOk(this).Convert(snapshot => snapshot.ToContract());
    }
}
