using System.ComponentModel.DataAnnotations;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Presentation.Dto;

public sealed class CreateProjectRequest
{
    public required string Name { get; set; }
    public string? Description { get; set; }
    [Range(1, 7680)] public int CanvasWidth { get; set; } = 1920;
    [Range(1, 4320)] public int CanvasHeight { get; set; } = 1080;
    [Range(1, 120)] public double FrameRate { get; set; } = 30.0;
}

public sealed class CreateProjectResponse
{
    public Guid ProjectId { get; set; }
    public required string Url { get; set; }
}

public sealed class UpdateCanvasRequest
{
    [Range(1, 7680)] public int CanvasWidth { get; init; }
    [Range(1, 4320)] public int CanvasHeight { get; init; }
    [Range(1, 120)] public double FrameRate { get; init; }
}

public sealed class UploadAssetRequest
{
    public required IFormFile File { get; set; }
    public string? Name { get; set; }
    public string? MetadataJson { get; set; }
    public string? ContentType { get; set; }
}

public sealed class UploadAssetResponse
{
    public Guid AssetId { get; set; }
}

public sealed class RenameAssetRequest
{
    public required string Name { get; set; }
}

public sealed class ReplaceAssetRequest
{
    public required IFormFile File { get; set; }
    public string? ContentType { get; set; }
}

public sealed class SetAssetTagsRequest
{
    public required IReadOnlyCollection<string> Tags { get; set; }
}

public sealed class ImportAssetFromUrlRequest
{
    public required string Url { get; set; }
    public string? Name { get; set; }
}

/// <summary>
/// Register a file already uploaded to MinIO as a project asset (no re-upload).
/// Used by plugin workers (remotion-renderer) to expose generated artifacts as reusable assets.
/// </summary>
public sealed class RegisterAssetFromStorageRequest
{
    public required string Name { get; set; }
    public required string OriginalFileName { get; set; }
    public required string ContentType { get; set; }
    public required string StorageKey { get; set; }
    public string? MetadataJson { get; set; }
}

public sealed class DirectorProjectResponse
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
    public IReadOnlyCollection<DirectorAssetResponse> Assets { get; set; } = [];
}

public sealed class DirectorAssetResponse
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
