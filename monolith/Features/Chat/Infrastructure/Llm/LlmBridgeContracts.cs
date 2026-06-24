using LooselyCoupledMonolith.Features.Chat.Contracts.Actors;

namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Llm;

public sealed class LlmBridgeGenerateRequest
{
    public Guid ChatId { get; set; }
    public Guid MessageId { get; set; }
    public required ChatActorModel Sender { get; set; }
    public int Features { get; set; }
    public required string Text { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}

public sealed class LlmBridgeGenerateResponse
{
    public required string MessageText { get; set; }
    public string? CorrelationId { get; set; }
    public string? Model { get; set; }
    public IReadOnlyCollection<string> UsedTools { get; set; } = [];
}

