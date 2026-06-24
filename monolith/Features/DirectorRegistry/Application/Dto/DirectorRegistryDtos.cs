namespace LooselyCoupledMonolith.Features.DirectorRegistry.Application.Dto;

public sealed class DirectorOperationDefinitionDto
{
    public required string OperationType { get; set; }
    public int Version { get; set; }
    public string? PluginKey { get; set; }
    public required string WorkerCapability { get; set; }
    public string? Description { get; set; }
    public string? InputSchemaJson { get; set; }
    public string? OutputSchemaJson { get; set; }
    public string? OperationIntent { get; set; }
}

public sealed class DirectorPluginDto
{
    public required string PluginKey { get; set; }
    public string? Description { get; set; }
    public string? EndpointUrl { get; set; }
    public string Status { get; set; } = "active";
    public DateTime? LastHeartbeatAt { get; set; }
    public IReadOnlyCollection<DirectorOperationDefinitionDto> Operations { get; set; } = [];
}

public sealed class DirectorWorkerCapabilityDto
{
    public required string Capability { get; set; }
    public IReadOnlyCollection<string> Operations { get; set; } = [];
}

public sealed class DirectorOperationValidationResultDto
{
    public bool IsValid { get; set; }
    public IReadOnlyCollection<string> Errors { get; set; } = [];
}

public sealed class DirectorPlannerDescriptorDto
{
    public required string OperationType { get; set; }
    public int Version { get; set; }
    public string? PluginKey { get; set; }
    public required string WorkerCapability { get; set; }
    public string? Description { get; set; }
    public string? InputSchemaJson { get; set; }
    public string? OutputSchemaJson { get; set; }
    public IReadOnlyDictionary<string, string>? Metadata { get; set; }
    public string? OperationIntent { get; set; }
}

public sealed class RegisterPluginCommand
{
    public required string PluginKey { get; init; }
    public string? Description { get; init; }
    public required string EndpointUrl { get; init; }
    public IReadOnlyCollection<RegisterPluginOperationDto> Operations { get; init; } = [];
}

public sealed class RegisterPluginOperationDto
{
    public required string OperationType { get; init; }
    public int Version { get; init; } = 1;
    public required string WorkerCapability { get; init; }
    public string? Description { get; init; }
    public string? InputSchemaJson { get; init; }
    public string? OutputSchemaJson { get; init; }
    public string? OperationIntent { get; init; }
}

public sealed class PluginHeartbeatCommand
{
    public required string PluginKey { get; init; }
}

public sealed class RegisterPluginResultDto
{
    public required string PluginKey { get; set; }
    public required string Status { get; set; }
}
