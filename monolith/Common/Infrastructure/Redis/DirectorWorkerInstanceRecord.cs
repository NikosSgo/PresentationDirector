namespace LooselyCoupledMonolith.Common.Infrastructure.Redis;

public sealed record DirectorWorkerInstanceRecord(
    string WorkerId,
    string WorkerName,
    string WorkerKind,
    string WorkerVersion,
    string Status,
    DateTime LastSeenAt,
    int CurrentTaskCount,
    IReadOnlyCollection<string> Capabilities,
    IReadOnlyDictionary<string, string>? Metadata,
    DateTime RegisteredAt);

public static class DirectorWorkerInstanceRecordExtensions
{
    public static string ToRedisKey(string workerId) => $"worker:instance:{workerId}";

    public const string AliveSetKey = "worker:alive";
}
