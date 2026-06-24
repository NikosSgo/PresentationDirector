using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Features.Chat.Domain.Enums;
using LooselyCoupledMonolith.Features.Chat.Domain.Events;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;
using Stateless;
using static LooselyCoupledMonolith.Features.Chat.Domain.Enums.MessageState;
using MessageTrigger = LooselyCoupledMonolith.Features.Chat.Domain.Enums.MessageStateTrigger;

namespace LooselyCoupledMonolith.Features.Chat.Domain.Aggregates
{
    /// <summary>
    /// Корень агрегата сообщения: хранит автора, текст и жизненный цикл одного сообщения.
    /// Права на уровне чата проверяются до работы с этим агрегатом.
    /// </summary>
    public class ChatMessageModel : AggregateRoot<Guid>
    {
        public override Guid Id { get; protected set; }
        public ChatActor Sender { get; private set; } = ChatActor.System("unknown");
        public Guid ChatId { get; private set; }
        public MessageState State { get; private set; } = Visible;
        public string Text { get; private set; } = string.Empty;
        public DateTime CreatedAt { get; private set; }
        public DateTime UpdatedAt { get; private set; }

        #region Factory

        public static ChatMessageModel Create(ChatActor sender, ChatMessageText text, Guid chatId, ChatFeature chatFeatures)
        {
            var now = DateTimeOffset.UtcNow;
            var message = new ChatMessageModel
            {
                Id = Guid.NewGuid(),
                Sender = RequireSender(sender),
                ChatId = chatId,
                Text = text.Value,
                CreatedAt = now.UtcDateTime,
                UpdatedAt = now.UtcDateTime
            };

            message.AddDomainEvent(new ChatMessageSentDomainEvent(
                message.ChatId,
                message.Id,
                message.Sender,
                chatFeatures,
                message.Text,
                now));

            return message;
        }

        public static ChatMessageModel Restore(
            Guid id,
            ChatActor sender,
            Guid chatId,
            MessageState state,
            string text,
            DateTime createdAt,
            DateTime updatedAt)
        {
            return new ChatMessageModel
            {
                Id = id,
                Sender = sender,
                ChatId = chatId,
                State = state,
                Text = text,
                CreatedAt = createdAt,
                UpdatedAt = updatedAt
            };
        }

        #endregion

        #region Rules

        public bool CanEdit(ChatActor actor) =>
            Sender.IsSameActorAs(actor) && (State is Visible or Edited);

        #endregion

        #region Behavior

        public void EditText(ChatActor editedBy, ChatMessageText text)
        {
            if (!CanEdit(editedBy))
            {
                throw new InvalidOperationException("Message cannot be edited by this user in its current state.");
            }

            ApplyLifecycleTrigger(MessageTrigger.Edit);

            var now = DateTimeOffset.UtcNow;
            Text = text.Value;
            Touch(now);

            AddDomainEvent(new ChatMessageEditedDomainEvent(
                ChatId,
                Id,
                editedBy,
                Text,
                now));
        }

        public void Delete(ChatActor deletedBy)
        {
            if (!Sender.IsSameActorAs(deletedBy))
            {
                throw new InvalidOperationException("Message cannot be deleted by this user.");
            }

            ApplyLifecycleTrigger(MessageTrigger.Delete);
            Touch();
        }

        public void HideByModeration()
        {
            ApplyLifecycleTrigger(MessageTrigger.HideByModeration);
            Touch();
        }

        #endregion

        #region Internal Rules

        private static ChatActor RequireSender(ChatActor sender)
        {
            if (sender.IsEmpty)
            {
                throw new InvalidOperationException("Message sender is required.");
            }

            return sender;
        }

        private void Touch() =>
            UpdatedAt = DateTime.UtcNow;

        private void Touch(DateTimeOffset now) =>
            UpdatedAt = now.UtcDateTime;

        #endregion

        #region State Machine

        private void ApplyLifecycleTrigger(MessageTrigger trigger)
        {
            var stateMachine = CreateLifecycleStateMachine();
            if (!stateMachine.CanFire(trigger))
            {
                throw new InvalidOperationException(
                    $"Trigger '{trigger}' is invalid for message state '{State}'.");
            }

            stateMachine.Fire(trigger);
        }

        private StateMachine<MessageState, MessageTrigger> CreateLifecycleStateMachine()
        {
            var stateMachine = new StateMachine<MessageState, MessageTrigger>(
                () => State,
                state => State = state);

            stateMachine.Configure(Visible)
                .Permit(MessageTrigger.Edit, Edited)
                .Permit(MessageTrigger.Delete, Deleted)
                .Permit(MessageTrigger.HideByModeration, HiddenByModeration);

            stateMachine.Configure(Edited)
                .PermitReentry(MessageTrigger.Edit)
                .Permit(MessageTrigger.Delete, Deleted)
                .Permit(MessageTrigger.HideByModeration, HiddenByModeration);

            stateMachine.Configure(HiddenByModeration)
                .Permit(MessageTrigger.Restore, Visible)
                .Permit(MessageTrigger.Delete, Deleted);

            return stateMachine;
        }

        #endregion
    }

    public interface IChatMessageRepository : IRepository<ChatMessageModel, Guid>
    {
        Task UpdateAsync(ChatMessageModel chatMessage, CancellationToken ct);
    }
}

namespace LooselyCoupledMonolith.Features.Chat.Domain.Enums
{
    #region Message State

    public enum MessageState
    {
        Visible = 0,
        Edited = 1,
        Deleted = 2,
        HiddenByModeration = 3
    }

    public enum MessageStateTrigger
    {
        Edit = 0,
        Delete = 1,
        HideByModeration = 2,
        Restore = 3
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects
{
    #region Message Value Objects

    public static class ChatActorTypes
    {
        public const string User = "user";
        public const string System = "system";
        public const string LlmBot = "bot.llm";
    }

    public sealed record ChatActor(string Type, string Id)
    {
        public bool IsEmpty => string.IsNullOrWhiteSpace(Type) || string.IsNullOrWhiteSpace(Id);

        public bool IsSameActorAs(ChatActor actor) =>
            string.Equals(Type, actor.Type, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Id, actor.Id, StringComparison.Ordinal);

        public static ChatActor User(Guid userId) =>
            new(ChatActorTypes.User, userId.ToString("D"));

        public static ChatActor System(string id) =>
            new(ChatActorTypes.System, id);
    }

    public sealed record ChatMessageText
    {
        private const int MaxLength = 500;

        private ChatMessageText(string value)
        {
            Value = value;
        }

        public string Value { get; }

        public static bool TryCreate(string? input, out ChatMessageText? text, out string error)
        {
            var normalized = input?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(normalized))
            {
                text = null;
                error = "Текст сообщения не может быть пустым";
                return false;
            }

            if (normalized.Length > MaxLength)
            {
                text = null;
                error = $"Текст сообщения не может быть длиннее {MaxLength} символов";
                return false;
            }

            text = new ChatMessageText(normalized);
            error = string.Empty;
            return true;
        }

        public override string ToString() => Value;
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Domain.Events
{
    #region Message Events

    public sealed record ChatMessageSentDomainEvent(
        Guid ChatId,
        Guid MessageId,
        ChatActor Sender,
        ChatFeature Features,
        string Text,
        DateTimeOffset OccurredAt
    ) : IDomainEvent;

    public sealed record ChatMessageEditedDomainEvent(
        Guid ChatId,
        Guid MessageId,
        ChatActor EditedBy,
        string Text,
        DateTimeOffset OccurredAt
    ) : IDomainEvent;

    #endregion
}
