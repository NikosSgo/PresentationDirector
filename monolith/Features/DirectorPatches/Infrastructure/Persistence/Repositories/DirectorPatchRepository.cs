using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Repositories;

public sealed class DirectorPatchRepository(
    DirectorPatchesDbContext dbContext
) : IDirectorPatchRepository
{
    public async Task<DirectorPatchModel?> GetByIdAsync(Guid patchId, CancellationToken ct) =>
        ToModel(await QueryPatches().FirstOrDefaultAsync(patch => patch.Id == patchId, ct));

    public async Task AddAsync(DirectorPatchModel patch, CancellationToken ct)
    {
        var entity = ToEntity(patch);
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
             INSERT INTO director_patches."Patches" (
                 "Id",
                 "ProjectId",
                 "Status",
                 "ExecutionId",
                 "CreatedAt",
                 "UpdatedAt"
             )
             VALUES (
                 {entity.Id},
                 {entity.ProjectId},
                 {entity.Status},
                 {entity.ExecutionId},
                 {entity.CreatedAt},
                 {entity.UpdatedAt}
             )
             """,
            ct);
        dbContext.EnqueueDomainEvents(patch.PullDomainEvents());
    }

    public async Task UpdateAsync(DirectorPatchModel patch, CancellationToken ct)
    {
        var entity = await QueryPatches(track: true)
            .FirstOrDefaultAsync(storedPatch => storedPatch.Id == patch.Id, ct);

        if (entity is null)
        {
            await AddAsync(patch, ct);
            return;
        }

        entity.ProjectId = patch.ProjectId;
        entity.Status = (int)patch.Status;
        entity.ExecutionId = patch.ExecutionId;
        entity.CreatedAt = patch.CreatedAt;
        entity.UpdatedAt = patch.UpdatedAt;
        SyncOperations(patch, entity);
        dbContext.EnqueueDomainEvents(patch.PullDomainEvents());
    }

    public void Remove(DirectorPatchModel patch) =>
        dbContext.Patches.Remove(ToEntity(patch));

    private IQueryable<DirectorPatchEntity> QueryPatches(bool track = false)
    {
        var query = dbContext.Patches.Include(patch => patch.Operations.OrderBy(operation => operation.SortOrder));
        return track ? query : query.AsNoTracking();
    }

    private static DirectorPatchModel? ToModel(DirectorPatchEntity? entity) =>
        entity is null
            ? null
            : DirectorPatchModel.Restore(
                entity.Id,
                entity.ProjectId,
                (DirectorPatchModel.PatchStatus)entity.Status,
                entity.ExecutionId,
                entity.CreatedAt,
                entity.UpdatedAt,
                entity.Operations.Select(operation => DirectorPatchOperationModel.Restore(
                    operation.Id,
                    operation.PatchId,
                    operation.SortOrder,
                    operation.OperationType,
                    operation.OperationVersion,
                    operation.PluginKey,
                    operation.PayloadJson,
                    operation.OutputsJson,
                    operation.CreatedAt,
                    operation.UpdatedAt)));

    private static DirectorPatchEntity ToEntity(DirectorPatchModel model)
    {
        var entity = new DirectorPatchEntity
        {
            Id = model.Id,
            ProjectId = model.ProjectId,
            Status = (int)model.Status,
            ExecutionId = model.ExecutionId,
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt
        };

        SyncOperations(model, entity);
        return entity;
    }

    private static void SyncOperations(DirectorPatchModel model, DirectorPatchEntity entity)
    {
        entity.Operations.Clear();

        var sortOrder = 0;
        foreach (var operation in model.Operations.OrderBy(operation => operation.SortOrder))
        {
            var entityOp = ToEntity(operation);
            entityOp.SortOrder = ++sortOrder;
            entity.Operations.Add(entityOp);
        }
    }

    private static DirectorPatchOperationEntity ToEntity(DirectorPatchOperationModel model) =>
        new()
        {
            Id = model.Id,
            PatchId = model.PatchId,
            SortOrder = model.SortOrder,
            OperationType = model.OperationType,
            OperationVersion = model.OperationVersion,
            PluginKey = model.PluginKey,
            PayloadJson = model.PayloadJson,
            OutputsJson = JsonSerializer.Serialize(model.Outputs),
            CreatedAt = model.CreatedAt,
            UpdatedAt = model.UpdatedAt
        };
}

public sealed class DirectorPatchReadQueries(
    DirectorPatchesDbContext dbContext
) : IDirectorPatchReadQueries
{
    public async Task<DirectorPatchDto?> GetByIdAsync(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var entity = await QueryPatches()
            .FirstOrDefaultAsync(patch => patch.ProjectId == projectId && patch.Id == patchId, ct);

        return entity is null ? null : ToDto(entity);
    }

    public async Task<IReadOnlyCollection<DirectorPatchDto>> ListByProjectAsync(Guid projectId, CancellationToken ct)
    {
        var patches = await QueryPatches()
            .Where(patch => patch.ProjectId == projectId)
            .OrderByDescending(patch => patch.CreatedAt)
            .ToListAsync(ct);

        return patches.Select(ToDto).ToArray();
    }

    public async Task<DirectorPatchSnapshotDto?> GetSnapshotAsync(Guid projectId, Guid patchId, CancellationToken ct)
    {
        var entity = await QueryPatches()
            .FirstOrDefaultAsync(patch => patch.ProjectId == projectId && patch.Id == patchId, ct);

        return entity is null ? null : ToSnapshotDto(entity);
    }

    private IQueryable<DirectorPatchEntity> QueryPatches() =>
        dbContext.Patches
            .AsNoTracking()
            .Include(patch => patch.Operations.OrderBy(operation => operation.SortOrder));

    private static DirectorPatchDto ToDto(DirectorPatchEntity entity) =>
        new()
        {
            PatchId = entity.Id,
            ProjectId = entity.ProjectId,
            Status = ((DirectorPatchModel.PatchStatus)entity.Status).ToString().ToLowerInvariant(),
            ExecutionId = entity.ExecutionId,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            Operations = entity.Operations.Select(ToDto).ToArray(),
            CanEdit = entity.Status == (int)DirectorPatchModel.PatchStatus.Draft
        };

    private static DirectorPatchSnapshotDto ToSnapshotDto(DirectorPatchEntity entity) =>
        new()
        {
            PatchId = entity.Id,
            ProjectId = entity.ProjectId,
            Status = ((DirectorPatchModel.PatchStatus)entity.Status).ToString().ToLowerInvariant(),
            ExecutionId = entity.ExecutionId,
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt,
            Operations = entity.Operations.Select(ToDto).ToArray(),
            CanEdit = entity.Status == (int)DirectorPatchModel.PatchStatus.Draft
        };

    private static DirectorPatchOperationDto ToDto(DirectorPatchOperationEntity entity) =>
        new()
        {
            PatchOperationId = entity.Id,
            SortOrder = entity.SortOrder,
            OperationType = entity.OperationType,
            OperationVersion = entity.OperationVersion,
            PluginKey = entity.PluginKey,
            PayloadJson = entity.PayloadJson,
            Outputs = string.IsNullOrWhiteSpace(entity.OutputsJson)
                ? new Dictionary<string, string>()
                : JsonSerializer.Deserialize<Dictionary<string, string>>(entity.OutputsJson) ?? new Dictionary<string, string>(),
            CreatedAt = entity.CreatedAt,
            UpdatedAt = entity.UpdatedAt
        };
}
