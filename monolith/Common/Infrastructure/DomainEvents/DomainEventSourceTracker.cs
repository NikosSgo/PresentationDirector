using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Common.Infrastructure.DomainEvents;

public sealed class DomainEventSourceTracker : IDomainEventSourceTracker
{
    private readonly HashSet<DomainEntity> _entities = [];

    public void Track(DomainEntity entity)
    {
        _entities.Add(entity);
    }

    public IReadOnlyCollection<IDomainEvent> PullDomainEvents()
    {
        var domainEvents = _entities
            .SelectMany(entity => entity.PullDomainEvents())
            .ToArray();

        _entities.Clear();
        return domainEvents;
    }

    public void Clear()
    {
        _entities.Clear();
    }
}
