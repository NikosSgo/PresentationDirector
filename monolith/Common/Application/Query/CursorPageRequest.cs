namespace LooselyCoupledMonolith.Common.Application.Query;

public class CursorPageRequest
{
    public const int DefaultLimit = 30;
    public const int MaxLimit = 100;

    private int _limit = DefaultLimit;

    public string? Cursor { get; set; }

    public int Limit
    {
        get => _limit;
        set => _limit = value switch
        {
            < 1 => DefaultLimit,
            > MaxLimit => MaxLimit,
            _ => value
        };
    }
}
