namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Entities;

public sealed class DirectorOperationDefinitionEntity
{
    public Guid Id { get; set; }

    public string OperationType { get; set; } = "";

    public int Version { get; set; }

    public string? PluginKey { get; set; }

    public string WorkerCapability { get; set; } = "";

    public string? Description { get; set; }

    public string? InputSchemaJson { get; set; }

    public string? OutputSchemaJson { get; set; }

    public string? OperationIntent { get; set; }
}
