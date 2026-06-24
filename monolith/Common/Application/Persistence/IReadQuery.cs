namespace LooselyCoupledMonolith.Common.Application.Persistence;

public interface IReadQuery<in TQuery, TResult>
{
    Task<TResult> ExecuteAsync(TQuery query, CancellationToken ct);
}
