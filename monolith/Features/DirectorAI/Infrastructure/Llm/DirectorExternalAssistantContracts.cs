using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;

namespace LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Llm;

public sealed class DirectorExternalAssistantRequest
{
    public Guid ProjectId { get; set; }
    public required string Prompt { get; set; }
    public string? AccessToken { get; set; }
}

public sealed class DirectorExternalAssistantResponse
{
    public required string Answer { get; set; }
    public string? Summary { get; set; }
    public string? Model { get; set; }
    public IReadOnlyCollection<string> UsedTools { get; set; } = [];
    public IReadOnlyCollection<DirectorAiActionDto> Actions { get; set; } = [];
}

