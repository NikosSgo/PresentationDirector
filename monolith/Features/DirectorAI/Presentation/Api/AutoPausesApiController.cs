using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Application.AutoPauses;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Api;

public sealed record AutoPausesPlanRequest(Guid? AssetId, double Threshold = 0.5);

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/ai/auto-pauses")]
public sealed class AutoPausesApiController(
    AutoPausesService pausesService, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("")]
    public async Task<IActionResult> Generate(
        Guid projectId, [FromBody] AutoPausesPlanRequest request, CancellationToken ct)
    {
        var token = HttpContext.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
        var result = await pausesService.GenerateAsync(
            new AutoPausesRequest(projectId, request.AssetId ?? Guid.Empty, currentUser.UserId, request.Threshold, token), ct);
        return result.IsSuccess ? Ok(result.Value)
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }
}
