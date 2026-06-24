using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorAI.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorAI.Presentation.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Api;

[ApiController]
[Authorize]
[Route("api/director/projects/{projectId:guid}/assistant")]
public sealed class DirectorAssistantApiController(
    IHandler<AskDirectorAssistantQuery, Result<DirectorAssistantResponseDto>> askAssistant
) : ControllerBase
{
    [HttpPost("query")]
    public async Task<ActionResult<DirectorAssistantResponseDto>> Query(
        Guid projectId,
        [FromBody] DirectorAssistantQueryRequest request,
        CancellationToken ct)
    {
        var result = await askAssistant.Handle(new AskDirectorAssistantQuery
        {
            ProjectId = projectId,
            Prompt = request.Prompt,
            ChatId = request.ChatId
        }, ct);

        return result.IsSuccess
            ? Ok(result.Value)
            : BadRequest(new { Errors = result.Errors.Select(error => error.Message).ToArray() });
    }
}
