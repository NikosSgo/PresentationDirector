using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public interface IOperationProcessor
{
    string OperationType { get; }

    /// <summary>
    /// Returns the named output keys this operation will produce for the given instruction.
    /// Called by the dispatcher to pre-generate presigned URLs per output.
    /// Default: ["default"] (single output, backward compat).
    /// Example for split-clip with 2 split points: ["part_0", "part_1", "part_2"]
    /// </summary>
    IReadOnlyList<string> GetOutputKeys(string instructionJson);

    /// <summary>
    /// Execute the operation. Returns a list of artifacts (one per output).
    /// Can return empty list for no-op operations.
    /// </summary>
    Task<IReadOnlyList<DirectorArtifactModel>> ExecuteAsync(
        DirectorExecutionModel execution,
        DirectorExecutionNodeModel node,
        DirectorNodeProgressDelegate? progressCallback,
        CancellationToken ct,
        IReadOnlyDictionary<string, string?>? outputUploadUrls = null,
        IReadOnlyDictionary<string, string?>? outputStorageKeys = null);
}
