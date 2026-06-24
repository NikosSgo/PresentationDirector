using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Features.Chat.Domain.Enums;
using LooselyCoupledMonolith.Features.Chat.Domain.Events;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;
using Stateless;
using static LooselyCoupledMonolith.Features.Chat.Domain.Enums.ChatState;
using ChatTrigger = LooselyCoupledMonolith.Features.Chat.Domain.Enums.ChatStateTrigger;

namespace LooselyCoupledMonolith.Features.Chat.Domain.Aggregates
{
    /// <summary>
    /// Корень агрегата чата: хранит жизненный цикл, участников и права на уровне чата.
    /// Сообщения живут отдельным агрегатом, а ChatModel отвечает только за правила доступа и переходы состояния.
    /// </summary>
    public class ChatModel : AggregateRoot<Guid>
    {
        private const ChatFeature DefaultFeatures =
            ChatFeature.History |
            ChatFeature.Messages |
            ChatFeature.MessageEditing |
            ChatFeature.Files;

        private const ChatPermissions DefaultCreatorPermissions =
            ChatPermissions.ReadHistory |
            ChatPermissions.SendMessages |
            ChatPermissions.EditOwnMessages |
            ChatPermissions.AttachFiles |
            ChatPermissions.ManageParticipants |
            ChatPermissions.ManageSettings;

        private readonly List<ChatParticipant> _participants = [];

        public override Guid Id { get; protected set; }
        public ChatState State { get; private set; } = Active;
        public ChatFeature Features { get; private set; } = DefaultFeatures;

        #region Factory

        public static ChatModel Create(
            Guid createdByUserId,
            IEnumerable<ChatParticipant> participants,
            ChatFeature features = DefaultFeatures)
        {
            var chat = new ChatModel
            {
                Id = Guid.NewGuid(),
                Features = NormalizeFeatures(features)
            };

            chat.SetParticipants(participants);
            if (createdByUserId == Guid.Empty || !chat.HasParticipant(createdByUserId))
            {
                throw new InvalidOperationException("Chat creator must be a participant.");
            }

            chat.AddDomainEvent(new ChatCreatedDomainEvent(
                chat.Id,
                createdByUserId,
                chat.GetParticipantIds(),
                chat.Features,
                DateTimeOffset.UtcNow));

            return chat;
        }

        public static ChatModel Restore(
            Guid id,
            ChatState state,
            ChatFeature features,
            IEnumerable<ChatParticipant> participants)
        {
            var chat = new ChatModel
            {
                Id = id,
                State = state,
                Features = NormalizeFeatures(features)
            };

            chat.SetParticipants(participants);
            return chat;
        }

        #endregion

        #region Access

        public bool CanRead(Guid userId) =>
            IsReadableState() &&
            HasFeature(ChatFeature.History) &&
            HasPermission(userId, ChatPermissions.ReadHistory);

        public bool CanWrite(Guid userId) =>
            IsWritableState() &&
            HasFeature(ChatFeature.Messages) &&
            HasPermission(userId, ChatPermissions.SendMessages);

        public bool CanSendMessages(Guid userId) => CanWrite(userId);

        public bool CanSendMessages(ChatActor actor)
        {
            if (actor.IsEmpty || !IsWritableState() || !HasFeature(ChatFeature.Messages))
            {
                return false;
            }

            if (string.Equals(actor.Type, ChatActorTypes.User, StringComparison.OrdinalIgnoreCase))
            {
                return Guid.TryParse(actor.Id, out var userId) && HasPermission(userId, ChatPermissions.SendMessages);
            }

            if (string.Equals(actor.Type, ChatActorTypes.LlmBot, StringComparison.OrdinalIgnoreCase))
            {
                return HasFeature(ChatFeature.Llm);
            }

            return true;
        }

        public bool CanEditOwnMessages(Guid userId) =>
            IsWritableState() &&
            HasFeature(ChatFeature.MessageEditing) &&
            HasPermission(userId, ChatPermissions.EditOwnMessages);

        public bool CanAttachFiles(Guid userId) =>
            IsWritableState() &&
            HasFeature(ChatFeature.Files) &&
            HasPermission(userId, ChatPermissions.AttachFiles);

        public bool CanManageParticipants(Guid userId) =>
            IsWritableState() &&
            HasPermission(userId, ChatPermissions.ManageParticipants);

        public bool CanManageSettings(Guid userId) =>
            IsWritableState() &&
            HasPermission(userId, ChatPermissions.ManageSettings);

        #endregion

        #region Read Model

        public bool IsActive() => State == Active;

        public IReadOnlyCollection<ChatParticipant> GetParticipants() =>
            _participants.ToArray();

        public IReadOnlyCollection<Guid> GetParticipantIds() =>
            _participants.Select(participant => participant.UserId).ToArray();

        public bool HasFeature(ChatFeature feature) =>
            (Features & feature) == feature;

        #endregion

        #region Behavior

        public void EnableFeature(ChatFeature feature) =>
            Features |= feature;

        public void DisableFeature(ChatFeature feature) =>
            Features = NormalizeFeatures(Features & ~feature);

        public void Activate() => ApplyLifecycleTrigger(ChatTrigger.Activate);

        public void MakeReadOnly() => ApplyLifecycleTrigger(ChatTrigger.MakeReadOnly);

        public void Archive(Guid archivedByUserId)
        {
            ApplyLifecycleTrigger(ChatTrigger.Archive);
            AddDomainEvent(new ChatArchivedDomainEvent(Id, archivedByUserId, DateTimeOffset.UtcNow));
        }

        public void Archive() => ApplyLifecycleTrigger(ChatTrigger.Archive);

        public void Block() => ApplyLifecycleTrigger(ChatTrigger.Block);

        public static ChatParticipant CreateCreator(Guid userId) =>
            new(userId, DefaultCreatorPermissions);

        #endregion

        #region Internal Rules

        private static ChatFeature NormalizeFeatures(ChatFeature features) =>
            features | DefaultFeatures;

        private bool IsReadableState() =>
            State is Active or ReadOnly;

        private bool IsWritableState() =>
            State == Active;

        private bool HasParticipant(Guid userId) =>
            _participants.Any(participant => participant.UserId == userId);

        private bool HasPermission(Guid userId, ChatPermissions permission) =>
            _participants.Any(participant => participant.UserId == userId && participant.Has(permission));

        private void SetParticipants(IEnumerable<ChatParticipant> participants)
        {
            var normalizedParticipants = participants
                .Where(participant => participant.UserId != Guid.Empty)
                .GroupBy(participant => participant.UserId)
                .Select(group => new ChatParticipant(group.Key, MergePermissions(group)))
                .ToArray();

            if (normalizedParticipants.Length == 0)
            {
                throw new InvalidOperationException("Chat must have at least one participant.");
            }

            _participants.Clear();
            _participants.AddRange(normalizedParticipants);
        }

        private static ChatPermissions MergePermissions(IEnumerable<ChatParticipant> participants) =>
            participants.Aggregate(
                ChatPermissions.None,
                (permissions, participant) => permissions | participant.Permissions);

        #endregion

        #region State Machine

        private void ApplyLifecycleTrigger(ChatTrigger trigger)
        {
            var stateMachine = CreateLifecycleStateMachine();
            if (!stateMachine.CanFire(trigger))
            {
                throw new InvalidOperationException(
                    $"Trigger '{trigger}' is invalid for chat state '{State}'.");
            }

            stateMachine.Fire(trigger);
        }

        private StateMachine<ChatState, ChatTrigger> CreateLifecycleStateMachine()
        {
            var stateMachine = new StateMachine<ChatState, ChatTrigger>(
                () => State,
                state => State = state);

            stateMachine.Configure(Active)
                .Permit(ChatTrigger.MakeReadOnly, ReadOnly)
                .Permit(ChatTrigger.Archive, Archived)
                .Permit(ChatTrigger.Block, Blocked);

            stateMachine.Configure(ReadOnly)
                .Permit(ChatTrigger.Activate, Active)
                .Permit(ChatTrigger.Archive, Archived)
                .Permit(ChatTrigger.Block, Blocked);

            stateMachine.Configure(Archived)
                .Permit(ChatTrigger.Activate, Active)
                .Permit(ChatTrigger.Block, Blocked);

            stateMachine.Configure(Blocked)
                .Permit(ChatTrigger.Activate, Active)
                .Permit(ChatTrigger.MakeReadOnly, ReadOnly)
                .Permit(ChatTrigger.Archive, Archived);

            return stateMachine;
        }

        #endregion
    }

    public interface IChatRepository : IRepository<ChatModel, Guid>
    {
        Task UpdateAsync(ChatModel chat, CancellationToken ct);
    }
}

namespace LooselyCoupledMonolith.Features.Chat.Domain.Enums
{
    #region Chat State

    [Flags]
    public enum ChatFeature
    {
        None = 0,
        History = 1 << 0,
        Messages = 1 << 1,
        MessageEditing = 1 << 2,
        Files = 1 << 3,
        Llm = 1 << 4,
        TaskContext = 1 << 5
    }

    [Flags]
    public enum ChatPermissions
    {
        None = 0,
        ReadHistory = 1 << 0,
        SendMessages = 1 << 1,
        EditOwnMessages = 1 << 2,
        AttachFiles = 1 << 3,
        ManageParticipants = 1 << 4,
        ManageSettings = 1 << 5
    }

    public enum ChatState
    {
        Active = 0,
        ReadOnly = 1,
        Archived = 2,
        Blocked = 3
    }

    public enum ChatStateTrigger
    {
        Activate = 0,
        MakeReadOnly = 1,
        Archive = 2,
        Block = 3
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects
{
    #region Chat Members

    public sealed record ChatParticipant(Guid UserId, ChatPermissions Permissions)
    {
        public bool Has(ChatPermissions permission) =>
            (Permissions & permission) == permission;
    }

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Domain.Events
{
    #region Chat Events

    public sealed record ChatCreatedDomainEvent(
        Guid ChatId,
        Guid CreatedByUserId,
        IReadOnlyCollection<Guid> ParticipantIds,
        ChatFeature Features,
        DateTimeOffset OccurredAt
    ) : IDomainEvent;

    public sealed record ChatArchivedDomainEvent(
        Guid ChatId,
        Guid ArchivedByUserId,
        DateTimeOffset OccurredAt
    ) : IDomainEvent;

    #endregion
}
