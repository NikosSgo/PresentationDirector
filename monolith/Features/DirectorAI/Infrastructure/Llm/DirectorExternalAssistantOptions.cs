namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Llm;

public sealed class DirectorExternalAssistantOptions
{
    public bool Enabled { get; set; }
    public string? RespondUrl { get; set; }
    public bool UseUserAccessToken { get; set; } = true;
}

