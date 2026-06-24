using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;
using LooselyCoupledMonolith.Features.Chat.Domain.Enums;

namespace LooselyCoupledMonolith.Features.Chat.Application.Dto;

public sealed class ChatMessageDto
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public required ChatActorModel Sender { get; set; }
    public required string Text { get; set; }
    public MessageState State { get; set; }
}
