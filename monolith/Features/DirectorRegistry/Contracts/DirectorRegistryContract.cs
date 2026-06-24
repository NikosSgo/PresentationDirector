namespace LooselyCoupledMonolith.Features.DirectorRegistry.Contracts;

public sealed record DirectorOperationDefinitionRequest(
    string OperationType,
    int Version = 1,
    string? PluginKey = null);

public sealed record DirectorOperationValidationRequest(
    string OperationType,
    int Version,
    string? PluginKey,
    string PayloadJson);

public sealed record DirectorPlannerDescriptorRequest(
    string OperationType,
    int Version,
    string? PluginKey = null);

public sealed record DirectorOperationDefinitionResponse(
    string OperationType,
    int Version,
    string? PluginKey,
    string WorkerCapability,
    string? Description,
    string? InputSchemaJson = null,
    string? OutputSchemaJson = null);

public sealed record DirectorPluginResponse(
    string PluginKey,
    string? Description,
    string? EndpointUrl,
    string Status,
    DateTime? LastHeartbeatAt,
    IReadOnlyCollection<DirectorOperationDefinitionResponse> Operations);

public sealed record DirectorWorkerCapabilityResponse(
    string Capability,
    IReadOnlyCollection<string> Operations);

public sealed record DirectorOperationValidationResponse(
    bool IsValid,
    IReadOnlyCollection<string> Errors);

public sealed record DirectorPlannerDescriptorResponse(
    string OperationType,
    int Version,
    string? PluginKey,
    string WorkerCapability,
    string? Description,
    string? InputSchemaJson,
    string? OutputSchemaJson,
    IReadOnlyDictionary<string, string>? Metadata);

public sealed record RegisterPluginRequest(
    string PluginKey,
    string? Description,
    string EndpointUrl,
    IReadOnlyCollection<RegisterPluginOperation> Operations);

public sealed record RegisterPluginOperation(
    string OperationType,
    int Version,
    string WorkerCapability,
    string? Description,
    string? InputSchemaJson = null,
    string? OutputSchemaJson = null);

public sealed record RegisterPluginResponse(
    string PluginKey,
    string Status);

public sealed record PluginHeartbeatRequest(
    string PluginKey);

public sealed record CapabilityMatchResponse(
    string OperationType,
    string Capability,
    bool IsAvailable,
    string? WorkerId,
    string? QueueName,
    string WorkerStatus);
