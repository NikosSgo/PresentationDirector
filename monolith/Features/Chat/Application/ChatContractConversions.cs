using LooselyCoupledMonolith.Features.Chat.Contracts;
using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;
using DomainChatFeature = LooselyCoupledMonolith.Features.Chat.Domain.Enums.ChatFeature;
using DomainChatPermissions = LooselyCoupledMonolith.Features.Chat.Domain.Enums.ChatPermissions;

namespace LooselyCoupledMonolith.Features.Chat.Application;

internal static class ChatContractConversions
{
    public static ChatActor ToDomain(this ChatActorModel actor) =>
        new(actor.Type, actor.Id);

    public static ChatActorModel ToContract(this ChatActor actor) =>
        new(actor.Type, actor.Id);

    public static DomainChatFeature ToDomain(this ChatFeature features) =>
        (DomainChatFeature)features;

    public static ChatFeature ToContract(this DomainChatFeature features) =>
        (ChatFeature)features;

    public static DomainChatPermissions ToDomain(this ChatPermissions permissions) =>
        (DomainChatPermissions)permissions;

    public static ChatPermissions ToContract(this DomainChatPermissions permissions) =>
        (ChatPermissions)permissions;
}
