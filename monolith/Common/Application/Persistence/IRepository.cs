using LooselyCoupledMonolith.Common.Domain;

namespace LooselyCoupledMonolith.Common.Application.Persistence;

public interface IRepository<TAggregate, in TId> : IWriteRepository<TAggregate, TId>
    where TAggregate : class, IAggregateRoot;
