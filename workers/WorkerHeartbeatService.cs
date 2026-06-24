using System.Text.Json;
using StackExchange.Redis;

namespace DirectorWorkers;

public sealed class WorkerHeartbeatService(
    WorkerRuntimeInfo runtimeInfo,
    WorkerTaskTracker taskTracker,
    IConnectionMultiplexer? redis,
    ILogger<WorkerHeartbeatService> logger) : BackgroundService
{
    private static readonly TimeSpan HeartbeatTtl = TimeSpan.FromSeconds(90);
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (redis is null)
        {
            logger.LogInformation("Redis not configured — heartbeat disabled.");
            return;
        }

        var db = redis.GetDatabase();
        logger.LogInformation("Connected to Redis for heartbeat.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var now = DateTime.UtcNow;
                var workerData = JsonSerializer.Serialize(new
                {
                    WorkerId = runtimeInfo.WorkerId,
                    WorkerName = runtimeInfo.WorkerName,
                    WorkerKind = runtimeInfo.WorkerKind,
                    WorkerVersion = runtimeInfo.WorkerVersion,
                    Status = "online",
                    LastSeenAt = now,
                    CurrentTaskCount = taskTracker.CurrentTaskCount,
                    Capabilities = runtimeInfo.Capabilities,
                    Metadata = runtimeInfo.Metadata,
                    RegisteredAt = now
                }, JsonOptions);

                var key = $"worker:instance:{runtimeInfo.WorkerId}";
                var tx = db.CreateTransaction();
                _ = tx.StringSetAsync(key, workerData, HeartbeatTtl);
                _ = tx.SetAddAsync("worker:alive", runtimeInfo.WorkerId);
                _ = tx.KeyExpireAsync("worker:alive", HeartbeatTtl);
                await tx.ExecuteAsync(CommandFlags.None);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Redis heartbeat update failed.");
            }

            logger.LogInformation(
                "Director worker heartbeat. WorkerId={WorkerId}, Tasks={TaskCount}",
                runtimeInfo.WorkerId,
                taskTracker.CurrentTaskCount);

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }
}
