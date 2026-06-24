namespace LooselyCoupledMonolith.Features.Chat.Infrastructure.Llm;

public sealed class LlmBridgeOptions
{
    public bool Enabled { get; set; }
    public string? GenerateResponseUrl { get; set; }
    public string BotId { get; set; } = "default-assistant";
}

