namespace LooselyCoupledMonolith.Features.DirectorPatches.Presentation.Dto;

public sealed record CreatePatchApiRequest;

public sealed record AddPatchOperationApiRequest(
    string OperationType,
    int OperationVersion = 1,
    string? PluginKey = null,
    string PayloadJson = "{}",
    IReadOnlyDictionary<string, string>? Outputs = null);
