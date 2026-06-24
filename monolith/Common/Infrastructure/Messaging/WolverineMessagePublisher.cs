using LooselyCoupledMonolith.Common.Application.Messaging;
using Wolverine;

namespace LooselyCoupledMonolith.Common.Infrastructure.Messaging;

public sealed class WolverineMessagePublisher(
    IMessageBus messageBus
) : IMessagePublisher
{
    public async Task PublishAsync<TMessage>(TMessage message, CancellationToken ct)
        where TMessage : notnull
    {
        ct.ThrowIfCancellationRequested();
        await messageBus.PublishAsync(message);
    }
}
