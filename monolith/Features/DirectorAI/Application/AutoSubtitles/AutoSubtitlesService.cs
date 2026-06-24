using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.AutoSubtitles;

public sealed class AutoSubtitlesService(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IHandler<CreatePatchCommand, Result<Guid>> createPatch,
    IHandler<AddPatchOperationCommand, Result> addOp,
    IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>> submitPatch,
    IHandler<CreateExecutionCommand, Result<Guid>> createExecution,
    IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>> runReady,
    ILogger<AutoSubtitlesService> logger)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<Result<SubtitlePlanResult>> GenerateAsync(AutoSubtitlesRequest request, CancellationToken ct)
    {
        var assets = await projectReadQueries.GetAssetsAsync(request.ProjectId, ct);
        var asset = request.AssetId != Guid.Empty
            ? assets.FirstOrDefault(a => a.AssetId == request.AssetId && a.Status == "ready" && a.ContentType.StartsWith("video/"))
            : assets.FirstOrDefault(a => a.Status == "ready" && a.ContentType.StartsWith("video/"));

        if (asset is null)
            return Result.Fail<SubtitlePlanResult>("No ready video asset found in this project.");

        var patchResult = await createPatch.Handle(
            new CreatePatchCommand { ProjectId = request.ProjectId, UserId = request.UserId }, ct);
        if (patchResult.IsFailed) return Result.Fail<SubtitlePlanResult>(patchResult.Errors);
        var patchId = patchResult.Value;

        var payload = JsonSerializer.Serialize(new {
            projectId   = request.ProjectId.ToString(),
            assetId     = asset.AssetId.ToString(),
            storageKey  = asset.StorageKey,
            assetName   = asset.Name,
            accessToken = request.AccessToken,
        });
        var opResult = await addOp.Handle(new AddPatchOperationCommand
        {
            ProjectId = request.ProjectId, PatchId = patchId,
            OperationType = "generate-subtitles", OperationVersion = 1,
            PluginKey = "director-ai", PayloadJson = payload,
            UserId = request.UserId,
        }, ct);
        if (opResult.IsFailed) return Result.Fail<SubtitlePlanResult>(opResult.Errors);

        var submitResult = await submitPatch.Handle(
            new SubmitPatchCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (submitResult.IsFailed) return Result.Fail<SubtitlePlanResult>(submitResult.Errors);

        var execResult = await createExecution.Handle(
            new CreateExecutionCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (execResult.IsFailed) return Result.Fail<SubtitlePlanResult>(execResult.Errors);
        var execId = execResult.Value;

        await runReady.Handle(
            new RunReadyExecutionNodesCommand { ProjectId = request.ProjectId, ExecutionId = execId, UserId = request.UserId }, ct);

        var execution = await PollExecutionAsync(request.ProjectId, execId, ct);
        if (execution is null) return Result.Fail<SubtitlePlanResult>("Execution timed out after 10 minutes.");
        if (execution.Status is "failed" or "canceled")
            return Result.Fail<SubtitlePlanResult>(execution.ErrorSummary ?? execution.Status);

        var artifact = execution.Artifacts.FirstOrDefault();
        if (artifact?.MetadataJson is null)
            return Result.Fail<SubtitlePlanResult>("No artifact returned from director-ai worker.");

        var meta = JsonSerializer.Deserialize<SubtitleArtifactMeta>(artifact.MetadataJson, Web);
        if (meta is null || string.IsNullOrWhiteSpace(meta.SrtContent))
            return Result.Fail<SubtitlePlanResult>("No subtitles generated — no speech detected in the asset.");

        return Result.Ok(new SubtitlePlanResult(
            Guid.Parse(meta.PatchId), meta.SrtContent, meta.SegmentCount, meta.DurationSeconds, meta.AssetName,
            VttContent: meta.VttContent));
    }

    public async Task<Result<Guid>> ApplyAsync(Guid projectId, Guid patchId, Guid? userId, CancellationToken ct)
    {
        var submitResult = await submitPatch.Handle(
            new SubmitPatchCommand { ProjectId = projectId, PatchId = patchId, UserId = userId }, ct);
        if (submitResult.IsFailed) return Result.Fail<Guid>(submitResult.Errors);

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

file sealed record SubtitleArtifactMeta(
    string PatchId, string SrtContent, int SegmentCount, double DurationSeconds, string AssetName,
    string? VttContent = null);
