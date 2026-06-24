using LooselyCoupledMonolith.Features.Chat.Application;
using LooselyCoupledMonolith.Features.Chat.Application.UseCases;
using LooselyCoupledMonolith.Features.Chat.Contracts;
using LooselyCoupledMonolith.Features.Chat.Domain.ValueObjects;

namespace LooselyCoupledMonolith.Features.Chat.Presentation.Dto;

public sealed class ChatCreateApiRequest
{
    public IReadOnlyCollection<ChatParticipantRequest> Participants { get; init; } = [];
    public ChatFeature Features { get; init; } =
        ChatFeature.History |
        ChatFeature.Messages |
        ChatFeature.MessageEditing |
        ChatFeature.Files;

    public ChatCreateCommand ToCommand(Guid requestedByUserId)
    {
        return new ChatCreateCommand
        {
            UserRequestedById = requestedByUserId,
            Participants = (Participants ?? [])
                .Select(participant => new ChatParticipant(participant.UserId, participant.Permissions.ToDomain()))
                .ToArray(),
            Features = Features.ToDomain()
        };
    }
}

public sealed class ChatParticipantRequest
{
    public Guid UserId { get; init; }
    public ChatPermissions Permissions { get; init; } =
        ChatPermissions.ReadHistory |
        ChatPermissions.SendMessages |
        ChatPermissions.EditOwnMessages |
        ChatPermissions.AttachFiles;
}

public sealed record ChatCreateResponse(Guid ChatId, string Url);
