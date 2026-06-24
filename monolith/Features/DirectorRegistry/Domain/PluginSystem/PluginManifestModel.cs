namespace LooselyCoupledMonolith.Features.DirectorRegistry.Domain.PluginSystem;

/// <summary>
/// Represents a parsed plugin manifest (plugin.json).
/// Plugins are self-contained modules that add operations, workers, and UI to Director.
/// </summary>
public sealed record PluginManifestModel(
    string PluginKey,
    string Name,
    string Version,
    string? Description,
    string? EndpointUrl,
    IReadOnlyCollection<PluginManifestOperationModel> Operations,
    PluginManifestWorkerRuntimeModel? WorkerRuntime,
    PluginManifestUiContributionsModel? UiContributions);

public sealed record PluginManifestOperationModel(
    string Type,
    int Version,
    string? Description,
    string WorkerCapability,
    string? InputSchemaJson,
    string? OutputSchemaJson,
    string? OperationIntent = null);

public sealed record PluginManifestWorkerRuntimeModel(
    string Type,
    string? Queue,
    IReadOnlyCollection<string> Capabilities);

public sealed record PluginManifestUiContributionsModel(
    IReadOnlyCollection<PluginManifestCommandModel>? Commands);

public sealed record PluginManifestCommandModel(
    string Id,
    string Label,
    string? Operation,
    string? Category);
