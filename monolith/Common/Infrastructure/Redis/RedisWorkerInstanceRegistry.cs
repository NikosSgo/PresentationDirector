using System.Text.Json;
using StackExchange.Redis;

namespace LooselyCoupledMonolith.Common.Infrastructure.Redis;

public sealed class RedisWorkerInstanceRegistry(
    IDatabase redis
) : IDirectorWorkerInstanceRegistry
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false
    };

    public async Task RegisterOrUpdateAsync(
        string workerId,
        string workerName,
        string workerKind,
        string workerVersion,
        string status,
        int currentTaskCount,
        IReadOnlyCollection<string> capabilities,
        IReadOnlyDictionary<string, string>? metadata,
        TimeSpan ttl,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var record = new DirectorWorkerInstanceRecord(
            workerId,
            workerName,
            workerKind,
            workerVersion,
            status,
            now,
            currentTaskCount,
            capabilities,
            metadata,
            now);

        var key = DirectorWorkerInstanceRecordExtensions.ToRedisKey(workerId);
        var json = JsonSerializer.Serialize(record, JsonOptions);

        var tx = redis.CreateTransaction();
        _ = tx.StringSetAsync(key, json, ttl);
        _ = tx.SetAddAsync(DirectorWorkerInstanceRecordExtensions.AliveSetKey, workerId);
        _ = tx.KeyExpireAsync(DirectorWorkerInstanceRecordExtensions.AliveSetKey, ttl, flags: CommandFlags.None);

        await tx.ExecuteAsync(CommandFlags.None);
    }

    public async Task<IReadOnlyCollection<DirectorWorkerInstanceRecord>> ListAliveWorkersAsync(CancellationToken ct)
    {
        var aliveIds = await redis.SetMembersAsync(DirectorWorkerInstanceRecordExtensions.AliveSetKey);
        if (aliveIds.Length == 0)
        {
            return Array.Empty<DirectorWorkerInstanceRecord>();
        }

        var keys = aliveIds
            .Select(id => (RedisKey)DirectorWorkerInstanceRecordExtensions.ToRedisKey(id!))
            .ToArray();

        var values = await redis.StringGetAsync(keys);
        var workers = new List<DirectorWorkerInstanceRecord>(values.Length);

        for (var i = 0; i < values.Length; i++)
        {
            if (values[i].HasValue)
            {
                var record = JsonSerializer.Deserialize<DirectorWorkerInstanceRecord>(values[i]!, JsonOptions);
                if (record is not null)
                {
                    workers.Add(record);
                }
            }
        }

        return workers.OrderByDescending(w => w.LastSeenAt).ThenBy(w => w.WorkerName).ToArray();
    }

    public async Task<DirectorWorkerInstanceRecord?> GetWorkerAsync(string workerId, CancellationToken ct)
    {
        var key = DirectorWorkerInstanceRecordExtensions.ToRedisKey(workerId);
        var value = await redis.StringGetAsync(key);

        if (!value.HasValue)
        {
            return null;
        }

        return JsonSerializer.Deserialize<DirectorWorkerInstanceRecord>(value!, JsonOptions);
    }
}
