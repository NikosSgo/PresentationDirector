namespace LooselyCoupledMonolith.Common.Application.Dto;

public class CursorPageResult<T>
{
    public required IReadOnlyList<T> Items { get; init; }
    public string? NextCursor { get; init; }
    public string? PreviousCursor { get; init; }
    public int Limit { get; init; }
    public bool HasNextPage => !string.IsNullOrWhiteSpace(NextCursor);
    public bool HasPreviousPage => !string.IsNullOrWhiteSpace(PreviousCursor);
}
