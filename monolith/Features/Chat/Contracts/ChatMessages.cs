using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;

namespace LooselyCoupledMonolith.Features.Chat.Contracts.Commands
{
    #region Contract Commands

    /// <summary>
    /// Публичная команда для отправки сообщения в чат от произвольного актора.
    /// Пользовательский HTTP flow должен маппить текущего пользователя в тот же use case внутри Chat.
    /// </summary>
    public sealed class ChatActorSendMessageCommand
    {
        public Guid ChatId { get; init; }
        public required ChatActorModel Sender { get; init; }
        public required string MessageText { get; init; }
        public Guid? ReplyToMessageId { get; init; }
        public string? CorrelationId { get; init; }
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Contracts.Events
{
    #region Contract Events

    /// <summary>
    /// Published after Chat persists a new chat.
    /// </summary>
    public sealed record ChatCreated(
        Guid ChatId,
        Guid CreatedByUserId,
        IReadOnlyCollection<Guid> ParticipantIds,
        ChatFeature Features,
        DateTimeOffset OccurredAt);

    /// <summary>
    /// Published after Chat persists a new message.
    /// </summary>
    public sealed record ChatMessageSent(
        Guid ChatId,
        Guid MessageId,
        ChatActorModel Sender,
        ChatFeature Features,
        string Text,
        DateTimeOffset OccurredAt);

    /// <summary>
    /// Published after Chat persists a message text edit.
    /// </summary>
    public sealed record ChatMessageEdited(
        Guid ChatId,
        Guid MessageId,
        ChatActorModel EditedBy,
        string Text,
        DateTimeOffset OccurredAt);

    /// <summary>
    /// Published after Chat archives a chat.
    /// </summary>
    public sealed record ChatArchived(
        Guid ChatId,
        Guid ArchivedByUserId,
        DateTimeOffset OccurredAt);

    #endregion
}
