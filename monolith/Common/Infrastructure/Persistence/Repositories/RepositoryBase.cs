using LooselyCoupledMonolith.Common.Application.Persistence;
using LooselyCoupledMonolith.Common.Domain;
using LooselyCoupledMonolith.Common.Infrastructure.DomainEvents;

namespace LooselyCoupledMonolith.Common.Infrastructure.Persistence.Repositories;

public abstract class RepositoryBase<TAggregate, TId>(
    IDomainEventSourceTracker domainEventSourceTracker
) : IRepository<TAggregate, TId>
    where TAggregate : AggregateRoot<TId>
{
    public async Task<TAggregate?> GetByIdAsync(TId id, CancellationToken ct)
    {
        var aggregate = await GetByIdCoreAsync(id, ct);
        return Track(aggregate);
    }

    public async Task AddAsync(TAggregate aggregate, CancellationToken ct)
    {
        Track(aggregate);
        await AddCoreAsync(aggregate, ct);
    }

    public void Remove(TAggregate aggregate)
    {
        Track(aggregate);
        RemoveCore(aggregate);
    }

    protected TAggregate? Track(TAggregate? aggregate)
    {
        if (aggregate is not null)
        {
            domainEventSourceTracker.Track(aggregate);
        }

        return aggregate;
    }

    protected abstract Task<TAggregate?> GetByIdCoreAsync(TId id, CancellationToken ct);
    protected abstract Task AddCoreAsync(TAggregate aggregate, CancellationToken ct);
    protected abstract void RemoveCore(TAggregate aggregate);
}
