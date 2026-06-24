namespace LooselyCoupledMonolith.Common.Application.Persistence;

public interface IReadRepository<TReadModel, in TId>
    where TReadModel : class
{
    Task<TReadModel?> GetByIdAsync(TId id, CancellationToken ct);
}
