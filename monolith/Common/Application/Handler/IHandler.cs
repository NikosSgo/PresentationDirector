


namespace LooselyCoupledMonolith.Common.Application.Handler  ;

public interface IHandler<in T, TR>
    where T: class
{
    Task<TR> Handle(T query, CancellationToken ct);
}
