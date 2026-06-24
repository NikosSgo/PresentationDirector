using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Common.Infrastructure.Messaging;

public sealed class DomainEventDispatcher(
    IMessagePublisher messagePublisher
) : IDomainEventDispatcher
{
    public async Task DispatchAsync(IEnumerable<IDomainEvent> domainEvents, CancellationToken ct)
    {
        foreach (var domainEvent in domainEvents)
        {
            await DispatchConcreteAsync((dynamic)domainEvent, ct);
        }
    }

    private Task DispatchConcreteAsync<TEvent>(TEvent domainEvent, CancellationToken ct)
        where TEvent : IDomainEvent =>
        messagePublisher.PublishAsync(domainEvent, ct);
}
