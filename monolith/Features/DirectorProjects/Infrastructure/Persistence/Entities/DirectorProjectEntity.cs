namespace LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Entities;

public sealed class DirectorProjectEntity
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string? Description { get; set; }
    public Guid? CreatedByUserId { get; set; }
    public int CanvasWidth { get; set; }
    public int CanvasHeight { get; set; }
    public double FrameRate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<DirectorAssetEntity> Assets { get; set; } = [];
}

public sealed class DirectorAssetEntity
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public DirectorProjectEntity? Project { get; set; }
    public string Name { get; set; } = string.Empty;
    public string OriginalFileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public string StorageKey { get; set; } = string.Empty;
    public string? Checksum { get; set; }
    public long SizeBytes { get; set; }
    public string? MetadataJson { get; set; }
    public int Status { get; set; }
    public string? ProbeError { get; set; }
    public double? DurationSeconds { get; set; }
    public int? Width { get; set; }
    public int? Height { get; set; }
    public double? FrameRate { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
