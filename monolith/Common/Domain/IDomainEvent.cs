namespace LooselyCoupledMonolith.Common.Domain;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}
