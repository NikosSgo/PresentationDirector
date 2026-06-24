using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Application.EditCommand;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Api;

public sealed record EditCommandParseRequest(string Command);
public sealed record EditCommandParseResponse(string Explanation, List<EditOperationDto> Operations, Guid PatchId);
public sealed record EditOperationDto(string OperationType, string PayloadJson);
public sealed record EditCommandApplyResponse(Guid PatchId);

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/ai/edit-command")]
public sealed class EditCommandApiController(
    EditCommandService editCommandService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("parse")]
    public async Task<IActionResult> Parse(
        Guid projectId,
        [FromBody] EditCommandParseRequest req,
        CancellationToken ct)
    {
        var result = await editCommandService.ParseAsync(
            new EditCommandRequest(projectId, req.Command, currentUser.UserId), ct);

        if (result.IsFailed)
            return BadRequest(new { errors = result.Errors.Select(e => e.Message) });

        var r = result.Value;
        return Ok(new EditCommandParseResponse(
            r.Explanation,
            r.Operations.Select(o => new EditOperationDto(o.OperationType, o.PayloadJson)).ToList(),
            r.PatchId));
    }

    [HttpPost("{patchId:guid}/apply")]
    public async Task<IActionResult> Apply(
        Guid projectId,
        Guid patchId,
        CancellationToken ct)
    {
        var result = await editCommandService.ApplyAsync(projectId, patchId, currentUser.UserId, ct);

        return result.IsSuccess
            ? Ok(new EditCommandApplyResponse(result.Value))
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }
}
