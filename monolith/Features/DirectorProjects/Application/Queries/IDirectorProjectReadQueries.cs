using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;

public interface IDirectorProjectReadQueries
{
    Task<IReadOnlyCollection<DirectorProjectDto>> ListAsync(Guid? userId, CancellationToken ct);

    Task<DirectorProjectDto?> GetByIdAsync(Guid projectId, CancellationToken ct);

    Task<IReadOnlyCollection<DirectorAssetDto>> GetAssetsAsync(Guid projectId, CancellationToken ct);

    Task<DirectorAssetDto?> GetAssetAsync(Guid projectId, Guid assetId, CancellationToken ct);

    Task<bool> IsProjectOwnerAsync(Guid projectId, Guid userId, CancellationToken ct);
}
