using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.AutoPauses;

public sealed class AutoPausesService(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IHandler<CreatePatchCommand, Result<Guid>> createPatch,
    IHandler<AddPatchOperationCommand, Result> addOp,
    IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>> submitPatch,
    IHandler<CreateExecutionCommand, Result<Guid>> createExecution,
    IHandler<RunReadyExecutionNodesCommand, Result<DirectorExecutionDto>> runReady,
    ILogger<AutoPausesService> logger)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    public async Task<Result<PauseAnalysisResult>> GenerateAsync(AutoPausesRequest request, CancellationToken ct)
    {
        var assets = await projectReadQueries.GetAssetsAsync(request.ProjectId, ct);
        var asset = request.AssetId != Guid.Empty
            ? assets.FirstOrDefault(a => a.AssetId == request.AssetId && a.Status == "ready" && a.ContentType.StartsWith("video/"))
            : assets.FirstOrDefault(a => a.Status == "ready" && a.ContentType.StartsWith("video/"));

        if (asset is null) return Result.Fail<PauseAnalysisResult>("No ready video asset found.");

        var patchResult = await createPatch.Handle(
            new CreatePatchCommand { ProjectId = request.ProjectId, UserId = request.UserId }, ct);
        if (patchResult.IsFailed) return Result.Fail<PauseAnalysisResult>(patchResult.Errors);
        var patchId = patchResult.Value;

        var payload = JsonSerializer.Serialize(new {
            projectId   = request.ProjectId.ToString(),
            assetId     = asset.AssetId.ToString(),
            storageKey  = asset.StorageKey,
            assetName   = asset.Name,
            accessToken = request.AccessToken,
            threshold   = request.Threshold,
        });
        var opResult = await addOp.Handle(new AddPatchOperationCommand
        {
            ProjectId = request.ProjectId, PatchId = patchId,
            OperationType = "detect-pauses", OperationVersion = 1,
            PluginKey = "director-ai", PayloadJson = payload, UserId = request.UserId,
        }, ct);
        if (opResult.IsFailed) return Result.Fail<PauseAnalysisResult>(opResult.Errors);

        var submitResult = await submitPatch.Handle(
            new SubmitPatchCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (submitResult.IsFailed) return Result.Fail<PauseAnalysisResult>(submitResult.Errors);

        var execResult = await createExecution.Handle(
            new CreateExecutionCommand { ProjectId = request.ProjectId, PatchId = patchId, UserId = request.UserId }, ct);
        if (execResult.IsFailed) return Result.Fail<PauseAnalysisResult>(execResult.Errors);
        var execId = execResult.Value;

        await runReady.Handle(
            new RunReadyExecutionNodesCommand { ProjectId = request.ProjectId, ExecutionId = execId, UserId = request.UserId }, ct);

        var execution = await PollExecutionAsync(request.ProjectId, execId, ct);
        if (execution is null) return Result.Fail<PauseAnalysisResult>("Execution timed out.");
        if (execution.Status is "failed" or "canceled")
            return Result.Fail<PauseAnalysisResult>(execution.ErrorSummary ?? execution.Status);

        var meta = JsonSerializer.Deserialize<PauseAnalysisArtifactMeta>(
            execution.Artifacts.FirstOrDefault()?.MetadataJson ?? "{}", Web);
        if (meta is null) return Result.Fail<PauseAnalysisResult>("No artifact from director-ai worker.");

        var pauses = meta.Pauses.Select(p => new DetectedPause(p.StartSeconds, p.EndSeconds, p.GapSeconds)).ToList();
        var words = meta.TranscriptWords.Select(w => new TranscriptWord(w.Text, w.Start, w.End)).ToList();
        var segments = meta.TranscriptSegments.Select(s => new TranscriptSegment(s.Start, s.End, s.Text)).ToList();

        return Result.Ok(new PauseAnalysisResult(
            meta.AssetId, meta.AssetName, meta.TotalDuration, meta.DefaultThreshold,
            meta.PauseCount, meta.RemovedSeconds, pauses, words, segments));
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

file sealed record PauseItem(double StartSeconds, double EndSeconds, double GapSeconds);
file sealed record WordItem(string Text, double Start, double End);
file sealed record SegmentItem(double Start, double End, string Text);
file sealed record PauseAnalysisArtifactMeta(
    string AssetId, string AssetName, double TotalDuration, double DefaultThreshold,
    int PauseCount, double RemovedSeconds,
    List<PauseItem> Pauses,
    List<WordItem> TranscriptWords,
    List<SegmentItem> TranscriptSegments);
