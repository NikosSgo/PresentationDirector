using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.AutoChapters;

public sealed class AutoChaptersService(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IHandler<CreatePatchCommand, Result<Guid>> createPatch,
    IHandler<AddPatchOperationCommand, Result> addOp,
    IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>> submitPatch,
    IHandler<CreateExecutionCommand, Result<Guid>> createExecution,
    IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>> runReady,
    ILogger<AutoChaptersService> logger)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<Result<ChapterPlanResult>> GenerateAsync(AutoChaptersRequest request, CancellationToken ct)
    {
        var assets = await projectReadQueries.GetAssetsAsync(request.ProjectId, ct);
        var asset = request.AssetId != Guid.Empty
            ? assets.FirstOrDefault(a => a.AssetId == request.AssetId && a.Status == "ready" && a.ContentType.StartsWith("video/"))
            : assets.FirstOrDefault(a => a.Status == "ready" && a.ContentType.StartsWith("video/"));

        if (asset is null) return Result.Fail<ChapterPlanResult>("No ready video asset found.");

        var patchResult = await createPatch.Handle(
            new CreatePatchCommand { ProjectId = request.ProjectId, UserId = request.UserId }, ct);
        if (patchResult.IsFailed) return Result.Fail<ChapterPlanResult>(patchResult.Errors);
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
            OperationType = "detect-chapters", OperationVersion = 1,
            PluginKey = "director-ai", PayloadJson = payload, UserId = request.UserId,
        }, ct);
        if (opResult.IsFailed) return Result.Fail<ChapterPlanResult>(opResult.Errors);

        var submitResult = await submitPatch.Handle(
            new SubmitPatchCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (submitResult.IsFailed) return Result.Fail<ChapterPlanResult>(submitResult.Errors);

        var execResult = await createExecution.Handle(
            new CreateExecutionCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (execResult.IsFailed) return Result.Fail<ChapterPlanResult>(execResult.Errors);
        var execId = execResult.Value;

        await runReady.Handle(
            new RunReadyExecutionNodesCommand { ProjectId = request.ProjectId, ExecutionId = execId, UserId = request.UserId }, ct);

        var execution = await PollExecutionAsync(request.ProjectId, execId, ct);
        if (execution is null) return Result.Fail<ChapterPlanResult>("Execution timed out.");
        if (execution.Status is "failed" or "canceled")
            return Result.Fail<ChapterPlanResult>(execution.ErrorSummary ?? execution.Status);

        var meta = JsonSerializer.Deserialize<ChaptersArtifactMeta>(
            execution.Artifacts.FirstOrDefault()?.MetadataJson ?? "{}", Web);
        if (meta is null || meta.Chapters.Count == 0)
            return Result.Fail<ChapterPlanResult>("No chapters detected.");

        var chapters = meta.Chapters.Select(c => new DetectedChapter(c.Title, c.StartSeconds, c.EndSeconds)).ToList();
        return Result.Ok(new ChapterPlanResult(
            meta.ChapterCount, meta.TotalDuration, meta.AssetName, chapters));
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

file sealed record ChapterItem(string Title, double StartSeconds, double EndSeconds);
file sealed record ChaptersArtifactMeta(
    int ChapterCount, double TotalDuration, string AssetName,
    List<ChapterItem> Chapters);
