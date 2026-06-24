namespace DirectorWorkers.Contracts;

public static class DirectorExecutionWorkerRouting
{
    public const string StandardQueue = "director.execution.standard";
    public const string PluginQueuePrefix = "director.plugin.";

    /// <summary>
    /// Event queues — workers publish to these, the monolith's WorkerEventConsumerService consumes them.
    /// </summary>
    public const string ProgressEventQueue = "director.event.worker.progress";
    public const string CompletionEventQueue = "director.event.worker.completion";
    public const string FailureEventQueue = "director.event.worker.failure";

    /// <summary>
    /// Returns true if the capability is built-in (core.*) and routes to the standard worker queue.
    /// </summary>
    public static bool IsCoreCapability(string workerCapability) =>
        workerCapability.StartsWith("core.", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Returns true if the capability belongs to a plugin (plugin.*) and routes to a plugin-specific queue.
    /// </summary>
    public static bool IsPluginCapability(string workerCapability) =>
        workerCapability.StartsWith("plugin.", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Extracts the plugin key from a plugin capability string (e.g. "plugin.media-analyzer.detect-scenes" -> "media-analyzer").
    /// </summary>
    public static string GetPluginKey(string workerCapability)
    {
        if (!IsPluginCapability(workerCapability))
        {
            throw new InvalidOperationException($"Capability '{workerCapability}' is not a plugin capability.");
        }

        // Format: plugin.{pluginKey}.{operation}
        var parts = workerCapability.Split('.');
        return parts.Length >= 2 ? parts[1] : throw new InvalidOperationException($"Cannot extract plugin key from capability '{workerCapability}'.");
    }

    public static string ResolveQueue(string workerCapability)
    {
        if (string.IsNullOrWhiteSpace(workerCapability))
        {
            throw new InvalidOperationException("Worker capability is required.");
        }

        if (workerCapability.StartsWith("core.", StringComparison.OrdinalIgnoreCase))
        {
            return StandardQueue;
        }

        if (workerCapability.StartsWith("plugin.", StringComparison.OrdinalIgnoreCase))
        {
            var pluginKey = GetPluginKey(workerCapability);
            return $"{PluginQueuePrefix}{pluginKey}";
        }

        throw new InvalidOperationException($"No worker queue is configured for capability '{workerCapability}'.");
    }
}
