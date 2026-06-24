namespace LooselyCoupledMonolith.Common.Domain;

public abstract class AggregateRoot<TId> : DomainEntity<TId>, IAggregateRoot;
