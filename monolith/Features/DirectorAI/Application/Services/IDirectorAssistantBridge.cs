using FluentResults;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.Services;

public sealed record DirectorAssistantBridgeContext(
    Guid ProjectId,
    Guid? ChatId,
    string Prompt);

public interface IDirectorAssistantBridge
{
    Task<Result> RecordAsync(
        DirectorAssistantBridgeContext context,
        DirectorAssistantResponseDto response,
        CancellationToken ct);
}
