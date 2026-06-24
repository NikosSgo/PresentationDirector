namespace LooselyCoupledMonolith.Features.DirectorProjects.Contracts;

public sealed record DirectorProjectSnapshotRequest(Guid ProjectId);

public sealed record DirectorAssetSnapshotRequest(Guid ProjectId, Guid AssetId);

public sealed record DirectorProjectAssetsRequest(Guid ProjectId);

public sealed record DirectorProjectSnapshotResponse(
    Guid ProjectId,
    string Name,
    string? Description,
    Guid? CreatedByUserId,
    int CanvasWidth,
    int CanvasHeight,
    double FrameRate,
    DateTime CreatedAt,
    DateTime UpdatedAt,
    IReadOnlyCollection<DirectorAssetSnapshotResponse> Assets);

public sealed record DirectorAssetSnapshotResponse(
    Guid AssetId,
    Guid ProjectId,
    string Name,
    string OriginalFileName,
    string ContentType,
    string StorageKey,
    string? Checksum,
    long SizeBytes,
    string? MetadataJson,
    string Status,
    string? ProbeError,
    double? DurationSeconds,
    int? Width,
    int? Height,
    double? FrameRate,
    DateTime CreatedAt,
    DateTime UpdatedAt);
