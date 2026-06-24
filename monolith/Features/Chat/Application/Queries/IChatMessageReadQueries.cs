using LooselyCoupledMonolith.Common.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;

namespace LooselyCoupledMonolith.Features.Chat.Application.Queries;

public interface IChatMessageReadQueries
{
    Task<CursorPageResult<ChatMessageDto>> GetCursorPageAsync(
        ChatMessageListQuery query,
        CancellationToken ct);

    Task<ChatMessageDto?> GetByIdAsync(
        Guid chatId,
        Guid messageId,
        CancellationToken ct);
}
