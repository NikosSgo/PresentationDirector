namespace LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;

public sealed class DirectorAssistantResponseDto
{
    public required string Summary { get; init; }
    public required string Answer { get; init; }
    public IReadOnlyCollection<DirectorAssistantNextActionDto> NextActions { get; init; } = [];
    public IReadOnlyCollection<DirectorAssistantSuggestionDto> SuggestedOperations { get; init; } = [];
    public IReadOnlyCollection<DirectorAiActionDto> Actions { get; init; } = [];
}

public sealed class DirectorAssistantNextActionDto
{
    public required string Title { get; init; }
    public required string Details { get; init; }
    public required string ActionKey { get; init; }
}

public sealed class DirectorAssistantSuggestionDto
{
    public required string Title { get; init; }
    public required string Rationale { get; init; }
    public required string OperationType { get; init; }
    public int OperationVersion { get; init; } = 1;
    public string? PluginKey { get; init; }
    public required string PayloadJson { get; init; }
}

public sealed class DirectorAiActionDto
{
    public required string Id { get; init; }
    /// <summary>read | propose | mutate | observe | ui</summary>
    public required string Type { get; init; }
    public required string Tool { get; init; }
    /// <summary>pending | running | success | failed | approved | rejected</summary>
    public required string Status { get; init; }
    public string? Summary { get; init; }
    public string? PayloadJson { get; init; }
    public string? ResultJson { get; init; }
    public bool RequiresApproval { get; init; }
    public double? DurationMs { get; init; }
    public DateTime? OccurredAt { get; init; }
}
