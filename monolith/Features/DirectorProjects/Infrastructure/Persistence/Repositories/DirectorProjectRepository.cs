using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Domain.Aggregates;
using LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorProjects.Infrastructure.Persistence.Repositories;

public interface IDirectorProjectRepository
{
    Task<DirectorProjectModel?> GetByIdAsync(Guid id, CancellationToken ct);
    Task AddAsync(DirectorProjectModel project, CancellationToken ct);
    Task AddAssetAsync(DirectorAssetModel asset, CancellationToken ct);
    Task DeleteAssetAsync(Guid projectId, Guid assetId, CancellationToken ct);
    Task TouchAsync(Guid projectId, DateTime updatedAt, CancellationToken ct);
    Task UpdateAsync(DirectorProjectModel project, CancellationToken ct);
    void Remove(DirectorProjectModel project);
}

public sealed class DirectorProjectRepository(
    DirectorProjectsDbContext dbContext
) : IDirectorProjectRepository
{
    public async Task<DirectorProjectModel?> GetByIdAsync(Guid id, CancellationToken ct) =>
        ToModel(await QueryProjects().FirstOrDefaultAsync(project => project.Id == id, ct));

    public async Task AddAsync(DirectorProjectModel project, CancellationToken ct)
    {
        var entity = ToEntity(project);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
             $"""
              INSERT INTO director_projects."Projects" (
                  "Id",
                  "Name",
                  "Description",
                  "CreatedByUserId",
                  "CanvasWidth",
                  "CanvasHeight",
                  "FrameRate",
                  "CreatedAt",
                  "UpdatedAt"
              )
              VALUES (
                  {entity.Id},
                  {entity.Name},
                  {entity.Description},
                  {entity.CreatedByUserId},
                  {entity.CanvasWidth},
                  {entity.CanvasHeight},
                  {entity.FrameRate},
                  {entity.CreatedAt},
                  {entity.UpdatedAt}
              )
              """,
            ct);
        dbContext.EnqueueDomainEvents(project.PullDomainEvents());
    }

    public async Task AddAssetAsync(DirectorAssetModel asset, CancellationToken ct)
    {
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO director_projects."Assets" (
                 "Id",
                 "ProjectId",
                 "Name",
                 "OriginalFileName",
                 "ContentType",
                 "StorageKey",
                 "Checksum",
                 "SizeBytes",
                 "MetadataJson",
                 "Status",
                 "ProbeError",
                 "DurationSeconds",
                 "Width",
                 "Height",
                 "FrameRate",
                 "CreatedAt",
                 "UpdatedAt"
             )
             VALUES (
                 {asset.Id},
                 {asset.ProjectId},
                 {asset.Name},
                 {asset.OriginalFileName},
                 {asset.ContentType},
                 {asset.StorageKey},
                 {asset.Checksum},
                 {asset.SizeBytes},
                 CAST({asset.MetadataJson} AS jsonb),
                 {(int)asset.Status},
                 {asset.ProbeError},
                 {asset.DurationSeconds},
                 {asset.Width},
                 {asset.Height},
                 {asset.FrameRate},
                 {asset.CreatedAt},
                 {asset.UpdatedAt}
             )
             """,
            ct);
    }

    public Task TouchAsync(Guid projectId, DateTime updatedAt, CancellationToken ct) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
             UPDATE director_projects."Projects"
             SET "UpdatedAt" = {updatedAt}
             WHERE "Id" = {projectId}
             """,
            ct);

    public Task DeleteAssetAsync(Guid projectId, Guid assetId, CancellationToken ct) =>
        dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
             DELETE FROM director_projects."Assets"
             WHERE "ProjectId" = {projectId}
               AND "Id" = {assetId}
             """,
            ct);

    public async Task UpdateAsync(DirectorProjectModel project, CancellationToken ct)
    {
        var exists = await dbContext.Projects.AnyAsync(storedProject => storedProject.Id == project.Id, ct);
        if (!exists)
        {
            await AddAsync(project, ct);
            return;
        }

        await dbContext.Database.ExecuteSqlInterpolatedAsync(
             $"""
              UPDATE director_projects."Projects"
              SET "Name" = {project.Name},
                  "Description" = {project.Description},
                  "CreatedByUserId" = {project.CreatedByUserId},
                  "CanvasWidth" = {project.CanvasWidth},
                  "CanvasHeight" = {project.CanvasHeight},
                  "FrameRate" = {project.FrameRate},
                  "CreatedAt" = {project.CreatedAt},
                  "UpdatedAt" = {project.UpdatedAt}
              WHERE "Id" = {project.Id}
              """,
            ct);

        foreach (var asset in project.Assets)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                 UPDATE director_projects."Assets"
                 SET "ProjectId" = {asset.ProjectId},
                     "Name" = {asset.Name},
                     "OriginalFileName" = {asset.OriginalFileName},
                     "ContentType" = {asset.ContentType},
                     "StorageKey" = {asset.StorageKey},
                     "Checksum" = {asset.Checksum},
                     "SizeBytes" = {asset.SizeBytes},
                     "MetadataJson" = CAST({asset.MetadataJson} AS jsonb),
                     "Status" = {(int)asset.Status},
                     "ProbeError" = {asset.ProbeError},
                     "DurationSeconds" = {asset.DurationSeconds},
                     "Width" = {asset.Width},
                     "Height" = {asset.Height},
                     "FrameRate" = {asset.FrameRate},
                     "CreatedAt" = {asset.CreatedAt},
                     "UpdatedAt" = {asset.UpdatedAt}
                 WHERE "ProjectId" = {project.Id}
                   AND "Id" = {asset.Id}
                 """,
                ct);
        }

        dbContext.EnqueueDomainEvents(project.PullDomainEvents());
    }

    public void Remove(DirectorProjectModel project)
    {
        dbContext.Projects.Remove(ToEntity(project));
    }

    private IQueryable<DirectorProjectEntity> QueryProjects(bool track = false)
    {
        var query = dbContext.Projects.Include(project => project.Assets);
        return track ? query : query.AsNoTracking();
    }

    private static DirectorProjectModel? ToModel(DirectorProjectEntity? entity) =>
        entity is null
            ? null
            : DirectorProjectModel.Restore(
                entity.Id,
                entity.Name,
                entity.Description,
                entity.CreatedByUserId,
                entity.CanvasWidth,
                entity.CanvasHeight,
                entity.FrameRate,
                entity.CreatedAt,
                entity.UpdatedAt,
                entity.Assets.Select(asset => DirectorAssetModel.Restore(
                    asset.Id,
                    asset.ProjectId,
                    asset.Name,
                    asset.OriginalFileName,
                    asset.ContentType,
                    asset.StorageKey,
                    asset.Checksum,
                    asset.SizeBytes,
                    asset.MetadataJson,
                    (DirectorAssetStatus)asset.Status,
                    asset.ProbeError,
                    asset.DurationSeconds,
                    asset.Width,
                    asset.Height,
                    asset.FrameRate,
                    asset.CreatedAt,
                    asset.UpdatedAt)));

    private static DirectorProjectEntity ToEntity(DirectorProjectModel model)
    {
        var entity = new DirectorProjectEntity
        {
            Id = model.Id,
            Name = model.Name,
            Description = model.Description,
            CreatedByUserId = model.CreatedByUserId,
            CanvasWidth = model.CanvasWidth,
            CanvasHeight = model.CanvasHeight,
            FrameRate = model.FrameRate,
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt
        };

        SyncAssets(model, entity);
        return entity;
    }

    private static void SyncAssets(DirectorProjectModel model, DirectorProjectEntity entity)
    {
        var assets = model.Assets.ToDictionary(asset => asset.Id);

        foreach (var assetEntity in entity.Assets.ToArray())
        {
            if (!assets.ContainsKey(assetEntity.Id))
            {
                entity.Assets.Remove(assetEntity);
            }
        }

        foreach (var asset in assets.Values)
        {
            var assetEntity = entity.Assets.FirstOrDefault(existing => existing.Id == asset.Id);

            if (assetEntity is null)
            {
                entity.Assets.Add(ToEntity(asset));
                continue;
            }

            assetEntity.ProjectId = asset.ProjectId;
            assetEntity.Name = asset.Name;
            assetEntity.OriginalFileName = asset.OriginalFileName;
            assetEntity.ContentType = asset.ContentType;
            assetEntity.StorageKey = asset.StorageKey;
            assetEntity.Checksum = asset.Checksum;
            assetEntity.SizeBytes = asset.SizeBytes;
            assetEntity.MetadataJson = asset.MetadataJson;
            assetEntity.Status = (int)asset.Status;
            assetEntity.ProbeError = asset.ProbeError;
            assetEntity.DurationSeconds = asset.DurationSeconds;
            assetEntity.Width = asset.Width;
            assetEntity.Height = asset.Height;
            assetEntity.FrameRate = asset.FrameRate;
            assetEntity.CreatedAt = asset.CreatedAt;
            assetEntity.UpdatedAt = asset.UpdatedAt;
        }
    }

    private static DirectorAssetEntity ToEntity(DirectorAssetModel model) =>
        new()
        {
            Id = model.Id,
            ProjectId = model.ProjectId,
            Name = model.Name,
            OriginalFileName = model.OriginalFileName,
            ContentType = model.ContentType,
            StorageKey = model.StorageKey,
            Checksum = model.Checksum,
            SizeBytes = model.SizeBytes,
            MetadataJson = model.MetadataJson,
            Status = (int)model.Status,
            ProbeError = model.ProbeError,
            DurationSeconds = model.DurationSeconds,
            Width = model.Width,
            Height = model.Height,
            FrameRate = model.FrameRate,
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt
        };
}

public sealed class DirectorProjectReadQueries(
    DirectorProjectsDbContext dbContext
) : IDirectorProjectReadQueries
{
    public async Task<IReadOnlyCollection<DirectorProjectDto>> ListAsync(Guid? userId, CancellationToken ct)
    {
        var query = dbContext.Projects
            .AsNoTracking()
            .Include(project => project.Assets)
            .AsQueryable();

        if (userId.HasValue)
        {
            query = query.Where(project => project.CreatedByUserId == userId.Value);
        }

        var projects = await query
            .OrderByDescending(project => project.UpdatedAt)
            .ThenByDescending(project => project.CreatedAt)
            .ToListAsync(ct);

        return projects.Select(ToDto).ToArray();
    }

    public async Task<DirectorProjectDto?> GetByIdAsync(Guid projectId, CancellationToken ct)
    {
        var entity = await dbContext.Projects
            .AsNoTracking()
            .Include(project => project.Assets)
            .FirstOrDefaultAsync(project => project.Id == projectId, ct);

        return entity is null ? null : ToDto(entity);
    }

    public async Task<IReadOnlyCollection<DirectorAssetDto>> GetAssetsAsync(Guid projectId, CancellationToken ct)
    {
        var assets = await dbContext.Assets
            .AsNoTracking()
            .Where(asset => asset.ProjectId == projectId)
            .OrderBy(asset => asset.CreatedAt)
            .ToListAsync(ct);

        return assets.Select(ToDto).ToArray();
    }

    public async Task<DirectorAssetDto?> GetAssetAsync(Guid projectId, Guid assetId, CancellationToken ct)
    {
        var asset = await dbContext.Assets
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.ProjectId == projectId && item.Id == assetId, ct);

        return asset is null ? null : ToDto(asset);
    }

    public async Task<bool> IsProjectOwnerAsync(Guid projectId, Guid userId, CancellationToken ct)
    {
        var ownerId = await dbContext.Projects
            .AsNoTracking()
            .Where(project => project.Id == projectId)
            .Select(project => project.CreatedByUserId)
            .FirstOrDefaultAsync(ct);

        return ownerId == userId;
    }

    private static DirectorProjectDto ToDto(DirectorProjectEntity entity) =>
        new()
        {
            ProjectId = entity.Id,
            Name = entity.Name,
            Description = entity.Description,
            CreatedByUserId = entity.CreatedByUserId,
            CanvasWidth = entity.CanvasWidth,
            CanvasHeight = entity.CanvasHeight,
            FrameRate = entity.FrameRate,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            Assets = entity.Assets.Select(ToDto).ToArray()
        };

    private static DirectorAssetDto ToDto(DirectorAssetEntity entity) =>
        new()
        {
            AssetId = entity.Id,
            ProjectId = entity.ProjectId,
            Name = entity.Name,
            OriginalFileName = entity.OriginalFileName,
            ContentType = entity.ContentType,
            StorageKey = entity.StorageKey,
            Checksum = entity.Checksum,
            SizeBytes = entity.SizeBytes,
            MetadataJson = entity.MetadataJson,
            Status = ((DirectorAssetStatus)entity.Status).ToString().ToLowerInvariant(),
            ProbeError = entity.ProbeError,
            DurationSeconds = entity.DurationSeconds,
            Width = entity.Width,
            Height = entity.Height,
            FrameRate = entity.FrameRate,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };
}
