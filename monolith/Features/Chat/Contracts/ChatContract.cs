namespace LooselyCoupledMonolith.Features.Chat.Contracts
{
    #region Contract Vocabulary

    [Flags]
    public enum ChatFeature
    {
        None = 0,
        History = 1 << 0,
        Messages = 1 << 1,
        MessageEditing = 1 << 2,
        Files = 1 << 3,
        Llm = 1 << 4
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

    #endregion
}

namespace LooselyCoupledMonolith.Features.Chat.Contracts.Actors
{
    #region Contract Actors

    /// <summary>
    /// Публичная идентичность отправителя/актора в интеграционных контрактах Chat.
    /// </summary>
    public sealed record ChatActorModel(string Type, string Id)
    {
        public bool IsEmpty => string.IsNullOrWhiteSpace(Type) || string.IsNullOrWhiteSpace(Id);

        public bool IsSameActorAs(ChatActorModel actor) =>
            string.Equals(Type, actor.Type, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(Id, actor.Id, StringComparison.Ordinal);

        public static ChatActorModel User(Guid userId) =>
            new(BuiltInChatActorTypes.User, userId.ToString("D"));

        public static ChatActorModel System(string id) =>
            new(BuiltInChatActorTypes.System, id);
    }

    /// <summary>
    /// Пространства имён акторов, которые Chat понимает на уровне своих правил.
    /// </summary>
    public static class BuiltInChatActorTypes
    {
        public const string User = "user";
        public const string System = "system";
        public const string LlmBot = "bot.llm";
    }

    #endregion
}
