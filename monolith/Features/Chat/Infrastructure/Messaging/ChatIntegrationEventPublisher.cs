using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Features.Chat.Application;
using LooselyCoupledMonolith.Features.Chat.Contracts.Events;
using LooselyCoupledMonolith.Features.Chat.Domain.Events;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Messaging;

public sealed class ChatIntegrationEventPublisher(
    IMessagePublisher messagePublisher
)
{
    public Task Handle(ChatCreatedDomainEvent message, CancellationToken ct) =>
        messagePublisher.PublishAsync(new ChatCreated(
            message.ChatId,
            message.CreatedByUserId,
            message.ParticipantIds,
            message.Features.ToContract(),
            message.OccurredAt), ct);

    public Task Handle(ChatMessageSentDomainEvent message, CancellationToken ct) =>
        messagePublisher.PublishAsync(new ChatMessageSent(
            message.ChatId,
            message.MessageId,
            message.Sender.ToContract(),
            message.Features.ToContract(),
            message.Text,
            message.OccurredAt), ct);

    public Task Handle(ChatMessageEditedDomainEvent message, CancellationToken ct) =>
        messagePublisher.PublishAsync(new ChatMessageEdited(
            message.ChatId,
            message.MessageId,
            message.EditedBy.ToContract(),
            message.Text,
            message.OccurredAt), ct);

    public Task Handle(ChatArchivedDomainEvent message, CancellationToken ct) =>
        messagePublisher.PublishAsync(new ChatArchived(
            message.ChatId,
            message.ArchivedByUserId,
            message.OccurredAt), ct);
}
