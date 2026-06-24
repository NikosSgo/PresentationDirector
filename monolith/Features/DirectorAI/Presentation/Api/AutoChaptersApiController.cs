using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Application.AutoChapters;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Api;

public sealed record AutoChaptersPlanRequest(Guid? AssetId);

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/ai/auto-chapters")]
public sealed class AutoChaptersApiController(
    AutoChaptersService chaptersService, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("")]
    public async Task<IActionResult> Generate(
        Guid projectId, [FromBody] AutoChaptersPlanRequest request, CancellationToken ct)
    {
        var token = HttpContext.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
        var result = await chaptersService.GenerateAsync(
            new AutoChaptersRequest(projectId, request.AssetId ?? Guid.Empty, currentUser.UserId, token), ct);
        return result.IsSuccess ? Ok(result.Value)
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }
}
