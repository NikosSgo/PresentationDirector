using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.MotionGraphic;

public sealed class MotionGraphicService(
    IDirectorExecutionReadQueries executionReadQueries,
    IHandler<CreatePatchCommand, Result<Guid>> createPatch,
    IHandler<AddPatchOperationCommand, Result> addOp,
    IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>> submitPatch,
    IHandler<CreateExecutionCommand, Result<Guid>> createExecution,
    IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>> runReady)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<Result<object>> GenerateAsync(MotionGraphicRequest request, CancellationToken ct)
    {
        var patchResult = await createPatch.Handle(
            new CreatePatchCommand { ProjectId = request.ProjectId, UserId = request.UserId }, ct);
        if (patchResult.IsFailed) return Result.Fail<object>(patchResult.Errors);
        var patchId = patchResult.Value;

        var payload = JsonSerializer.Serialize(new
        {
            projectId      = request.ProjectId.ToString(),
            accessToken    = request.AccessToken,
            prompt         = request.Prompt,
            startSeconds   = request.StartSeconds,
            durationSeconds = request.DurationSeconds,
            width          = request.Width,
            height         = request.Height,
            fps            = request.Fps,
        });

        var opResult = await addOp.Handle(new AddPatchOperationCommand
        {
            ProjectId = request.ProjectId, PatchId = patchId,
            OperationType = "generate-motion-graphic", OperationVersion = 1,
            PluginKey = "remotion-renderer", PayloadJson = payload,
            UserId = request.UserId,
        }, ct);
        if (opResult.IsFailed) return Result.Fail<object>(opResult.Errors);

        var submitResult = await submitPatch.Handle(
            new SubmitPatchCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (submitResult.IsFailed) return Result.Fail<object>(submitResult.Errors);

        var execResult = await createExecution.Handle(
            new CreateExecutionCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (execResult.IsFailed) return Result.Fail<object>(execResult.Errors);
        var execId = execResult.Value;

        await runReady.Handle(
            new RunReadyExecutionNodesCommand { ProjectId = request.ProjectId, ExecutionId = execId, UserId = request.UserId }, ct);

        var execution = await PollExecutionAsync(request.ProjectId, execId, ct);
        if (execution is null) return Result.Fail<object>("Motion graphic render timed out after 10 minutes.");
        if (execution.Status is "failed" or "canceled")
            return Result.Fail<object>(execution.ErrorSummary ?? execution.Status);

        var artifact = execution.Artifacts.FirstOrDefault();
        if (artifact?.MetadataJson is null)
            return Result.Fail<object>("No artifact returned from remotion-renderer worker.");

        using var doc = JsonDocument.Parse(artifact.MetadataJson);
        var root = doc.RootElement;

        // Plugin may return a clarification request instead of a rendered patch
        if (root.TryGetProperty("clarification", out var clarEl) && clarEl.ValueKind == JsonValueKind.String)
        {
            return Result.Ok<object>(new MotionGraphicClarificationResult(clarEl.GetString()!));
        }

        var meta = JsonSerializer.Deserialize<MotionGraphicArtifactMeta>(artifact.MetadataJson, Web);
        if (meta is null || string.IsNullOrWhiteSpace(meta.AssetId))
            return Result.Fail<object>("Failed to parse artifact metadata from remotion-renderer.");

        return Result.Ok<object>(new MotionGraphicResult(
            Guid.Parse(meta.AssetId),
            meta.AssetName ?? meta.CompositionId ?? string.Empty,
            meta.ComponentCode ?? string.Empty,
            meta.CompositionId ?? string.Empty,
            meta.DurationSeconds,
            meta.StorageKey ?? string.Empty));
    }

    public async Task<Result<Guid>> ApplyAsync(Guid projectId, Guid patchId, Guid? userId, CancellationToken ct)
    {
        var execResult = await createExecution.Handle(
            new CreateExecutionCommand { ProjectId = projectId, PatchId = patchId, UserId = userId }, ct);
        if (execResult.IsFailed) return execResult;
        var execId = execResult.Value;
        await runReady.Handle(
            new RunReadyExecutionNodesCommand { ProjectId = projectId, ExecutionId = execId, UserId = userId }, ct);
        return Result.Ok(execId);
    }

    private async Task<DirectorExecutionDto?> PollExecutionAsync(Guid projectId, Guid execId, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow.AddMinutes(10);
        while (DateTime.UtcNow < deadline && !ct.IsCancellationRequested)
        {
            await Task.Delay(3000, ct);
            var ex = await executionReadQueries.GetByIdAsync(projectId, execId, ct);
            if (ex?.Status is "succeeded" or "failed" or "canceled") return ex;
        }
        return null;
    }
}

file sealed record MotionGraphicArtifactMeta(
    string? AssetId,
    string? AssetName,
    string? ComponentCode,
    string? CompositionId,
    double DurationSeconds,
    string? StorageKey,
    string? Clarification);
