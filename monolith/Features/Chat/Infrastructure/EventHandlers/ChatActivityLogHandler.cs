using LooselyCoupledMonolith.Features.Chat.Contracts.Events;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.EventHandlers;

public sealed class ChatActivityLogHandler(
    ILogger<ChatActivityLogHandler> logger
)
{
    public void Handle(ChatCreated message)
    {
        logger.LogInformation(
            "Chat created. ChatId={ChatId}, CreatedByUserId={CreatedByUserId}, ParticipantCount={ParticipantCount}",
            message.ChatId,
            message.CreatedByUserId,
            message.ParticipantIds.Count);
    }

    public void Handle(ChatMessageSent message)
    {
        logger.LogInformation(
            "Chat message sent. ChatId={ChatId}, MessageId={MessageId}, SenderType={SenderType}, SenderId={SenderId}",
            message.ChatId,
            message.MessageId,
            message.Sender.Type,
            message.Sender.Id);
    }

    public void Handle(ChatMessageEdited message)
    {
        logger.LogInformation(
            "Chat message edited. ChatId={ChatId}, MessageId={MessageId}, EditedByType={EditedByType}, EditedById={EditedById}",
            message.ChatId,
            message.MessageId,
            message.EditedBy.Type,
            message.EditedBy.Id);
    }

    public void Handle(ChatArchived message)
    {
        logger.LogInformation(
            "Chat archived. ChatId={ChatId}, ArchivedByUserId={ArchivedByUserId}",
            message.ChatId,
            message.ArchivedByUserId);
    }
}
