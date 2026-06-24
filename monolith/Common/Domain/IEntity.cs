namespace LooselyCoupledMonolith.Common.Domain;

public interface IEntity<out TId>
{
    TId Id { get; }
}
