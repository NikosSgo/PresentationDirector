namespace LooselyCoupledMonolith.Common.Application.Messaging;

public interface IMessagePublisher
{
    Task PublishAsync<TMessage>(TMessage message, CancellationToken ct)
        where TMessage : notnull;
}
