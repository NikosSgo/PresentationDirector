namespace LooselyCoupledMonolith.Common.Application.Query;

public sealed class DateRange
{
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }

    public bool IsEmpty => From is null && To is null;
}
