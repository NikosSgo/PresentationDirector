using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;

public interface IDirectorExecutionReadQueries
{
    Task<DirectorExecutionDto?> GetByIdAsync(Guid projectId, Guid executionId, CancellationToken ct);
    Task<DirectorExecutionDto?> GetByPatchAsync(Guid projectId, Guid patchId, CancellationToken ct);
    Task<IReadOnlyCollection<DirectorExecutionDto>> ListByProjectAsync(Guid projectId, CancellationToken ct);
    Task<IReadOnlyCollection<DirectorExecutionNodeDto>> GetReadyNodesAsync(Guid projectId, Guid executionId, CancellationToken ct);
    Task<DirectorExecutionSnapshotDto?> GetSnapshotAsync(Guid projectId, Guid executionId, CancellationToken ct);
    Task<IReadOnlyCollection<DirectorExecutionActivityDto>> ListActivityAsync(Guid projectId, Guid executionId, CancellationToken ct);
}
