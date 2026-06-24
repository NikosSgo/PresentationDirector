using FluentResults;
using LooselyCoupledMonolith.Common.Application.Dto;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Common.Application.Query;
using LooselyCoupledMonolith.Features.Chat.Application.Dto;
using LooselyCoupledMonolith.Features.Chat.Application.Queries;
using LooselyCoupledMonolith.Features.Chat.Domain.Aggregates;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;


namespace LooselyCoupledMonolith.Features.Chat.Application.UseCases;

#region Read Access

public sealed class ChatReadAccessQuery
{
    public Guid UserRequestedById { get; init; }
    public Guid ChatId { get; init; }
}

public sealed class ChatReadAccessQueryHandler(
    IChatRepository chatRepository
) : IHandler<ChatReadAccessQuery, Result>
{
    public async Task<Result> Handle(ChatReadAccessQuery query, CancellationToken ct)
    {
        var chat = await chatRepository.GetByIdAsync(query.ChatId, ct);
        if (chat is null)
        {
            return Result.Fail("Чат не найден");
        }

        return chat.CanRead(query.UserRequestedById)
            ? Result.Ok()
            : Result.Fail("Чат недоступен");
    }
}

#endregion

#region Get Message By Id

public sealed class ChatMessageByIdQuery
{
    public Guid UserRequestedById { get; init; }
    public Guid ChatId { get; init; }
    public Guid MessageId { get; init; }
}

public sealed class ChatMessageByIdQueryHandler(
    IChatRepository chatRepository,
    IChatMessageReadQueries chatMessageReadQueries
) : IHandler<ChatMessageByIdQuery, Result<ChatMessageDto>>
{
    public async Task<Result<ChatMessageDto>> Handle(ChatMessageByIdQuery query, CancellationToken ct)
    {
        var chat = await chatRepository.GetByIdAsync(query.ChatId, ct);
        if (chat is null)
        {
            return Result.Fail("Чат не найден");
        }

        if (!chat.CanRead(query.UserRequestedById))
        {
            return Result.Fail("Нет доступа к чату");
        }

        var result = await chatMessageReadQueries.GetByIdAsync(query.ChatId, query.MessageId, ct);
        return result is null
            ? Result.Fail("Сообщение не найдено")
            : Result.Ok(result);
    }
}

#endregion

#region List Messages

public sealed class ChatMessageListQuery
{
    public Guid UserRequestedById { get; init; }
    public Guid ChatId { get; init; }
    public ChatMessageFilter Filter { get; init; } = new();
    public ChatMessageSort Sort { get; init; } = ChatMessageSort.NewestFirst;
    public CursorPageRequest Pagination { get; init; } = new();
}

public sealed class ChatMessageFilter
{
    public ChatActor? Sender { get; init; }
    public string? Text { get; init; }
    public DateRange? CreatedAt { get; init; }
    public bool IncludeDeleted { get; init; }
}

public enum ChatMessageSort
{
    NewestFirst = 0,
    OldestFirst = 1
}

public sealed class ChatMessageListCursorQueryHandler(
    IChatRepository chatRepository,
    IChatMessageReadQueries chatMessageReadQueries
) : IHandler<ChatMessageListQuery, Result<CursorPageResult<ChatMessageDto>>>
{
    public async Task<Result<CursorPageResult<ChatMessageDto>>> Handle(ChatMessageListQuery query, CancellationToken ct)
    {
        var chat = await chatRepository.GetByIdAsync(query.ChatId, ct);
        if (chat is null)
        {
            return Result.Fail("Чат не найден");
        }

        if (!chat.CanRead(query.UserRequestedById))
        {
            return Result.Fail("Чат недоступен");
        }

        var result = await chatMessageReadQueries.GetCursorPageAsync(query, ct);
        return Result.Ok(result);
    }
}

#endregion
