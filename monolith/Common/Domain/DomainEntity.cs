namespace LooselyCoupledMonolith.Common.Domain;

public abstract class DomainEntity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents.AsReadOnly();

    public IReadOnlyCollection<IDomainEvent> PullDomainEvents()
    {
        var events = _domainEvents.ToArray();
        _domainEvents.Clear();
        return events;
    }

    internal void LoadDomainEvents(IEnumerable<IDomainEvent> domainEvents)
    {
        foreach (var domainEvent in domainEvents)
        {
            _domainEvents.Add(domainEvent);
        }
    }

    internal void ResetDomainEvents() =>
        _domainEvents.Clear();

    protected void AddDomainEvent(IDomainEvent domainEvent) =>
        _domainEvents.Add(domainEvent);

    protected void ClearDomainEvents() =>
        _domainEvents.Clear();
}

public abstract class DomainEntity<TId> : DomainEntity, IEntity<TId>
{
    public abstract TId Id { get; protected set; }
}
