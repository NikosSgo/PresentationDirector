using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Application.AutoSubtitles;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Api;

public sealed record AutoSubtitlesPlanRequest(Guid? AssetId);

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/ai/auto-subtitles")]
public sealed class AutoSubtitlesApiController(
    AutoSubtitlesService subtitlesService,
    ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("")]
    public async Task<IActionResult> Generate(
        Guid projectId, [FromBody] AutoSubtitlesPlanRequest request, CancellationToken ct)
    {
        var token = HttpContext.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
        var result = await subtitlesService.GenerateAsync(
            new AutoSubtitlesRequest(projectId, request.AssetId ?? Guid.Empty, currentUser.UserId, token), ct);
        return result.IsSuccess ? Ok(result.Value)
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }

    [HttpPost("{patchId:guid}/apply")]
    public async Task<IActionResult> Apply(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var result = await subtitlesService.ApplyAsync(projectId, patchId, currentUser.UserId, ct);
        return result.IsSuccess ? Ok(new { executionId = result.Value })
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }
}
