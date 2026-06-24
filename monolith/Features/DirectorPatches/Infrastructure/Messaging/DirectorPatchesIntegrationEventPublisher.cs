using LooselyCoupledMonolith.Common.Application.Messaging;
using LooselyCoupledMonolith.Features.DirectorPatches.Contracts;
using LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Messaging;

public sealed class DirectorPatchesIntegrationEventPublisher(
    IMessagePublisher messagePublisher
)
{
    public Task Handle(DirectorPatchSubmittedDomainEvent message, CancellationToken ct) =>
        messagePublisher.PublishAsync(new DirectorPatchSubmitted(
            message.ProjectId,
            message.PatchId,
            message.ExecutionId,
            message.OccurredAt), ct);
}
