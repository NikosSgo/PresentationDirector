using LooselyCoupledMonolith.Features.DirectorRegistry.Application.Dto;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Application.Queries;

public sealed class ListPluginsQuery;

public sealed class ListOperationsQuery;

public sealed class ListWorkerCapabilitiesQuery;

public sealed class ResolveOperationDefinitionQuery
{
    public required string OperationType { get; init; }
    public int Version { get; init; } = 1;
    public string? PluginKey { get; init; }
}

public sealed class ValidateOperationPayloadQuery
{
    public required string OperationType { get; init; }
    public int Version { get; init; } = 1;
    public string? PluginKey { get; init; }
    public required string PayloadJson { get; init; }
}

public sealed class BuildPlannerDescriptorQuery
{
    public required string OperationType { get; init; }
    public int Version { get; init; } = 1;
    public string? PluginKey { get; init; }
}

public interface IDirectorRegistryQueries
{
    Task<IReadOnlyCollection<DirectorPluginDto>> ListPluginsAsync(CancellationToken ct);
    Task<IReadOnlyCollection<DirectorOperationDefinitionDto>> ListOperationsAsync(CancellationToken ct);
    Task<IReadOnlyCollection<DirectorWorkerCapabilityDto>> ListWorkerCapabilitiesAsync(CancellationToken ct);
    Task<DirectorOperationDefinitionDto?> ResolveAsync(string operationType, int version, string? pluginKey, CancellationToken ct);
}
