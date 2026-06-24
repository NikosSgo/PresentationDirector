using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.PluginSystem;

public sealed record CapabilityMatchResult(
    string OperationType,
    string Capability,
    bool IsAvailable,
    string? WorkerId,
    string? QueueName,
    CapabilityWorkerStatus WorkerStatus);

public enum CapabilityWorkerStatus { Available, Degraded, NoWorker }

public sealed class CapabilityMatcherService
{
    private static readonly TimeSpan StaleThreshold = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<CapabilityMatcherService> _logger;

    private readonly Dictionary<string, LiveWorkerRegistration> _liveWorkers = new();
    private readonly object _workerLock = new();

    public CapabilityMatcherService(
        IServiceScopeFactory scopeFactory,
        ILogger<CapabilityMatcherService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public void RegisterWorker(LiveWorkerRegistration registration)
    {
        lock (_workerLock)
        {
            _liveWorkers[registration.WorkerId] = registration;
        }
        _logger.LogDebug("Worker '{WorkerId}' registered with capabilities: {Capabilities}",
            registration.WorkerId, string.Join(", ", registration.Capabilities));
    }

    public void UnregisterWorker(string workerId)
    {
        lock (_workerLock)
        {
            _liveWorkers.Remove(workerId);
        }
        _logger.LogDebug("Worker '{WorkerId}' unregistered.", workerId);
    }

    public IReadOnlyCollection<LiveWorkerRegistration> GetLiveWorkers()
    {
        lock (_workerLock)
        {
            return _liveWorkers.Values.ToArray();
        }
    }

    public async Task<CapabilityMatchResult> MatchCapabilityAsync(
        string operationType, int version, string? pluginKey, CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<DirectorRegistryDbContext>();

        var definition = await db.OperationDefinitions
            .FirstOrDefaultAsync(op =>
                op.OperationType == operationType &&
                op.Version == version &&
                (pluginKey == null ? op.PluginKey == null : op.PluginKey == pluginKey), ct);

        if (definition is null)
        {
            return new CapabilityMatchResult(operationType, "", false, null, null, CapabilityWorkerStatus.NoWorker);
        }

        var capability = definition.WorkerCapability;
        var matchingWorkers = FindWorkersForCapability(capability);

        if (matchingWorkers.Count == 0)
        {
            return new CapabilityMatchResult(operationType, capability, false, null, null, CapabilityWorkerStatus.NoWorker);
        }

        var liveWorker = matchingWorkers.FirstOrDefault(w =>
            DateTime.UtcNow - w.LastSeenAt <= StaleThreshold);

        if (liveWorker is not null)
        {
            return new CapabilityMatchResult(
                operationType, capability, true,
                liveWorker.WorkerId, liveWorker.QueueName,
                CapabilityWorkerStatus.Available);
        }

        // Workers registered but stale
        var lastWorker = matchingWorkers[0];
        return new CapabilityMatchResult(
            operationType, capability, false,
            lastWorker.WorkerId, lastWorker.QueueName,
            CapabilityWorkerStatus.Degraded);
    }

    public async Task<CapabilityMatchResult[]> MatchAllAsync(
        IReadOnlyCollection<(string OperationType, int Version, string? PluginKey)> operations,
        CancellationToken ct)
    {
        var results = new List<CapabilityMatchResult>();
        foreach (var (opType, version, pluginKey) in operations)
        {
            var result = await MatchCapabilityAsync(opType, version, pluginKey, ct);
            results.Add(result);
        }
        return results.ToArray();
    }

    private List<LiveWorkerRegistration> FindWorkersForCapability(string capability)
    {
        var matching = new List<LiveWorkerRegistration>();
        lock (_workerLock)
        {
            foreach (var worker in _liveWorkers.Values)
            {
                if (worker.Capabilities.Any(c =>
                    c.Equals(capability, StringComparison.OrdinalIgnoreCase)))
                {
                    matching.Add(worker);
                }
            }
        }
        return matching;
    }

    public void CleanupStaleWorkers()
    {
        lock (_workerLock)
        {
            var staleIds = _liveWorkers
                .Where(kvp => DateTime.UtcNow - kvp.Value.LastSeenAt > StaleThreshold)
                .Select(kvp => kvp.Key)
                .ToArray();

            foreach (var id in staleIds)
            {
                _liveWorkers.Remove(id);
                _logger.LogInformation("Removed stale worker '{WorkerId}'.", id);
            }
        }
    }
}

public sealed record LiveWorkerRegistration(
    string WorkerId,
    string WorkerName,
    string WorkerKind,
    string QueueName,
    IReadOnlyCollection<string> Capabilities,
    string? PluginKey,
    DateTime LastSeenAt);
