using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Common.Application.Persistence;

public interface IWriteRepository<TAggregate, in TId>
    where TAggregate : class, IAggregateRoot
{
    Task<TAggregate?> GetByIdAsync(TId id, CancellationToken ct);
    Task AddAsync(TAggregate aggregate, CancellationToken ct);
    void Remove(TAggregate aggregate);
}
