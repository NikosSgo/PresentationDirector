using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Llm;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.UseCases;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using Microsoft.Extensions.Options;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.EditCommand;

public sealed record EditCommandRequest(Guid ProjectId, string Command, Guid? UserId);

public sealed record ParsedOperation(string OperationType, string PayloadJson);

public sealed record EditCommandResult(string Explanation, List<ParsedOperation> Operations, Guid PatchId);

// Orchestrator contracts
file sealed record OrchestratorAsset(string AssetId, string Name, double DurationSeconds);
file sealed record OrchestratorEditCommandRequest(string Command, List<OrchestratorAsset> Assets, List<object> CurrentTimeline);
file sealed record OrchestratorOperation(string OperationType, string PayloadJson);
file sealed record OrchestratorEditCommandResponse(string Explanation, List<OrchestratorOperation> Operations);

public sealed class EditCommandService(
    IDirectorProjectReadQueries projectReadQueries,
    IHandler<CreatePatchCommand, Result<Guid>> createPatch,
    IHandler<AddPatchOperationCommand, Result> addOp,
    IHandler<SubmitPatchCommand, Result<DirectorPatchSnapshotDto>> submitPatch,
    HttpClient httpClient,
    IOptions<DirectorExternalAssistantOptions> options,
    ILogger<EditCommandService> logger)
{
    private static readonly JsonSerializerOptions WebJsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<EditCommandResult>> ParseAsync(EditCommandRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Command))
            return Result.Fail<EditCommandResult>("Command is required.");

        var project = await projectReadQueries.GetByIdAsync(request.ProjectId, ct);
        if (project is null)
            return Result.Fail<EditCommandResult>("Project not found.");

        var readyAssets = project.Assets
            .Where(a => a.Status == "ready")
            .Select(a => new OrchestratorAsset(a.AssetId.ToString(), a.Name, a.DurationSeconds ?? 0))
            .ToList();

        var respondUrl = options.Value.RespondUrl;
        if (string.IsNullOrWhiteSpace(respondUrl))
            return Result.Fail<EditCommandResult>("DirectorAI external RespondUrl is not configured.");

        var uri = new Uri(new Uri(respondUrl), "/director/edit-command/parse");
        var body = new OrchestratorEditCommandRequest(request.Command, readyAssets, []);

        OrchestratorEditCommandResponse? parsed;
        try
        {
            using var resp = await httpClient.PostAsJsonAsync(uri, body, WebJsonOptions, ct);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(ct);
                return Result.Fail<EditCommandResult>($"Orchestrator error {(int)resp.StatusCode}: {err}");
            }
            parsed = await resp.Content.ReadFromJsonAsync<OrchestratorEditCommandResponse>(WebJsonOptions, ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Edit command orchestrator call failed.");
            return Result.Fail<EditCommandResult>($"Orchestrator call failed: {ex.Message}");
        }

        if (parsed is null || parsed.Operations.Count == 0)
            return Result.Fail<EditCommandResult>("Orchestrator returned no operations.");

        // Build a patch with all returned operations
        var patchResult = await createPatch.Handle(
            new CreatePatchCommand { ProjectId = request.ProjectId, UserId = request.UserId }, ct);
        if (patchResult.IsFailed) return Result.Fail<EditCommandResult>(patchResult.Errors);
        var patchId = patchResult.Value;

        foreach (var op in parsed.Operations)
        {
            var opResult = await addOp.Handle(new AddPatchOperationCommand
            {
                ProjectId = request.ProjectId,
                PatchId = patchId,
                OperationType = op.OperationType,
                PayloadJson = op.PayloadJson,
                UserId = request.UserId
            }, ct);
            if (opResult.IsFailed)
            {
                logger.LogWarning("Skipping operation {Type}: {Errors}", op.OperationType,
                    string.Join(", ", opResult.Errors.Select(e => e.Message)));
            }
        }

        return Result.Ok(new EditCommandResult(
            parsed.Explanation,
            parsed.Operations.Select(o => new ParsedOperation(o.OperationType, o.PayloadJson)).ToList(),
            patchId));
    }

    public async Task<Result<Guid>> ApplyAsync(Guid projectId, Guid patchId, Guid? userId, CancellationToken ct)
    {
        var result = await submitPatch.Handle(
            new SubmitPatchCommand { ProjectId = projectId, PatchId = patchId, UserId = userId }, ct);
        return result.IsFailed
            ? Result.Fail<Guid>(result.Errors)
            : Result.Ok(patchId);
    }
}
