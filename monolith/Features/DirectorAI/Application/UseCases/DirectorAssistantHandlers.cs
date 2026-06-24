using System.Text.Json;
using FluentResults;
using LooselyCoupledMonolith.Common.Application.Handler;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorAI.Application.Services;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Llm;
using LooselyCoupledMonolith.Features.DirectorAI.Infrastructure.Persistence;
using LooselyCoupledMonolith.Features.DirectorExecution.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorPatches.Application.Queries;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Dto;
using LooselyCoupledMonolith.Features.DirectorProjects.Application.Queries;
using Microsoft.Extensions.Options;

namespace LooselyCoupledMonolith.Features.DirectorAI.Application.UseCases;

public sealed class AskDirectorAssistantQuery
{
    public Guid ProjectId { get; init; }
    public required string Prompt { get; init; }
    public Guid? ChatId { get; init; }
}

public sealed class AskDirectorAssistantHandler(
    IDirectorProjectReadQueries projectReadQueries,
    IDirectorPatchReadQueries patchReadQueries,
    IDirectorExecutionReadQueries executionReadQueries,
    IDirectorAssistantBridge assistantBridge,
    IOptions<DirectorExternalAssistantOptions> externalAssistantOptions,
    IDirectorExternalAssistantClient externalAssistantClient,
    IHttpContextAccessor httpContextAccessor,
    IDirectorAiTraceStore traceStore
) : IHandler<AskDirectorAssistantQuery, Result<DirectorAssistantResponseDto>>
{
public async Task<Result<DirectorAssistantResponseDto>> Handle(AskDirectorAssistantQuery query, CancellationToken ct)
{
    if (string.IsNullOrWhiteSpace(query.Prompt))
    {
        return Result.Fail<DirectorAssistantResponseDto>("Prompt is required");
    }

    await traceStore.AppendAsync(query.ProjectId, "query-received", $"Prompt: {query.Prompt[..Math.Min(query.Prompt.Length, 200)]}", null, new { query.Prompt, query.ChatId }, ct);

    DirectorAssistantResponseDto response;

    if (externalAssistantOptions.Value.Enabled)
    {
        var externalResponse = await externalAssistantClient.RespondAsync(new DirectorExternalAssistantRequest
        {
            ProjectId = query.ProjectId,
            Prompt = query.Prompt,
            AccessToken = ResolveAccessToken(externalAssistantOptions.Value, httpContextAccessor.HttpContext)
        }, ct);

        if (externalResponse.IsFailed)
        {
            await traceStore.AppendAsync(query.ProjectId, "external-assistant-failed", externalResponse.Errors.Select(e => e.Message).FirstOrDefault() ?? "Unknown error", null, new { errors = externalResponse.Errors.Select(e => e.Message) }, ct);
            return Result.Fail<DirectorAssistantResponseDto>(externalResponse.Errors);
        }

        response = MapExternalResponse(externalResponse.Value);
        await traceStore.AppendAsync(query.ProjectId, "external-assistant-responded", $"Model: {response.Summary}", null, new { response.Summary, response.Answer, toolsUsed = externalResponse.Value.UsedTools }, ct);
    }
    else
    {
        var project = await projectReadQueries.GetByIdAsync(query.ProjectId, ct);
        if (project is null)
        {
            return Result.Fail<DirectorAssistantResponseDto>("Project not found");
        }

        var patches = await patchReadQueries.ListByProjectAsync(query.ProjectId, ct);
        var executions = await executionReadQueries.ListByProjectAsync(query.ProjectId, ct);
        response = BuildResponse(project, patches, executions, query.Prompt);
        await traceStore.AppendAsync(query.ProjectId, "internal-assistant-responded", response.Summary, null, new { response.Summary, suggestionsCount = response.SuggestedOperations.Count, nextActionsCount = response.NextActions.Count }, ct);
    }

    var bridgeResult = await assistantBridge.RecordAsync(new DirectorAssistantBridgeContext(
        query.ProjectId,
        query.ChatId,
        query.Prompt), response, ct);

    if (bridgeResult.IsFailed)
    {
        await traceStore.AppendAsync(query.ProjectId, "bridge-record-failed", bridgeResult.Errors.Select(e => e.Message).FirstOrDefault() ?? "Unknown error", null, new { errors = bridgeResult.Errors.Select(e => e.Message) }, ct);
        return Result.Fail<DirectorAssistantResponseDto>(bridgeResult.Errors);
    }

    await traceStore.AppendAsync(query.ProjectId, "response-delivered", response.Summary, null, new { response.Summary }, ct);

    return Result.Ok(response);
}

    private static string? ResolveAccessToken(
        DirectorExternalAssistantOptions options,
        HttpContext? httpContext)
    {
        if (!options.UseUserAccessToken || httpContext is null)
        {
            return null;
        }

        var authorization = httpContext.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(authorization) ||
            !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return authorization["Bearer ".Length..].Trim();
    }

    private static DirectorAssistantResponseDto MapExternalResponse(DirectorExternalAssistantResponse response)
    {
        var nextActions = response.UsedTools
            .Where(tool => !string.IsNullOrWhiteSpace(tool))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(tool => new DirectorAssistantNextActionDto
            {
                Title = $"Used tool {ToTitleCase(tool)}",
                Details = $"External assistant consulted `{tool}` while preparing the answer.",
                ActionKey = tool
            })
            .ToArray();

        return new DirectorAssistantResponseDto
        {
            Summary = string.IsNullOrWhiteSpace(response.Summary)
                ? $"External LLM response{(string.IsNullOrWhiteSpace(response.Model) ? string.Empty : $" via {response.Model}")}."
                : response.Summary,
            Answer = response.Answer,
            NextActions = nextActions,
            SuggestedOperations = [],
            Actions = response.Actions
        };
    }

    private static string ToTitleCase(string toolName) =>
        string.Join(' ', toolName
            .Split(new[] { '-', '_' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));

    private static DirectorAssistantResponseDto BuildResponse(
        DirectorProjectDto project,
        IReadOnlyCollection<DirectorPatchDto> patches,
        IReadOnlyCollection<DirectorExecution.Application.Dto.DirectorExecutionDto> executions,
        string prompt)
    {
        var readyAssets = project.Assets.Where(asset => string.Equals(asset.Status, "ready", StringComparison.OrdinalIgnoreCase)).ToArray();
        var failedAssets = project.Assets.Where(asset => string.Equals(asset.Status, "failed", StringComparison.OrdinalIgnoreCase)).ToArray();
        var draftPatch = patches
            .Where(patch => string.Equals(patch.Status, "draft", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(patch => patch.UpdatedAt)
            .FirstOrDefault();
        var submittedPatch = patches
            .Where(patch => string.Equals(patch.Status, "submitted", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(patch => patch.UpdatedAt)
            .FirstOrDefault();
        var latestExecution = executions.OrderByDescending(item => item.UpdatedAt).FirstOrDefault();
        var draftOperations = draftPatch?.Operations.OrderBy(operation => operation.SortOrder).ToArray() ?? [];
        var latestTimelineOperation = draftOperations
            .Where(operation => string.Equals(operation.OperationType, "add-asset-to-timeline", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(operation => operation.UpdatedAt)
            .FirstOrDefault()
            ?? patches
            .SelectMany(patch => patch.Operations)
            .Where(operation => string.Equals(operation.OperationType, "add-asset-to-timeline", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(operation => operation.UpdatedAt)
            .FirstOrDefault();
        var draftHasTimeline = draftOperations.Any(operation => string.Equals(operation.OperationType, "add-asset-to-timeline", StringComparison.OrdinalIgnoreCase));
        var draftHasTrim = draftOperations.Any(operation => string.Equals(operation.OperationType, "trim-clip", StringComparison.OrdinalIgnoreCase));
        var draftHasExport = draftOperations.Any(operation =>
            string.Equals(operation.OperationType, "export-video", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(operation.OperationType, "render-preview", StringComparison.OrdinalIgnoreCase));

        var summary =
            $"{project.Name}: {project.Assets.Count} assets, {readyAssets.Length} ready, {failedAssets.Length} failed; " +
            $"{patches.Count} patches, {patches.Count(p => p.Status == "draft")} draft, {patches.Count(p => p.Status == "submitted")} submitted; " +
            $"{executions.Count} executions" +
            $"{(latestExecution is null ? string.Empty : $", latest execution {latestExecution.Status}")}.";

        var promptLower = prompt.Trim().ToLowerInvariant();
        var suggestions = new List<DirectorAssistantSuggestionDto>();
        var nextActions = new List<DirectorAssistantNextActionDto>();
        var answerParts = new List<string>();
        var wantsTimeline = promptLower.Contains("timeline") || promptLower.Contains("add") || promptLower.Contains("clip") || promptLower.Contains("asset");
        var wantsTrim = promptLower.Contains("trim") || promptLower.Contains("short") || promptLower.Contains("shorten");
        var wantsPreview = promptLower.Contains("preview") || promptLower.Contains("render") || promptLower.Contains("export");
        var wantsStatus = promptLower.Contains("status") || promptLower.Contains("state") || promptLower.Contains("what") || promptLower.Contains("summary");
        var wantsNextStep = promptLower.Contains("next") || promptLower.Contains("suggest") || promptLower.Contains("help") || promptLower.Contains("useful");

        if (readyAssets.Length == 0)
        {
            answerParts.Add("At least one ready asset is required before building a timeline.");
            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Upload and probe a media asset",
                Details = "Cannot build timeline, preview, or submit a patch without at least one ready asset.",
                ActionKey = "upload-asset"
            });
        }
        else
        {
            answerParts.Add($"Project has {readyAssets.Length} ready asset(s) — patch and preview/export are possible.");
        }

        if (failedAssets.Length > 0)
        {
            answerParts.Add($"{failedAssets.Length} asset(s) have failed probes and should not be used until the source file is fixed.");
            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Fix failed asset probes",
                Details = "Check source files for failed assets, otherwise they will break patch validation and execution.",
                ActionKey = "fix-failed-assets"
            });
        }

        if (draftPatch is null && readyAssets.Length > 0)
        {
            answerParts.Add("No draft patch exists. The assistant will create one automatically when a suggestion is applied.");
        }
        else if (draftPatch is not null)
        {
            answerParts.Add($"Current draft patch has {draftOperations.Length} operation(s).");

            if (!draftHasTimeline)
            {
                answerParts.Add("No timeline operations in the draft patch yet — next useful step is to add a ready asset to the timeline.");
            }
            else if (!draftHasTrim)
            {
                answerParts.Add("Draft patch already has a clip on the timeline; the logical next step is to trim it to a short preview-friendly range.");
            }
            else if (!draftHasExport)
            {
                answerParts.Add("Timeline is ready but no export operation exists — after adding one, the patch can be submitted.");
            }
        }

        if (wantsStatus)
        {
            answerParts.Add(draftPatch is null
                ? "No draft patch. If you accept a suggestion, the assistant will create a draft patch before adding the operation."
                : $"Draft patch {draftPatch.PatchId} has {draftPatch.Operations.Count} operations.");

            if (submittedPatch is not null && latestExecution is null)
            {
                answerParts.Add("Submitted patch has no execution yet. Next logical step is to create an execution.");
            }

            if (latestExecution is not null)
            {
                answerParts.Add($"Latest execution status: `{latestExecution.Status}`.");
            }
        }

        if (submittedPatch is not null && latestExecution is null)
        {
            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Create execution for submitted patch",
                Details = "Patch is submitted but no execution exists yet. Next step is to materialize the execution plan.",
                ActionKey = "create-execution"
            });
        }

        if (latestExecution is not null)
        {
            AddExecutionNextActions(nextActions, latestExecution);
        }

        if ((wantsTimeline || wantsNextStep) && readyAssets.Length > 0 && (!draftHasTimeline || draftPatch is null))
        {
            AddSuggestion(suggestions, CreateAddAssetSuggestion(readyAssets.First()));
            answerParts.Add("Prepared `add-asset-to-timeline` operation for the first ready asset.");
        }

        var trimAsset = ResolveTrimAsset(latestTimelineOperation, readyAssets);
        if ((wantsTrim || (wantsNextStep && draftHasTimeline && !draftHasTrim)) && trimAsset is not null)
        {
            AddSuggestion(suggestions, CreateTrimSuggestion(trimAsset));
            answerParts.Add("Prepared `trim-clip` with correct payload for asset-based trim.");
        }

        var hasTimelineContext = draftHasTimeline ||
            suggestions.Any(item => string.Equals(item.OperationType, "add-asset-to-timeline", StringComparison.OrdinalIgnoreCase));
        if ((wantsPreview || (wantsNextStep && draftHasTimeline && !draftHasExport)) && hasTimelineContext)
        {
            AddSuggestion(suggestions, CreatePreviewExportSuggestion());
            answerParts.Add("Prepared `export-video` with `preview` preset.");
        }

        if (suggestions.Count == 0 && readyAssets.Length > 0)
        {
            AddSuggestion(suggestions, draftHasTimeline && trimAsset is not null && !draftHasTrim
                ? CreateTrimSuggestion(trimAsset)
                : CreateAddAssetSuggestion(readyAssets.First()));
        }

        return new DirectorAssistantResponseDto
        {
            Summary = summary,
            Answer = string.Join(" ", answerParts.Distinct()),
            NextActions = nextActions.DistinctBy(action => action.ActionKey).ToArray(),
            SuggestedOperations = suggestions
        };
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    private static void AddSuggestion(List<DirectorAssistantSuggestionDto> suggestions, DirectorAssistantSuggestionDto suggestion)
    {
        if (suggestions.Any(existing =>
                string.Equals(existing.OperationType, suggestion.OperationType, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(existing.PayloadJson, suggestion.PayloadJson, StringComparison.Ordinal)))
        {
            return;
        }

        suggestions.Add(suggestion);
    }

    private static DirectorAssistantSuggestionDto CreateAddAssetSuggestion(DirectorAssetDto asset)
    {
        return new DirectorAssistantSuggestionDto
        {
            Title = "Place first ready asset on timeline",
            Rationale = $"Places {asset.Name} on track 0 from the timeline start as the foundation for the patch.",
            OperationType = "add-asset-to-timeline",
            PayloadJson = JsonSerializer.Serialize(new
            {
                assetId = asset.AssetId,
                trackIndex = 0,
                startSeconds = 0,
                sourceInSeconds = 0,
                durationSeconds = Math.Max(1, Math.Round(Math.Min(asset.DurationSeconds ?? 10, 10), 2))
            }, JsonOptions)
        };
    }

    private static DirectorAssistantSuggestionDto CreateTrimSuggestion(DirectorAssetDto asset)
    {
        return new DirectorAssistantSuggestionDto
        {
            Title = "Trim current clip for a short preview",
            Rationale = "Trims the current clip to a short range for faster validation before submit/execution.",
            OperationType = "trim-clip",
            PayloadJson = JsonSerializer.Serialize(new
            {
                assetId = asset.AssetId,
                sourceInSeconds = 0,
                durationSeconds = Math.Max(1, Math.Round(Math.Min(asset.DurationSeconds ?? 6, 3), 2))
            }, JsonOptions)
        };
    }

    private static DirectorAssistantSuggestionDto CreatePreviewExportSuggestion()
    {
        return new DirectorAssistantSuggestionDto
        {
            Title = "Prepare preview export request",
            Rationale = "Preview/export must be an explicit operation before execution, not an inline render.",
            OperationType = "export-video",
            PayloadJson = JsonSerializer.Serialize(new
            {
                format = "mp4",
                preset = "preview"
            }, JsonOptions)
        };
    }

    private static DirectorAssetDto? ResolveTrimAsset(
        DirectorPatchOperationDto? latestTimelineOperation,
        IReadOnlyCollection<DirectorAssetDto> readyAssets)
    {
        if (latestTimelineOperation is not null &&
            TryReadGuid(latestTimelineOperation.PayloadJson, "assetId") is { } assetId)
        {
            return readyAssets.FirstOrDefault(asset => asset.AssetId == assetId);
        }

        return readyAssets.FirstOrDefault();
    }

    private static Guid? TryReadGuid(string payloadJson, string propertyName)
    {
        try
        {
            using var document = JsonDocument.Parse(payloadJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(propertyName, out var property) ||
                property.ValueKind != JsonValueKind.String ||
                !Guid.TryParse(property.GetString(), out var value))
            {
                return null;
            }

            return value;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void AddExecutionNextActions(
        List<DirectorAssistantNextActionDto> nextActions,
        DirectorExecution.Application.Dto.DirectorExecutionDto execution)
    {
        if (string.Equals(execution.Status, "planned", StringComparison.OrdinalIgnoreCase))
        {
            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Run ready nodes",
                Details = "Execution plan is ready. Run ready nodes to get the preview/export artifact.",
                ActionKey = "run-ready-nodes"
            });
            return;
        }

        if (string.Equals(execution.Status, "running", StringComparison.OrdinalIgnoreCase))
        {
            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Monitor running execution",
                Details = "Execution is running. Check node progress and artifact list before proceeding.",
                ActionKey = "monitor-execution"
            });
            return;
        }

        if (string.Equals(execution.Status, "failed", StringComparison.OrdinalIgnoreCase))
        {
            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Retry failed execution",
                Details = "Fix the failure cause, then retry and run ready nodes for this execution.",
                ActionKey = "retry-execution"
            });
            return;
        }

        if (string.Equals(execution.Status, "succeeded", StringComparison.OrdinalIgnoreCase))
        {
            if (execution.Artifacts.Count > 0)
            {
                nextActions.Add(new DirectorAssistantNextActionDto
                {
                    Title = "Promote generated artifact",
                    Details = "Execution completed successfully. Promote the preview/export artifact to the asset bin for reuse in a new patch.",
                    ActionKey = "promote-artifact"
                });
            }

            nextActions.Add(new DirectorAssistantNextActionDto
            {
                Title = "Start the next editing patch",
                Details = "After a successful execution, the next draft patch can be built from original or promoted assets.",
                ActionKey = "start-next-patch"
            });
        }
    }
}
