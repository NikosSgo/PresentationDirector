namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence.Entities;

public sealed class DirectorPluginDefinitionEntity
{
    public string PluginKey { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>
    /// HTTP endpoint URL where this plugin listens for tasks (e.g. http://media-analyzer:5050).
    /// </summary>
    public string? EndpointUrl { get; set; }

    /// <summary>
    /// Plugin status: "active", "stale".
    /// </summary>
    public string Status { get; set; } = "active";

    /// <summary>
    /// Last heartbeat received from the plugin.
    /// </summary>
    public DateTime? LastHeartbeatAt { get; set; }
}
