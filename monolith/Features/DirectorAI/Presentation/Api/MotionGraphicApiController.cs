using LooselyCoupledMonolith.Features.Auth.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Application.MotionGraphic;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Api;

public sealed record MotionGraphicGenerateRequest(
    string Prompt,
    double StartSeconds,
    double DurationSeconds = 5.0,
    int Width = 960,    // preview resolution — smaller = faster render
    int Height = 540,
    int Fps = 24);

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/ai/motion-graphic")]
public sealed class MotionGraphicApiController(
    MotionGraphicService motionGraphicService, ICurrentUser currentUser) : ControllerBase
{
    [HttpPost("")]
    public async Task<IActionResult> Generate(
        Guid projectId, [FromBody] MotionGraphicGenerateRequest request, CancellationToken ct)
    {
        var token = HttpContext.Request.Headers.Authorization.ToString().Replace("Bearer ", "");
        var result = await motionGraphicService.GenerateAsync(
            new MotionGraphicRequest(
                projectId, currentUser.UserId, token,
                request.Prompt, request.StartSeconds, request.DurationSeconds,
                request.Width, request.Height, request.Fps), ct);

        return result.IsSuccess
            ? Ok(result.Value)
            : BadRequest(new { errors = result.Errors.Select(e => e.Message) });
    }
}
