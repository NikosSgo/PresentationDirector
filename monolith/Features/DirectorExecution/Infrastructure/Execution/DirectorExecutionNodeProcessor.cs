using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public delegate Task DirectorNodeProgressDelegate(double progress, CancellationToken ct);

public interface IDirectorExecutionNodeProcessor
{
    Task<IReadOnlyList<DirectorArtifactModel>> ExecuteNodeAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls = null,
        IReadOnlyDictionary<string, string?>? outputStorageKeys = null);
}

public sealed class DirectorExecutionNodeProcessor(
    IEnumerable<IOperationProcessor> processors
) : IDirectorExecutionNodeProcessor
{
    private readonly Dictionary<string, IOperationProcessor> _processorMap = processors.ToDictionary(p => p.OperationType);

    public Task<IReadOnlyList<DirectorArtifactModel>> ExecuteNodeAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls = null,
        IReadOnlyDictionary<string, string?>? outputStorageKeys = null)
    {
        // Unsupported operation types return empty list — the handler treats this as
        // a successful no-op (no artifact produced, node still completes).
        if (!_processorMap.TryGetValue(node.OperationType, out var processor))
            return Task.FromResult<IReadOnlyList<DirectorArtifactModel>>([]);

        return processor.ExecuteAsync(execution, node, progressCallback, ct, outputUploadUrls, outputStorageKeys);
    }
}
