namespace LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;

public class DirectorProjectDto
{
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public int CanvasWidth { get; set; }
    public int CanvasHeight { get; set; }
    public double FrameRate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public IReadOnlyCollection<DirectorAssetDto> Assets { get; set; } = [];
}

public sealed class DirectorProjectSnapshotDto : DirectorProjectDto
{
}

public class DirectorAssetDto
{
    public Guid AssetId { get; set; }
    public Guid ProjectId { get; set; }
    public required string Name { get; set; }
    public required string OriginalFileName { get; set; }
    public required string ContentType { get; set; }
    public required string StorageKey { get; set; }
    public string? Checksum { get; set; }
    public long SizeBytes { get; set; }
    public string? MetadataJson { get; set; }
    public required string Status { get; set; }
    public string? ProbeError { get; set; }
    public double? DurationSeconds { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public double? FrameRate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public sealed class DirectorAssetSnapshotDto : DirectorAssetDto
{
}

public sealed class DirectorAssetDownloadResult
{
    public required Stream Content { get; init; }
    public required string ContentType { get; init; }
    public required string FileName { get; init; }
}
