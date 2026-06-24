namespace LooselyCoupledMonolith.Common.Infrastructure.Redis;

public interface IDirectorWorkerInstanceRegistry
{
    Task RegisterOrUpdateAsync(
        string workerId,
        string workerName,
        string workerKind,
        string workerVersion,
        string status,
        int currentTaskCount,
        IReadOnlyCollection<string> capabilities,
        IReadOnlyDictionary<string, string>? metadata,
        TimeSpan ttl,
        CancellationToken ct);

    Task<IReadOnlyCollection<DirectorWorkerInstanceRecord>> ListAliveWorkersAsync(CancellationToken ct);

    Task<DirectorWorkerInstanceRecord?> GetWorkerAsync(string workerId, CancellationToken ct);
}
