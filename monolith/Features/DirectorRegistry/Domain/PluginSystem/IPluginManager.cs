using FluentResults;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Domain.PluginSystem;

public interface IPluginManager
{
    Task<Result<PluginManifestModel>> RegisterFromManifestAsync(PluginManifestModel manifest, CancellationToken ct);
    Task<Result> UnregisterPluginAsync(string pluginKey, CancellationToken ct);
    Task<PluginManifestModel?> GetPluginAsync(string pluginKey, CancellationToken ct);
    Task<IReadOnlyCollection<PluginManifestModel>> ListPluginsAsync(CancellationToken ct);
    Task<Result> RefreshPluginStatusAsync(string pluginKey, CancellationToken ct);
}
