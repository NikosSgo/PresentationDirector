using System.Text.Json;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

/// <summary>
/// Reconstructs timeline state from execution plan nodes.
/// No new entities — derived entirely from operations in execution order.
/// </summary>
public sealed class TimelineAssembler
{
    public TimelineState Assemble(IReadOnlyCollection<DirectorExecutionNodeModel> nodes)
    {
        var state = new TimelineState();
        var orderedNodes = nodes
            .OrderBy(n => n.SortOrder)
            .ThenBy(n => n.CreatedAt)
            .ToList();

        foreach (var node in orderedNodes)
        {
            ApplyOperation(state, node);
        }

        return state;
    }

    private static void ApplyOperation(TimelineState state, DirectorExecutionNodeModel node)
    {
        using var doc = JsonDocument.Parse(node.InstructionJson);
        var root = doc.RootElement;

        switch (node.OperationType)
        {
            case "add-track":
                ApplyAddTrack(state, root);
                break;
            case "remove-track":
                ApplyRemoveTrack(state, root);
                break;
            case "reorder-track":
                ApplyReorderTrack(state, root);
                break;
            case "update-track":
                ApplyUpdateTrack(state, root);
                break;
            case "add-asset-to-timeline":
                ApplyAddAssetToTimeline(state, root, node);
                break;
            case "remove-clip":
                ApplyRemoveClip(state, root);
                break;
            case "move-clip":
                ApplyMoveClip(state, root);
                break;
            case "trim-clip":
                ApplyTrimClip(state, root);
                break;
            case "split-clip":
                break;
            case "merge-clips":
                break;
            case "set-clip-speed":
            case "set-clip-volume":
            case "set-clip-transform":
            case "set-clip-enabled":
            case "set-clip-crop":
                ApplyClipPropertyChange(state, node.OperationType, root);
                break;
            case "add-transition":
                ApplyAddTransition(state, root);
                break;
            case "update-transition":
                ApplyUpdateTransition(state, root);
                break;
            case "remove-transition":
                ApplyRemoveTransition(state, root);
                break;
            case "add-marker":
            case "remove-marker":
                break;
            case "set-work-area":
                ApplySetWorkArea(state, root);
                break;
        }
    }

    private static void ApplyAddTrack(TimelineState state, JsonElement root)
    {
        state.Tracks.Add(new TrackState
        {
            TrackId = root.TryGetProperty("operationId", out var opId)
                ? opId.GetString() ?? Guid.NewGuid().ToString()
                : Guid.NewGuid().ToString(),
            Kind = root.TryGetProperty("kind", out var kind) ? kind.GetString() ?? "video" : "video",
            SortOrder = root.TryGetProperty("sortOrder", out var sort) ? sort.GetInt32() : state.Tracks.Count
        });
    }

    private static void ApplyRemoveTrack(TimelineState state, JsonElement root)
    {
        var trackId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : null;
        if (trackId is not null)
            state.Tracks.RemoveAll(t => t.TrackId == trackId);
    }

    private static void ApplyReorderTrack(TimelineState state, JsonElement root)
    {
        // Reorder tracks by newSortOrder array; for simplicity, update each track's SortOrder.
        if (!root.TryGetProperty("trackOrder", out var order) || order.ValueKind != JsonValueKind.Array)
            return;

        var index = 0;
        foreach (var item in order.EnumerateArray())
        {
            var trackId = item.GetString();
            if (trackId is null) continue;

            var track = state.Tracks.FirstOrDefault(t => t.TrackId == trackId);
            if (track is not null)
            {
                // TrackState.SortOrder is init-only; we need to replace the track entry.
                var idx = state.Tracks.IndexOf(track);
                state.Tracks[idx] = track with { SortOrder = index };
            }
            index++;
        }

        state.Tracks = state.Tracks.OrderBy(t => t.SortOrder).ToList();
    }

    private static void ApplyUpdateTrack(TimelineState state, JsonElement root)
    {
        var trackId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : null;
        if (trackId is null) return;

        var track = state.Tracks.FirstOrDefault(t => t.TrackId == trackId);
        if (track is null) return;

        var idx = state.Tracks.IndexOf(track);
        state.Tracks[idx] = track with
        {
            Kind = root.TryGetProperty("kind", out var kind) ? kind.GetString() ?? track.Kind : track.Kind
        };
    }

    private static void ApplyAddAssetToTimeline(TimelineState state, JsonElement root, DirectorExecutionNodeModel node)
    {
        var trackId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : state.Tracks.FirstOrDefault()?.TrackId;
        var track = state.Tracks.FirstOrDefault(t => t.TrackId == trackId);
        if (track is null) return;

        track.Clips.Add(new ClipState
        {
            ClipId = root.TryGetProperty("operationId", out var opId)
                ? opId.GetString() ?? Guid.NewGuid().ToString()
                : Guid.NewGuid().ToString(),
            AssetId = TryGetGuid(root, "assetId"),
            SourceInSeconds = TryGetDouble(root, "sourceInSeconds") ?? 0,
            DurationSeconds = TryGetDouble(root, "durationSeconds") ?? 10,
            StartTime = TryGetDouble(root, "startTime") ?? 0,
            Speed = TryGetDouble(root, "speed") ?? 1.0,
            Volume = TryGetDouble(root, "volume") ?? 1.0,
            Enabled = TryGetBool(root, "enabled") ?? true,
            Opacity = TryGetDouble(root, "opacity") ?? 1.0,
            SpatialConform = TryGetEnum<SpatialConformMode>(root, "spatialConform") ?? SpatialConformMode.Fit,
            Transform = TryGetClipTransform(root, "transform"),
            SourceNodeId = node.Id.ToString()
        });
    }

    private static void ApplyRemoveClip(TimelineState state, JsonElement root)
    {
        var clipId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : null;
        if (clipId is null) return;

        foreach (var track in state.Tracks)
        {
            track.Clips.RemoveAll(c => c.ClipId == clipId);
        }
    }

    private static void ApplyMoveClip(TimelineState state, JsonElement root)
    {
        var clipId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : null;
        if (clipId is null) return;

        var newStartTime = TryGetDouble(root, "startTime");
        var newTrackId = root.TryGetProperty("targetTrackOperationId", out var trackTarget)
            ? trackTarget.GetString() : null;

        foreach (var track in state.Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.ClipId == clipId);
            if (clip is null) continue;

            var idx = track.Clips.IndexOf(clip);
            var updated = clip;
            if (newStartTime.HasValue)
                updated = updated with { StartTime = newStartTime.Value };

            track.Clips[idx] = updated;

            if (newTrackId is not null)
            {
                track.Clips.RemoveAt(idx);
                var destTrack = state.Tracks.FirstOrDefault(t => t.TrackId == newTrackId);
                if (destTrack is not null)
                    destTrack.Clips.Add(updated);
            }
            break;
        }
    }

    private static void ApplyTrimClip(TimelineState state, JsonElement root)
    {
        var clipId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : null;
        if (clipId is null) return;

        foreach (var track in state.Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.ClipId == clipId);
            if (clip is null) continue;

            var idx = track.Clips.IndexOf(clip);
            var sourceIn = TryGetDouble(root, "sourceInSeconds") ?? clip.SourceInSeconds;
            var duration = TryGetDouble(root, "durationSeconds") ?? clip.DurationSeconds;
            track.Clips[idx] = clip with
            {
                SourceInSeconds = sourceIn,
                DurationSeconds = duration
            };
            break;
        }
    }

    private static void ApplyClipPropertyChange(TimelineState state, string operationType, JsonElement root)
    {
        var clipId = root.TryGetProperty("targetOperationId", out var target)
            ? target.GetString() : null;
        if (clipId is null) return;

        foreach (var track in state.Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.ClipId == clipId);
            if (clip is null) continue;

            var idx = track.Clips.IndexOf(clip);
            var updated = clip;
            switch (operationType)
            {
                case "set-clip-speed":
                    updated = clip with { Speed = TryGetDouble(root, "speed") ?? clip.Speed };
                    break;
                case "set-clip-volume":
                    updated = clip with { Volume = TryGetDouble(root, "volume") ?? clip.Volume };
                    break;
                case "set-clip-enabled":
                    updated = clip with { Enabled = TryGetBool(root, "enabled") ?? clip.Enabled };
                    break;
                case "set-clip-transform":
                    updated = clip with
                    {
                        SpatialConform = TryGetEnum<SpatialConformMode>(root, "spatialConform") ?? clip.SpatialConform,
                        Transform = TryGetClipTransform(root, "transform") ?? clip.Transform
                    };
                    break;
                case "set-clip-crop":
                    break;
            }
            track.Clips[idx] = updated;
            break;
        }
    }

    private static void ApplyAddTransition(TimelineState state, JsonElement root)
    {
        // Field names must match the patch payload emitted by the frontend
        // (handleAddTransition in DirectorEditorPage.vue) and validated by
        // ValidateAddTransition: transitionId, type, fromOpId, toOpId, duration.
        // fromOpId/toOpId are clip operation ids and align with ClipState.ClipId.
        state.Transitions.Add(new TransitionState
        {
            TransitionId = TryGetString(root, "transitionId")
                ?? (root.TryGetProperty("operationId", out var opId)
                    ? opId.GetString() ?? Guid.NewGuid().ToString()
                    : Guid.NewGuid().ToString()),
            Type = TryGetString(root, "type") ?? "cross-dissolve",
            DurationSeconds = TryGetDouble(root, "duration") ?? 1.0,
            FromClipId = TryGetString(root, "fromOpId") ?? string.Empty,
            ToClipId = TryGetString(root, "toOpId") ?? string.Empty
        });
    }

    private static void ApplyUpdateTransition(TimelineState state, JsonElement root)
    {
        var transitionId = TryGetString(root, "transitionId");
        if (transitionId is null) return;

        var idx = state.Transitions.FindIndex(t => t.TransitionId == transitionId);
        if (idx < 0) return;

        state.Transitions[idx] = state.Transitions[idx] with
        {
            Type = TryGetString(root, "type") ?? state.Transitions[idx].Type,
            DurationSeconds = TryGetDouble(root, "duration") ?? state.Transitions[idx].DurationSeconds
        };
    }

    private static void ApplyRemoveTransition(TimelineState state, JsonElement root)
    {
        // Frontend remove payload carries { transitionId } (see ValidateRemoveTransition).
        var transitionId = TryGetString(root, "transitionId")
            ?? (root.TryGetProperty("targetOperationId", out var target) ? target.GetString() : null);
        if (transitionId is not null)
            state.Transitions.RemoveAll(t => t.TransitionId == transitionId);
    }

    private static void ApplySetWorkArea(TimelineState state, JsonElement root)
    {
        state.WorkArea = new WorkAreaState
        {
            StartTime = TryGetDouble(root, "startTime") ?? 0,
            EndTime = TryGetDouble(root, "endTime") ?? 0
        };
    }

    private static Guid? TryGetGuid(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.String)
            return null;
        return Guid.TryParse(el.GetString(), out var result) ? result : null;
    }

    private static double? TryGetDouble(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Number)
            return null;
        return el.TryGetDouble(out var result) ? result : null;
    }

    private static string? TryGetString(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.String)
            return null;
        return el.GetString();
    }

    private static bool? TryGetBool(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.True && el.ValueKind != JsonValueKind.False)
            return null;
        return el.GetBoolean();
    }

    private static TEnum? TryGetEnum<TEnum>(JsonElement root, string property) where TEnum : struct, Enum
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Number)
            return null;
        if (el.TryGetInt32(out var val) && Enum.IsDefined(typeof(TEnum), val))
            return (TEnum)(object)val;
        return null;
    }

    private static ClipTransformState? TryGetClipTransform(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Object)
            return null;

        return new ClipTransformState
        {
            ScaleX = TryGetDouble(el, "scaleX") ?? 1.0,
            ScaleY = TryGetDouble(el, "scaleY") ?? 1.0,
            PositionX = TryGetDouble(el, "positionX") ?? 0,
            PositionY = TryGetDouble(el, "positionY") ?? 0,
            Rotation = TryGetDouble(el, "rotation") ?? 0,
            AnchorX = TryGetDouble(el, "anchorX") ?? 0.5,
            AnchorY = TryGetDouble(el, "anchorY") ?? 0.5
        };
    }
}
