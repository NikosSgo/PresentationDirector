namespace LooselyCoupledMonolith.Features.DirectorAI.Presentation.Dto;

public sealed record DirectorAssistantQueryRequest(string Prompt, Guid? ChatId = null);
