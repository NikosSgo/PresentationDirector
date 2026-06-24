using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;

public interface IDirectorPatchReadQueries
{
    Task<DirectorPatchDto?> GetByIdAsync(Guid projectId, Guid patchId, CancellationToken ct);
    Task<IReadOnlyCollection<DirectorPatchDto>> ListByProjectAsync(Guid projectId, CancellationToken ct);
    Task<DirectorPatchSnapshotDto?> GetSnapshotAsync(Guid projectId, Guid patchId, CancellationToken ct);
}
