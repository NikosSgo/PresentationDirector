namespace LooselyCoupledMonolith.Features.DirectorFile.Models;

public sealed record StoredFileInfo
{
    public required string StorageKey { get; init; }
    public required string Name { get; init; }
    public string? Checksum { get; init; }
    public long SizeBytes { get; init; }
    public string ContentType { get; init; } = "application/octet-stream";
    public double? DurationSeconds { get; init; }
    public int? Width { get; init; }
    public int? Height { get; init; }
    public string? ProbeError { get; init; }
}
