using FluentResults;
using LooselyCoupledMonolith.Common.Application;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorPatches.Application;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorPatches.Domain.Aggregates;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorPatches.Infrastructure.Persistence.Repositories;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorRegistry.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;

public sealed class CreatePatchCommand
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class CreatePatchHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchRepository patchRepository,
    IDirectorPatchesUnitOfWork unitOfWork
) : IHandler<CreatePatchCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(CreatePatchCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patch = DirectorPatchModel.Create(command.ProjectId);

        await using var scope = await unitOfWork.BeginAsync(ct);
        await patchRepository.AddAsync(patch, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(patch.Id);
    }
}

public sealed class GetPatchQuery
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetPatchHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchReadQueries patchReadQueries
) : IHandler<GetPatchQuery, Result<DirectorPatchDto>>
{
    public async Task<Result<DirectorPatchDto>> Handle(GetPatchQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patch = await patchReadQueries.GetByIdAsync(query.ProjectId, query.PatchId, ct);
        return patch is null ? Result.Fail("Patch not found") : Result.Ok(patch);
    }
}

public sealed class ListPatchesQuery
{
    public Guid ProjectId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ListPatchesHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchReadQueries patchReadQueries
) : IHandler<ListPatchesQuery, Result<IReadOnlyCollection<DirectorPatchDto>>>
{
    public async Task<Result<IReadOnlyCollection<DirectorPatchDto>>> Handle(ListPatchesQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patches = await patchReadQueries.ListByProjectAsync(query.ProjectId, ct);
        return Result.Ok(patches);
    }
}

public sealed class GetPatchSnapshotQuery
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class GetPatchSnapshotHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchReadQueries patchReadQueries
) : IHandler<GetPatchSnapshotQuery, Result<DirectorPatchSnapshotDto>>
{
    public async Task<Result<DirectorPatchSnapshotDto>> Handle(GetPatchSnapshotQuery query, CancellationToken ct)
    {
        if (query.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(query.ProjectId, query.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patch = await patchReadQueries.GetSnapshotAsync(query.ProjectId, query.PatchId, ct);
        return patch is null ? Result.Fail("Patch not found") : Result.Ok(patch);
    }
}

public sealed class AddPatchOperationCommand
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public required string OperationType { get; init; }
    public int OperationVersion { get; init; } = 1;
    public string? PluginKey { get; init; }
    public required string PayloadJson { get; init; }
    public IReadOnlyDictionary<string, string>? Outputs { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class AddPatchOperationHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchRepository patchRepository,
    DirectorRegistryDbContext registryDbContext,
    IDirectorPatchesUnitOfWork unitOfWork
) : IHandler<AddPatchOperationCommand, Result>
{
    public async Task<Result> Handle(AddPatchOperationCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patch = await patchRepository.GetByIdAsync(command.PatchId, ct);
        if (patch is null || patch.ProjectId != command.ProjectId)
        {
            return Result.Fail("Patch not found");
        }

        if (await registryDbContext.OperationDefinitions.FirstOrDefaultAsync(op => 
            op.OperationType == command.OperationType && 
            op.Version == command.OperationVersion && 
            (command.PluginKey == null ? op.PluginKey == null : op.PluginKey == command.PluginKey), ct) is null)
        {
            return Result.Fail("Operation is not registered");
        }

        var payloadValidation = await DirectorPatchPayloadValidation.ValidateAsync(
            command.ProjectId,
            command.OperationType,
            command.PayloadJson,
            projectReadQueries,
            ct);
        if (payloadValidation.IsFailed)
        {
            return payloadValidation;
        }

        try
        {
            patch.AddOperation(
                command.OperationType,
                command.OperationVersion,
                command.PluginKey,
                command.PayloadJson,
                command.Outputs);
        }
        catch (Exception ex)
        {
            return Result.Fail(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await patchRepository.UpdateAsync(patch, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

public sealed class RemovePatchOperationCommand
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid? PatchOperationId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class RemovePatchOperationHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchRepository patchRepository,
    IDirectorPatchesUnitOfWork unitOfWork
) : IHandler<RemovePatchOperationCommand, Result>
{
    public async Task<Result> Handle(RemovePatchOperationCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail("Project not found");
        }

        var patch = await patchRepository.GetByIdAsync(command.PatchId, ct);
        if (patch is null || patch.ProjectId != command.ProjectId)
        {
            return Result.Fail("Patch not found");
        }

        try
        {
            if (command.PatchOperationId is null)
            {
                patch.RemoveLastOperation();
            }
            else
            {
                patch.RemoveOperation(command.PatchOperationId);
            }
        }
        catch (Exception ex)
        {
            return Result.Fail(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await patchRepository.UpdateAsync(patch, ct);
        await scope.CommitAsync(ct);

        return Result.Ok();
    }
}

public sealed class ValidatePatchCommand
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class ValidatePatchHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchRepository patchRepository,
    DirectorRegistryDbContext registryDbContext,
    IDirectorPatchesUnitOfWork unitOfWork
) : IHandler<ValidatePatchCommand, Result<DirectorPatchSnapshotDto>>
{
    public async Task<Result<DirectorPatchSnapshotDto>> Handle(ValidatePatchCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Project not found");
        }

        var patch = await patchRepository.GetByIdAsync(command.PatchId, ct);
        if (patch is null || patch.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Patch not found");
        }

        if (patch.Operations.Count == 0)
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Patch has no operations");
        }

        foreach (var operation in patch.Operations)
        {
            if (await registryDbContext.OperationDefinitions.FirstOrDefaultAsync(op => 
                op.OperationType == operation.OperationType && 
                op.Version == operation.OperationVersion && 
                (operation.PluginKey == null ? op.PluginKey == null : op.PluginKey == operation.PluginKey), ct) is null)
            {
                return Result.Fail<DirectorPatchSnapshotDto>($"Operation '{operation.OperationType}' is not registered");
            }

            var payloadValidation = await DirectorPatchPayloadValidation.ValidateAsync(
                command.ProjectId,
                operation.OperationType,
                operation.PayloadJson,
                projectReadQueries,
                ct);
            if (payloadValidation.IsFailed)
            {
                return Result.Fail<DirectorPatchSnapshotDto>(payloadValidation.Errors);
            }
        }

        try
        {
            patch.Validate();
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorPatchSnapshotDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await patchRepository.UpdateAsync(patch, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(patch.ToSnapshotDto());
    }
}

public sealed class SubmitPatchCommand
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class SubmitPatchHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchRepository patchRepository,
    DirectorRegistryDbContext registryDbContext,
    IDirectorPatchesUnitOfWork unitOfWork
) : IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>>
{
    public async Task<Result<DirectorPatchSnapshotDto>> Handle(SubmitPatchCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Project not found");
        }

        var patch = await patchRepository.GetByIdAsync(command.PatchId, ct);
        if (patch is null || patch.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Patch not found");
        }

        if (patch.Operations.Count == 0)
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Patch has no operations");
        }

        foreach (var operation in patch.Operations)
        {
            if (await registryDbContext.OperationDefinitions.FirstOrDefaultAsync(op => 
                op.OperationType == operation.OperationType && 
                op.Version == operation.OperationVersion && 
                (operation.PluginKey == null ? op.PluginKey == null : op.PluginKey == operation.PluginKey), ct) is null)
            {
                return Result.Fail<DirectorPatchSnapshotDto>($"Operation '{operation.OperationType}' is not registered");
            }

            var payloadValidation = await DirectorPatchPayloadValidation.ValidateAsync(
                command.ProjectId,
                operation.OperationType,
                operation.PayloadJson,
                projectReadQueries,
                ct);
            if (payloadValidation.IsFailed)
            {
                return Result.Fail<DirectorPatchSnapshotDto>(payloadValidation.Errors);
            }
        }

        try
        {
            patch.Submit();
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorPatchSnapshotDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await patchRepository.UpdateAsync(patch, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(patch.ToSnapshotDto());
    }
}

internal static class DirectorPatchPayloadValidation
{
    public static async Task<Result> ValidateAsync(
        Guid projectId,
        string operationType,
        string payloadJson,
        IDirectorProjectReadQueries projectReadQueries,
        CancellationToken ct)
    {
        JsonElement payload;
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return Result.Fail("Operation payload must be a JSON object");
            }

            payload = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Result.Fail("Operation payload JSON is invalid");
        }

        var errors = operationType switch
        {
            "add-asset-to-timeline" => ValidateAddAssetToTimeline(payload),
            "trim-clip" => ValidateTrimClip(payload),
            "move-clip" => ValidateMoveClip(payload),
            "remove-clip" => ValidateTargetOperation(payload),
            "render-preview" => [],
            "export-video" => ValidateExportVideo(payload),
            // Track operations
            "add-track" => ValidateAddTrack(payload),
            "update-track" => [],
            "remove-track" => ValidateRemoveTrack(payload),
            "reorder-track" => ValidateReorderTrack(payload),
            // Extended clip operations
            "split-clip" => ValidateSplitClip(payload),
            "merge-clips" => ValidateMergeClips(payload),
            "set-clip-speed" => ValidateSetClipParam(payload, "speed", 0.01, 100),
            "set-clip-volume" => ValidateSetClipParam(payload, "volume", 0, 10),
            "set-clip-transform" => [],
            "set-clip-enabled" => ValidateSetClipEnabled(payload),
            "set-clip-motion-blur" => ValidateSetClipParam(payload, "amount", 0, 1),
            "set-clip-fade" => ValidateSetClipFade(payload),
            // Keyframe operations
            "add-keyframe" => ValidateAddKeyframe(payload),
            "remove-keyframe" => ValidateTargetOperation(payload),
            // High-level camera move (zoom/pan numbers are optional, defaulted)
            "add-ken-burns" => ValidateTargetOperation(payload),
            // Deterministic VLM camera: requires a target clip; bbox validated in the worker
            "add-focus-region" => ValidateTargetOperation(payload),
            // Spotlight (focus-blur) effect
            "add-spotlight" => ValidateAddSpotlight(payload),
            "remove-spotlight" => ValidateTargetOperation(payload),
            // Text overlay
            "add-text" => ValidateAddText(payload),
            "remove-text" => ValidateRemoveText(payload),
            // Transition operations
            "add-transition" => ValidateAddTransition(payload),
            "update-transition" => ValidateUpdateTransition(payload),
            "remove-transition" => ValidateRemoveTransition(payload),
            // Marker / Work area operations
            "add-marker" => ValidateAddMarker(payload),
            "remove-marker" => ValidateRemoveMarker(payload),
            "set-work-area" => ValidateSetWorkArea(payload),
            _ => []
        };

        if (errors.Count > 0)
        {
            return Result.Fail(errors);
        }

        var assetId = TryGetGuid(payload, "assetId");
        if (assetId is not null && await projectReadQueries.GetAssetAsync(projectId, assetId.Value, ct) is null)
        {
            return Result.Fail("Operation references an asset that does not exist in this project");
        }

        return Result.Ok();
    }

    private static List<string> ValidateAddAssetToTimeline(JsonElement payload)
    {
        var errors = new List<string>();
        RequireGuid(payload, "assetId", errors);
        RequireNonNegativeNumber(payload, "trackIndex", errors);
        RequireNonNegativeNumber(payload, "startSeconds", errors);
        RequireNonNegativeNumber(payload, "sourceInSeconds", errors);
        RequirePositiveNumber(payload, "durationSeconds", errors);
        return errors;
    }

    private static List<string> ValidateTrimClip(JsonElement payload)
    {
        var errors = new List<string>();
        RequireGuid(payload, "assetId", errors);
        RequireNonNegativeNumber(payload, "sourceInSeconds", errors);
        RequirePositiveNumber(payload, "durationSeconds", errors);
        return errors;
    }

    private static List<string> ValidateMoveClip(JsonElement payload)
    {
        var errors = ValidateTargetOperation(payload);
        RequireNonNegativeNumber(payload, "trackIndex", errors);
        RequireNonNegativeNumber(payload, "startSeconds", errors);
        return errors;
    }

    private static List<string> ValidateTargetOperation(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "targetOperationId", errors);
        return errors;
    }

    private static List<string> ValidateExportVideo(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "format", errors);
        RequireString(payload, "preset", errors);
        return errors;
    }

    private static void RequireGuid(JsonElement payload, string propertyName, List<string> errors)
    {
        if (TryGetGuid(payload, propertyName) is null)
        {
            errors.Add($"Payload field '{propertyName}' must be a GUID string.");
        }
    }

    private static Guid? TryGetGuid(JsonElement payload, string propertyName)
    {
        if (!payload.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(property.GetString(), out var value))
        {
            return null;
        }

        return value;
    }

    private static void RequireString(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!payload.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(property.GetString()))
        {
            errors.Add($"Payload field '{propertyName}' must be a non-empty string.");
        }
    }

    private static void RequireNonNegativeNumber(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!TryGetDouble(payload, propertyName, out var value) || value < 0)
        {
            errors.Add($"Payload field '{propertyName}' must be a non-negative number.");
        }
    }

    private static void RequirePositiveNumber(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!TryGetDouble(payload, propertyName, out var value) || value <= 0)
        {
            errors.Add($"Payload field '{propertyName}' must be a positive number.");
        }
    }

    private static bool TryGetDouble(JsonElement payload, string propertyName, out double value)
    {
        value = 0;
        return payload.TryGetProperty(propertyName, out var property) &&
               property.ValueKind == JsonValueKind.Number &&
               property.TryGetDouble(out value);
    }

    // ── New operation validators ──

    private static List<string> ValidateAddTrack(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "trackId", errors);
        RequireNonNegativeNumber(payload, "index", errors);
        return errors;
    }

    private static List<string> ValidateRemoveTrack(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "trackId", errors);
        return errors;
    }

    private static List<string> ValidateReorderTrack(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "trackId", errors);
        RequireNonNegativeNumber(payload, "newIndex", errors);
        return errors;
    }

    private static List<string> ValidateSplitClip(JsonElement payload)
    {
        var errors = ValidateTargetOperation(payload);
        RequirePositiveNumber(payload, "splitTime", errors);
        return errors;
    }

    private static List<string> ValidateMergeClips(JsonElement payload)
    {
        var errors = new List<string>();
        RequireNonNegativeNumber(payload, "mergedStartSeconds", errors);
        RequirePositiveNumber(payload, "mergedDurationSeconds", errors);
        RequireNonNegativeNumber(payload, "mergedSourceInSeconds", errors);
        RequireString(payload, "trackId", errors);

        // Validate clipIds: must be an array of at least 2 non-empty strings
        if (!payload.TryGetProperty("clipIds", out var clipIdsProp) ||
            clipIdsProp.ValueKind != JsonValueKind.Array)
        {
            errors.Add("Payload field 'clipIds' must be a JSON array.");
            return errors;
        }

        var count = 0;
        foreach (var item in clipIdsProp.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String ||
                string.IsNullOrWhiteSpace(item.GetString()))
            {
                errors.Add("Each element in 'clipIds' must be a non-empty string.");
                break;
            }
            count++;
        }

        if (count < 2)
        {
            errors.Add("'clipIds' must contain at least 2 clip IDs.");
        }

        return errors;
    }

    private static List<string> ValidateSetClipFade(JsonElement payload)
    {
        var errors = ValidateTargetOperation(payload);
        // Both fade durations are optional; when present they must be sane (0..600s).
        foreach (var field in new[] { "fadeInSeconds", "fadeOutSeconds" })
        {
            if (payload.TryGetProperty(field, out var prop) && prop.ValueKind != JsonValueKind.Null)
            {
                if (!TryGetDouble(payload, field, out var value) || value < 0 || value > 600)
                {
                    errors.Add($"Payload field '{field}' must be a number between 0 and 600.");
                }
            }
        }
        return errors;
    }

    private static List<string> ValidateSetClipParam(JsonElement payload, string paramName, double min, double max)
    {
        var errors = ValidateTargetOperation(payload);
        if (TryGetDouble(payload, paramName, out var value))
        {
            if (value < min || value > max)
            {
                errors.Add($"Payload field '{paramName}' must be between {min} and {max}.");
            }
        }
        else
        {
            errors.Add($"Payload field '{paramName}' must be a number.");
        }
        return errors;
    }

    private static List<string> ValidateSetClipEnabled(JsonElement payload)
    {
        var errors = ValidateTargetOperation(payload);
        RequireBool(payload, "enabled", errors);
        return errors;
    }

    private static List<string> ValidateAddTransition(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "transitionId", errors);
        RequireString(payload, "type", errors);
        RequireOperationId(payload, "fromOpId", errors);
        RequireOperationId(payload, "toOpId", errors);
        RequirePositiveNumber(payload, "duration", errors);
        return errors;
    }

    // Clip operation ids are normally GUIDs, but the right-hand half of a
    // split clip is referenced as "{splitOpGuid}.split" (see OperationProcessors
    // .ResolveSplitRightHalf) — accept that convention too, not just bare GUIDs.
    private static void RequireOperationId(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!payload.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.String)
        {
            errors.Add($"Payload field '{propertyName}' must be a non-empty string.");
            return;
        }

        var value = property.GetString();
        if (string.IsNullOrWhiteSpace(value))
        {
            errors.Add($"Payload field '{propertyName}' must be a non-empty string.");
            return;
        }

        var baseId = value.EndsWith(".split", StringComparison.Ordinal)
            ? value[..^".split".Length]
            : value;

        if (!Guid.TryParse(baseId, out _))
        {
            errors.Add($"Payload field '{propertyName}' must be a GUID string (optionally suffixed with '.split').");
        }
    }

    private static List<string> ValidateUpdateTransition(JsonElement payload)
    {
        // Atomic edit of an existing transition's type/duration (no remove+add churn).
        var errors = new List<string>();
        RequireString(payload, "transitionId", errors);
        RequireString(payload, "type", errors);
        RequirePositiveNumber(payload, "duration", errors);
        return errors;
    }

    private static List<string> ValidateRemoveTransition(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "transitionId", errors);
        return errors;
    }

    private static List<string> ValidateAddMarker(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "markerId", errors);
        RequireNonNegativeNumber(payload, "time", errors);
        return errors;
    }

    private static List<string> ValidateRemoveMarker(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "markerId", errors);
        return errors;
    }

    private static List<string> ValidateSetWorkArea(JsonElement payload)
    {
        var errors = new List<string>();
        RequireNonNegativeNumber(payload, "inTime", errors);
        RequireNonNegativeNumber(payload, "outTime", errors);
        // outTime must be greater than inTime
        if (TryGetDouble(payload, "inTime", out var inTime) &&
            TryGetDouble(payload, "outTime", out var outTime) &&
            outTime <= inTime)
        {
            errors.Add("Payload field 'outTime' must be greater than 'inTime'.");
        }
        return errors;
    }

    private static List<string> ValidateAddKeyframe(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "targetOperationId", errors);
        RequireString(payload, "property", errors);

        if (!TryGetDouble(payload, "timeSeconds", out var time) || time < 0)
        {
            errors.Add("Payload field 'timeSeconds' must be a non-negative number.");
        }

        if (!TryGetDouble(payload, "value", out var value))
        {
            errors.Add("Payload field 'value' must be a number.");
        }

        var validProperties = new HashSet<string> { "posX", "posY", "scale", "rotation", "opacity", "volume", "speed", "zoom", "panX", "panY" };
        if (payload.TryGetProperty("property", out var propProp) && propProp.ValueKind == JsonValueKind.String)
        {
            var prop = propProp.GetString();
            if (prop is null || !validProperties.Contains(prop))
            {
                errors.Add($"Payload field 'property' must be one of: {string.Join(", ", validProperties)}.");
            }
        }

        var validEasings = new HashSet<string> { "linear", "ease-in", "ease-out", "ease-in-out", "spring", "bezier" };
        if (payload.TryGetProperty("easing", out var easingProp) && easingProp.ValueKind == JsonValueKind.String)
        {
            var easing = easingProp.GetString();
            if (easing is null || !validEasings.Contains(easing))
            {
                errors.Add($"Payload field 'easing' must be one of: {string.Join(", ", validEasings)}.");
            }
        }

        // Validate optional bezier control points
        ValidateControlPoint(payload, "controlPoint1", errors);
        ValidateControlPoint(payload, "controlPoint2", errors);

        return errors;
    }

    private static List<string> ValidateAddSpotlight(JsonElement payload)
    {
        var errors = ValidateTargetOperation(payload);
        // Region / feather / intensity are optional (defaults applied by the worker), but if
        // present they must be normalised 0..1.
        foreach (var field in new[] { "x", "y", "w", "h", "feather", "intensity" })
            RequireOptionalUnitInterval(payload, field, errors);
        // Optional time window (clip-local).
        if (payload.TryGetProperty("durationSeconds", out var dur) && dur.ValueKind == JsonValueKind.Number)
            RequirePositiveNumber(payload, "durationSeconds", errors);
        return errors;
    }

    private static List<string> ValidateAddText(JsonElement payload)
    {
        var errors = new List<string>();
        RequireString(payload, "text", errors);
        RequireNonNegativeNumber(payload, "startSeconds", errors);
        RequirePositiveNumber(payload, "durationSeconds", errors);
        RequireOptionalUnitInterval(payload, "x", errors);
        RequireOptionalUnitInterval(payload, "y", errors);
        return errors;
    }

    private static List<string> ValidateRemoveText(JsonElement payload)
    {
        var errors = new List<string>();
        if (TryGetString(payload, "textId") is null && TryGetString(payload, "targetOperationId") is null)
            errors.Add("Payload must contain 'textId' or 'targetOperationId'.");
        return errors;
    }

    private static string? TryGetString(JsonElement payload, string propertyName) =>
        payload.TryGetProperty(propertyName, out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString() : null;

    private static void RequireOptionalUnitInterval(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!payload.TryGetProperty(propertyName, out var prop)) return; // optional
        if (prop.ValueKind != JsonValueKind.Number || !prop.TryGetDouble(out var v) || v < 0 || v > 1)
            errors.Add($"Payload field '{propertyName}' must be a number between 0 and 1.");
    }

    private static void ValidateControlPoint(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!payload.TryGetProperty(propertyName, out var cp)) return;
        if (cp.ValueKind != JsonValueKind.Object)
        {
            errors.Add($"Payload field '{propertyName}' must be an object with 'x' and 'y' properties.");
            return;
        }
        if (!cp.TryGetProperty("x", out var xProp) || xProp.ValueKind != JsonValueKind.Number)
        {
            errors.Add($"Payload field '{propertyName}.x' must be a number.");
        }
        else
        {
            var x = xProp.GetDouble();
            if (x < 0 || x > 1)
                errors.Add($"Payload field '{propertyName}.x' must be between 0 and 1.");
        }
        if (!cp.TryGetProperty("y", out var yProp) || yProp.ValueKind != JsonValueKind.Number)
        {
            errors.Add($"Payload field '{propertyName}.y' must be a number.");
        }
    }

    private static void RequireBool(JsonElement payload, string propertyName, List<string> errors)
    {
        if (!payload.TryGetProperty(propertyName, out var property) ||
            property.ValueKind != JsonValueKind.True && property.ValueKind != JsonValueKind.False)
        {
            errors.Add($"Payload field '{propertyName}' must be a boolean.");
        }
    }
}

public sealed class AttachPatchExecutionCommand
{
    public Guid ProjectId { get; init; }
    public Guid PatchId { get; init; }
    public Guid ExecutionId { get; init; }
    public Guid? UserId { get; init; }
}

public sealed class AttachPatchExecutionHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchRepository patchRepository,
    IDirectorPatchesUnitOfWork unitOfWork
) : IHandler<AttachPatchExecutionCommand, Result<DirectorPatchSnapshotDto>>
{
    public async Task<Result<DirectorPatchSnapshotDto>> Handle(AttachPatchExecutionCommand command, CancellationToken ct)
    {
        if (command.UserId.HasValue && !await projectReadQueries.IsProjectOwnerAsync(command.ProjectId, command.UserId.Value, ct))
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Project not found");
        }

        var patch = await patchRepository.GetByIdAsync(command.PatchId, ct);
        if (patch is null || patch.ProjectId != command.ProjectId)
        {
            return Result.Fail<DirectorPatchSnapshotDto>("Patch not found");
        }

        try
        {
            patch.AttachExecution(command.ExecutionId);
        }
        catch (Exception ex)
        {
            return Result.Fail<DirectorPatchSnapshotDto>(ex.Message);
        }

        await using var scope = await unitOfWork.BeginAsync(ct);
        await patchRepository.UpdateAsync(patch, ct);
        await scope.CommitAsync(ct);

        return Result.Ok(patch.ToSnapshotDto());
    }
}
