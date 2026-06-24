using System.Collections.Concurrent;
using StackExchange.Redis;

namespace DirectorWorkers;

/// <summary>
/// Background service that polls Redis for cancellation flags set by the monolith.
/// When a cancellation key (worker:cancel:{leaseId}) is found, it signals the
/// associated CancellationTokenSource so the handler can abort the ffmpeg process.
///
/// Key pattern (set by monolith): worker:cancel:{leaseId}
/// TTL: 2 hours (cleanup happens naturally)
/// Poll interval: 5 seconds
/// </summary>
public sealed class WorkerCancellationMonitor : BackgroundService
{
    private readonly IConnectionMultiplexer? _redis;
    private readonly ILogger<WorkerCancellationMonitor> _logger;

    /// <summary>
    /// Lease-scoped cancellation sources registered by active handlers.
    /// Thread-safe: accessed from both the monitor loop and handler threads.
    /// </summary>
    public ConcurrentDictionary<Guid, CancellationTokenSource> ActiveLeaseCancellers { get; } = new();

    public WorkerCancellationMonitor(
        IConnectionMultiplexer? redis,
        ILogger<WorkerCancellationMonitor> logger)
    {
        _redis = redis;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_redis is null)
        {
            _logger.LogInformation("Redis not configured — cancellation monitor disabled.");
            return;
        }

        _logger.LogInformation("WorkerCancellationMonitor started (poll interval: 5s).");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckCancellationsAsync();
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Cancellation monitor poll failed.");
            }

            await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
        }
    }

    private async Task CheckCancellationsAsync()
    {
        if (ActiveLeaseCancellers.IsEmpty)
            return;

        var db = _redis!.GetDatabase();
        var tasks = ActiveLeaseCancellers.Keys.Select(async leaseId =>
        {
            var key = $"worker:cancel:{leaseId:N}";
            try
            {
                var exists = await db.KeyExistsAsync(key);
                if (!exists)
                    return;

                if (ActiveLeaseCancellers.TryRemove(leaseId, out var cts))
                {
                    _logger.LogInformation(
                        "Cancellation requested for lease {LeaseId}. Signalling CTS.", leaseId);
                    await cts.CancelAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Failed to check cancellation for lease {LeaseId}.", leaseId);
            }
        });

        await Task.WhenAll(tasks);
    }
}
