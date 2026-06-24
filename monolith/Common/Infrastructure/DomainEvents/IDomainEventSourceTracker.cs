using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Common.Infrastructure.DomainEvents;

public interface IDomainEventSourceTracker
{
    void Track(DomainEntity entity);
    IReadOnlyCollection<IDomainEvent> PullDomainEvents();
    void Clear();
}
