using LooselyCoupledMonolith.Common.Application.Query;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;

namespace LooselyCoupledMonolith.Features.Chat.Presentation.Dto;

public sealed class ChatMessageListRequest
{
    public string? Cursor { get; set; }
    public int Limit { get; set; } = CursorPageRequest.DefaultLimit;
    public string? SenderType { get; set; }
    public string? SenderId { get; set; }
    public string? Text { get; set; }
    public DateTimeOffset? CreatedFrom { get; set; }
    public DateTimeOffset? CreatedTo { get; set; }
    public bool IncludeDeleted { get; set; }
    public ChatMessageSort Sort { get; set; } = ChatMessageSort.NewestFirst;

    public ChatMessageListQuery ToQuery(Guid chatId, Guid requestedByUserId)
    {
        return new ChatMessageListQuery
        {
            ChatId = chatId,
            UserRequestedById = requestedByUserId,
            Filter = new ChatMessageFilter
            {
                Sender = CreateSenderFilter(),
                Text = Text,
                CreatedAt = CreatedFrom is null && CreatedTo is null
                    ? null
                    : new DateRange
                    {
                        From = CreatedFrom,
                        To = CreatedTo
                    },
                IncludeDeleted = IncludeDeleted
            },
            Sort = Sort,
            Pagination = new CursorPageRequest
            {
                Cursor = Cursor,
                Limit = Limit
            }
        };
    }

    private ChatActor? CreateSenderFilter()
    {
        if (string.IsNullOrWhiteSpace(SenderId))
        {
            return null;
        }

        return new ChatActor(
            string.IsNullOrWhiteSpace(SenderType) ? ChatActorTypes.User : SenderType,
            SenderId);
    }
}

public sealed class ChatMessageSendRequest
{
    public string Text { get; set; } = string.Empty;

    public ChatMessageSendCommand ToCommand(Guid chatId, Guid requestedByUserId)
    {
        return new ChatMessageSendCommand
        {
            ChatId = chatId,
            UserRequestedById = requestedByUserId,
            MessageText = Text
        };
    }
}

public sealed class ChatMessageUpdateRequest
{
    public string Text { get; set; } = string.Empty;

    public ChatMessageUpdateCommand ToCommand(Guid chatId, Guid messageId, Guid requestedByUserId)
    {
        return new ChatMessageUpdateCommand
        {
            ChatId = chatId,
            MessageId = messageId,
            UserRequestedById = requestedByUserId,
            Text = Text
        };
    }
}
