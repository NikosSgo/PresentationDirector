using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorProjects.Contracts;
using LooselyCoupledMonolith.Features.DirectorProjects.Domain.Aggregates;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Application;

internal static class DirectorProjectsContractConversions
{
    public static DirectorProjectDto ToDto(this DirectorProjectModel project) =>
        new()
        {
            ProjectId = project.Id,
            Name = project.Name,
            Description = project.Description,
            CreatedByUserId = project.CreatedByUserId,
            CanvasWidth = project.CanvasWidth,
            CanvasHeight = project.CanvasHeight,
            FrameRate = project.FrameRate,
            CreatedAt = project.CreatedAt,
            UpdatedAt = project.UpdatedAt,
            Assets = project.Assets.Select(asset => asset.ToDto()).ToArray()
        };

    public static DirectorAssetDto ToDto(this DirectorAssetModel asset) =>
        new()
        {
            AssetId = asset.Id,
            ProjectId = asset.ProjectId,
            Name = asset.Name,
            OriginalFileName = asset.OriginalFileName,
            ContentType = asset.ContentType,
            StorageKey = asset.StorageKey,
            Checksum = asset.Checksum,
            SizeBytes = asset.SizeBytes,
            MetadataJson = asset.MetadataJson,
            Status = asset.Status.ToString().ToLowerInvariant(),
            ProbeError = asset.ProbeError,
            DurationSeconds = asset.DurationSeconds,
            Width = asset.Width,
            Height = asset.Height,
            FrameRate = asset.FrameRate,
            CreatedAt = asset.CreatedAt,
            UpdatedAt = asset.UpdatedAt
        };

    public static DirectorProjectSnapshotDto ToSnapshotDto(this DirectorProjectModel project) =>
        new()
        {
            ProjectId = project.Id,
            Name = project.Name,
            Description = project.Description,
            CreatedByUserId = project.CreatedByUserId,
            CanvasWidth = project.CanvasWidth,
            CanvasHeight = project.CanvasHeight,
            FrameRate = project.FrameRate,
            CreatedAt = project.CreatedAt,
            UpdatedAt = project.UpdatedAt,
            Assets = project.Assets.Select(asset => asset.ToDto()).ToArray()
        };

    public static DirectorAssetSnapshotDto ToSnapshotDto(this DirectorAssetModel asset) =>
        new()
        {
            AssetId = asset.Id,
            ProjectId = asset.ProjectId,
            Name = asset.Name,
            OriginalFileName = asset.OriginalFileName,
            ContentType = asset.ContentType,
            StorageKey = asset.StorageKey,
            Checksum = asset.Checksum,
            SizeBytes = asset.SizeBytes,
            MetadataJson = asset.MetadataJson,
            Status = asset.Status.ToString().ToLowerInvariant(),
            ProbeError = asset.ProbeError,
            DurationSeconds = asset.DurationSeconds,
            Width = asset.Width,
            Height = asset.Height,
            FrameRate = asset.FrameRate,
            CreatedAt = asset.CreatedAt,
            UpdatedAt = asset.UpdatedAt
        };

    public static DirectorProjectSnapshotResponse ToContract(this DirectorProjectSnapshotDto dto) =>
        new(
            dto.ProjectId,
            dto.Name,
            dto.Description,
            dto.CreatedByUserId,
            dto.CanvasWidth,
            dto.CanvasHeight,
            dto.FrameRate,
            dto.CreatedAt,
            dto.UpdatedAt,
            dto.Assets.Select(asset => asset.ToContract()).ToArray());

    public static DirectorAssetSnapshotResponse ToContract(this DirectorAssetDto dto) =>
        new(
            dto.AssetId,
            dto.ProjectId,
            dto.Name,
            dto.OriginalFileName,
            dto.ContentType,
            dto.StorageKey,
            dto.Checksum,
            dto.SizeBytes,
            dto.MetadataJson,
            dto.Status,
            dto.ProbeError,
            dto.DurationSeconds,
            dto.Width,
            dto.Height,
            dto.FrameRate,
            dto.CreatedAt,
            dto.UpdatedAt);

    public static DirectorAssetSnapshotResponse ToContract(this DirectorAssetSnapshotDto dto) =>
        new(
            dto.AssetId,
            dto.ProjectId,
            dto.Name,
            dto.OriginalFileName,
            dto.ContentType,
            dto.StorageKey,
            dto.Checksum,
            dto.SizeBytes,
            dto.MetadataJson,
            dto.Status,
            dto.ProbeError,
            dto.DurationSeconds,
            dto.Width,
            dto.Height,
            dto.FrameRate,
            dto.CreatedAt,
            dto.UpdatedAt);
}
