using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Common.Application.Messaging;

public interface IDomainEventDispatcher
{
    Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken ct);
}
