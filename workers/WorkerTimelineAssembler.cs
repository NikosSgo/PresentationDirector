using System.Text.Json;

namespace DirectorWorkers;

/// <summary>
/// Reconstructs timeline state from execution instruction JSONs.
/// Mirror of the monolith's TimelineAssembler — zero monolith dependencies.
/// No new entities — derived entirely from operations in execution order.
/// </summary>
public sealed class WorkerTimelineAssembler
{
    private static readonly JsonDocumentOptions JsonOptions = new()
    {
        AllowTrailingCommas = true,
        CommentHandling = JsonCommentHandling.Skip
    };

    public WorkerTimelineState Assemble(IReadOnlyList<ExecutionNodeInstruction> nodes)
    {
        var state = new WorkerTimelineState();
        foreach (var node in nodes.OrderBy(n => n.SortOrder))
        {
            ApplyOperation(state, node);
        }
        return state;
    }

    private static void ApplyOperation(WorkerTimelineState state, ExecutionNodeInstruction node)
    {
        using var doc = JsonDocument.Parse(node.InstructionJson, JsonOptions);
        var root = doc.RootElement;

        // Prefer reading domain fields from the nested "payload" object (canonical shape).
        // Fall back to root for older/alternative instruction shapes.
        var payload = root.TryGetProperty("payload", out var p) && p.ValueKind == JsonValueKind.Object
            ? p
            : root;

        // Operation identity comes from "patchOperationId" at root; fall back to "operationId".
        var opId = TryGetString(root, "patchOperationId") ?? TryGetString(root, "operationId");

        switch (node.OperationType)
        {
            case "add-track":
                ApplyAddTrack(state, payload, opId, node);
                break;
            case "remove-track":
                ApplyRemoveTrack(state, payload);
                break;
            case "reorder-track":
                ApplyReorderTrack(state, payload);
                break;
            case "update-track":
                ApplyUpdateTrack(state, payload);
                break;
            case "add-asset-to-timeline":
                ApplyAddAssetToTimeline(state, payload, opId, node);
                break;
            case "remove-clip":
                ApplyRemoveClip(state, payload);
                break;
            case "move-clip":
                ApplyMoveClip(state, payload);
                break;
            case "trim-clip":
                ApplyTrimClip(state, payload);
                break;
            case "split-clip":
                ApplySplitClip(state, payload, opId);
                break;
            case "merge-clips":
                ApplyMergeClips(state, payload, opId);
                break;
            case "set-clip-speed":
            case "set-clip-volume":
            case "set-clip-transform":
            case "set-clip-enabled":
            case "set-clip-crop":
            case "set-clip-motion-blur":
            case "set-clip-fade":
                ApplyClipPropertyChange(state, node.OperationType, payload);
                break;
            case "add-transition":
                ApplyAddTransition(state, payload, opId);
                break;
            case "update-transition":
                ApplyUpdateTransition(state, payload);
                break;
            case "remove-transition":
                ApplyRemoveTransition(state, payload);
                break;
            case "add-subtitle-track":
                ApplyAddSubtitleTrack(state, payload);
                break;
            case "add-keyframe":
                ApplyAddKeyframe(state, payload, opId);
                break;
            case "add-ken-burns":
                ApplyAddKenBurns(state, payload, opId);
                break;
            case "add-focus-region":
                ApplyAddFocusRegion(state, payload, opId);
                break;
            case "remove-keyframe":
                ApplyRemoveKeyframe(state, payload);
                break;
            case "add-spotlight":
                ApplyAddSpotlight(state, payload, opId);
                break;
            case "remove-spotlight":
                ApplyRemoveSpotlight(state, payload);
                break;
            case "add-text":
                ApplyAddText(state, payload, opId);
                break;
            case "remove-text":
                ApplyRemoveText(state, payload);
                break;
            case "add-marker":
            case "remove-marker":
                break;
            case "set-work-area":
                ApplySetWorkArea(state, payload);
                break;
            case "add-motion-graphic":
                ApplyAddMotionGraphic(state, payload, opId);
                break;
        }
    }

    private static void ApplyAddMotionGraphic(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        state.MotionGraphics.Add(new WorkerMotionGraphicState
        {
            GraphicId       = TryGetString(payload, "graphicId") ?? opId ?? Guid.NewGuid().ToString(),
            CompositionId   = TryGetString(payload, "compositionId") ?? string.Empty,
            StartSeconds    = TryGetDouble(payload, "startSeconds") ?? 0,
            DurationSeconds = TryGetDouble(payload, "durationSeconds") ?? 3,
            StorageKey      = TryGetString(payload, "storageKey") ?? string.Empty,
            Prompt          = TryGetString(payload, "prompt") ?? string.Empty,
        });
    }

    private static void ApplyAddTrack(WorkerTimelineState state, JsonElement payload, string? opId, ExecutionNodeInstruction node)
    {
        state.Tracks.Add(new WorkerTrackState
        {
            // Frontend sends trackId/type/index; older protocol shapes use opId/kind/sortOrder.
            TrackId = TryGetString(payload, "trackId") ?? opId ?? Guid.NewGuid().ToString(),
            Kind = TryGetString(payload, "kind") ?? TryGetString(payload, "type") ?? "video",
            SortOrder = TryGetInt(payload, "sortOrder") ?? TryGetInt(payload, "index") ?? state.Tracks.Count
        });
    }

    private static void ApplyRemoveTrack(WorkerTimelineState state, JsonElement payload)
    {
        var trackId = TryGetString(payload, "targetOperationId");
        if (trackId is not null)
            state.Tracks.RemoveAll(t => t.TrackId == trackId);
    }

    private static void ApplyReorderTrack(WorkerTimelineState state, JsonElement payload)
    {
        if (!payload.TryGetProperty("trackOrder", out var order) || order.ValueKind != JsonValueKind.Array)
            return;

        var index = 0;
        foreach (var item in order.EnumerateArray())
        {
            var trackId = item.GetString();
            if (trackId is null) continue;

            var track = state.Tracks.FirstOrDefault(t => t.TrackId == trackId);
            if (track is not null)
            {
                var idx = state.Tracks.IndexOf(track);
                state.Tracks[idx] = track with { SortOrder = index };
            }
            index++;
        }

        state.Tracks = state.Tracks.OrderBy(t => t.SortOrder).ToList();
    }

    private static void ApplyUpdateTrack(WorkerTimelineState state, JsonElement payload)
    {
        var trackId = TryGetString(payload, "targetOperationId");
        if (trackId is null) return;

        var track = state.Tracks.FirstOrDefault(t => t.TrackId == trackId);
        if (track is null) return;

        var idx = state.Tracks.IndexOf(track);
        state.Tracks[idx] = track with
        {
            Kind = TryGetString(payload, "kind") ?? track.Kind
        };
    }

    private static void ApplyAddAssetToTimeline(WorkerTimelineState state, JsonElement payload, string? opId, ExecutionNodeInstruction node)
    {
        var trackId = TryGetString(payload, "trackId")
            ?? TryGetString(payload, "targetOperationId");
        var trackIndex = TryGetInt(payload, "trackIndex");
        var track = trackId is not null
            ? state.Tracks.FirstOrDefault(t => t.TrackId == trackId)
            : trackIndex.HasValue
                ? state.Tracks.FirstOrDefault(t => t.SortOrder == trackIndex.Value)
                : state.Tracks.FirstOrDefault();
        if (track is null)
        {
            // No add-track ops in the patch — frontend works with synthetic tracks; mirror that.
            track = new WorkerTrackState
            {
                TrackId = trackId ?? $"track-synthetic-{trackIndex ?? 0}",
                Kind = "video",
                SortOrder = trackIndex ?? 0
            };
            state.Tracks.Add(track);
        }

        track.Clips.Add(new WorkerClipState
        {
            ClipId = opId ?? Guid.NewGuid().ToString(),
            AssetId = TryGetGuid(payload, "assetId"),
            SourceInSeconds = TryGetDouble(payload, "sourceInSeconds") ?? 0,
            DurationSeconds = TryGetDouble(payload, "durationSeconds") ?? 10,
            StartTime = TryGetDouble(payload, "startTime") ?? TryGetDouble(payload, "startSeconds") ?? 0,
            Speed = TryGetDouble(payload, "speed") ?? 1.0,
            Volume = TryGetDouble(payload, "volume") ?? 1.0,
            Enabled = TryGetBool(payload, "enabled") ?? true,
            Opacity = TryGetDouble(payload, "opacity"),
            SpatialConform = TryGetEnum<WorkerSpatialConformMode>(payload, "spatialConform") ?? WorkerSpatialConformMode.Fit,
            Transform = TryGetWorkerClipTransform(payload, "transform"),
            SourceNodeId = node.ExecutionNodeId.ToString()
        });
    }

    private static void ApplyRemoveClip(WorkerTimelineState state, JsonElement payload)
    {
        var clipId = TryGetString(payload, "targetOperationId");
        if (clipId is null) return;

        foreach (var track in state.Tracks)
        {
            // Merge segments share the merged clip id as prefix — remove the whole group.
            track.Clips.RemoveAll(c => c.ClipId == clipId || IsGroupSegment(c.ClipId, clipId));
        }
    }

    private static void ApplySplitClip(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        var clipId = TryGetString(payload, "targetOperationId");
        var splitTime = TryGetDouble(payload, "splitTime") ?? 0;
        if (clipId is null || opId is null || splitTime <= 0) return;

        foreach (var track in state.Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.ClipId == clipId);
            if (clip is null) continue;
            if (splitTime >= clip.DurationSeconds) return;

            var idx = track.Clips.IndexOf(clip);
            // Left half keeps the original id; right half id mirrors the frontend convention.
            track.Clips[idx] = clip with { DurationSeconds = splitTime };
            track.Clips.Insert(idx + 1, clip with
            {
                ClipId = $"{opId}.split",
                StartTime = clip.StartTime + splitTime,
                SourceInSeconds = clip.SourceInSeconds + splitTime,
                DurationSeconds = clip.DurationSeconds - splitTime
            });
            return;
        }
    }

    private static void ApplyMergeClips(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        if (opId is null) return;
        if (!payload.TryGetProperty("clipIds", out var idsEl) || idsEl.ValueKind != JsonValueKind.Array) return;

        var ids = idsEl.EnumerateArray()
            .Where(e => e.ValueKind == JsonValueKind.String)
            .Select(e => e.GetString()!)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();
        if (ids.Count < 2) return;

        var sources = new List<(WorkerTrackState Track, WorkerClipState Clip)>();
        foreach (var id in ids)
        {
            foreach (var track in state.Tracks)
            {
                var clip = track.Clips.FirstOrDefault(c => c.ClipId == id);
                if (clip is not null)
                {
                    sources.Add((track, clip));
                    break;
                }
            }
        }
        if (sources.Count < 2) return;

        var ordered = sources.OrderBy(s => s.Clip.StartTime).ToList();
        var targetTrackId = TryGetString(payload, "trackId");
        var targetTrack = state.Tracks.FirstOrDefault(t => t.TrackId == targetTrackId) ?? ordered[0].Track;
        var startTime = TryGetDouble(payload, "mergedStartSeconds") ?? ordered[0].Clip.StartTime;

        foreach (var (track, clip) in sources)
            track.Clips.Remove(clip);

        // The merged clip is a group of contiguous segments preserving each source clip's content
        // in timeline order. Segment ids derive from the merge operation id so follow-up ops
        // (move/remove/property changes) targeting the merged clip address the whole group.
        var offset = startTime;
        for (int i = 0; i < ordered.Count; i++)
        {
            var src = ordered[i].Clip;
            targetTrack.Clips.Add(src with
            {
                ClipId = i == 0 ? opId : $"{opId}.seg{i}",
                StartTime = offset
            });
            offset += src.DurationSeconds / (src.Speed <= 0 ? 1.0 : src.Speed);
        }
    }

    private static bool IsGroupSegment(string candidateId, string groupId) =>
        candidateId.Length > groupId.Length + 4 &&
        candidateId.StartsWith(groupId, StringComparison.Ordinal) &&
        candidateId.AsSpan(groupId.Length).StartsWith(".seg");

    private static void ApplyMoveClip(WorkerTimelineState state, JsonElement payload)
    {
        var clipId = TryGetString(payload, "targetOperationId");
        if (clipId is null) return;

        var newStartTime = TryGetDouble(payload, "startSeconds") ?? TryGetDouble(payload, "startTime");
        var newTrackId = TryGetString(payload, "trackId") ?? TryGetString(payload, "targetTrackOperationId");
        var newTrackIndex = TryGetInt(payload, "trackIndex");

        foreach (var track in state.Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.ClipId == clipId);
            if (clip is null) continue;

            var delta = newStartTime.HasValue ? newStartTime.Value - clip.StartTime : 0;
            var group = track.Clips
                .Where(c => c.ClipId == clipId || IsGroupSegment(c.ClipId, clipId))
                .ToList();
            WorkerTrackState? destTrack;
            if (newTrackId is not null)
            {
                destTrack = state.Tracks.FirstOrDefault(t => t.TrackId == newTrackId);
            }
            else if (newTrackIndex.HasValue)
            {
                destTrack = state.Tracks.FirstOrDefault(t => t.SortOrder == newTrackIndex.Value);
                if (destTrack is null)
                {
                    destTrack = new WorkerTrackState
                    {
                        TrackId = $"track-synthetic-{newTrackIndex.Value}",
                        Kind = track.Kind,
                        SortOrder = newTrackIndex.Value
                    };
                    state.Tracks.Add(destTrack);
                }
            }
            else
            {
                destTrack = null;
            }

            foreach (var member in group)
            {
                var updated = member with { StartTime = member.StartTime + delta };
                if (destTrack is not null && !ReferenceEquals(destTrack, track))
                {
                    track.Clips.Remove(member);
                    destTrack.Clips.Add(updated);
                }
                else
                {
                    track.Clips[track.Clips.IndexOf(member)] = updated;
                }
            }
            break;
        }
    }

    private static void ApplyTrimClip(WorkerTimelineState state, JsonElement payload)
    {
        var clipId = TryGetString(payload, "targetOperationId");
        if (clipId is null) return;

        foreach (var track in state.Tracks)
        {
            var clip = track.Clips.FirstOrDefault(c => c.ClipId == clipId);
            if (clip is null) continue;

            var idx = track.Clips.IndexOf(clip);
            var sourceIn = TryGetDouble(payload, "sourceInSeconds") ?? clip.SourceInSeconds;
            var duration = TryGetDouble(payload, "durationSeconds") ?? clip.DurationSeconds;
            var startTime = TryGetDouble(payload, "startSeconds") ?? clip.StartTime;
            track.Clips[idx] = clip with
            {
                SourceInSeconds = sourceIn,
                DurationSeconds = duration,
                StartTime = startTime
            };
            break;
        }
    }

    private static void ApplyClipPropertyChange(WorkerTimelineState state, string operationType, JsonElement payload)
    {
        var clipId = TryGetString(payload, "targetOperationId");
        if (clipId is null) return;

        foreach (var track in state.Tracks)
        {
            var group = track.Clips
                .Where(c => c.ClipId == clipId || IsGroupSegment(c.ClipId, clipId))
                .ToList();
            if (group.Count == 0) continue;

            foreach (var clip in group)
            {
                var idx = track.Clips.IndexOf(clip);
                var updated = clip;
                switch (operationType)
                {
                    case "set-clip-speed":
                        updated = clip with { Speed = TryGetDouble(payload, "speed") ?? clip.Speed };
                        break;
                    case "set-clip-volume":
                        updated = clip with { Volume = TryGetDouble(payload, "volume") ?? clip.Volume };
                        break;
                    case "set-clip-enabled":
                        updated = clip with { Enabled = TryGetBool(payload, "enabled") ?? clip.Enabled };
                        break;
                    case "set-clip-transform":
                        // Two payload shapes: nested "transform" object (AI/protocol) or flat
                        // posX/posY/scale/rotation/opacity fields (frontend transform panel).
                        updated = clip with
                        {
                            SpatialConform = TryGetEnum<WorkerSpatialConformMode>(payload, "spatialConform") ?? clip.SpatialConform,
                            Transform = TryGetWorkerClipTransform(payload, "transform")
                                ?? TryGetFlatTransform(payload)
                                ?? clip.Transform,
                            Opacity = TryGetDouble(payload, "opacity") ?? clip.Opacity
                        };
                        break;
                    case "set-clip-motion-blur":
                        updated = clip with { MotionBlur = TryGetDouble(payload, "amount") ?? clip.MotionBlur };
                        break;
                    case "set-clip-fade":
                        updated = clip with
                        {
                            FadeInSeconds = Math.Max(0, TryGetDouble(payload, "fadeInSeconds") ?? clip.FadeInSeconds),
                            FadeOutSeconds = Math.Max(0, TryGetDouble(payload, "fadeOutSeconds") ?? clip.FadeOutSeconds)
                        };
                        break;
                    case "set-clip-crop":
                        break;
                }
                track.Clips[idx] = updated;
            }
            break;
        }
    }

    private static WorkerClipTransformState? TryGetFlatTransform(JsonElement payload)
    {
        var scale = TryGetDouble(payload, "scale");
        var posX = TryGetDouble(payload, "posX");
        var posY = TryGetDouble(payload, "posY");
        var rotation = TryGetDouble(payload, "rotation");
        if (scale is null && posX is null && posY is null && rotation is null)
            return null;

        return new WorkerClipTransformState
        {
            ScaleX = scale ?? 1.0,
            ScaleY = scale ?? 1.0,
            PositionX = posX ?? 0,
            PositionY = posY ?? 0,
            Rotation = rotation ?? 0
        };
    }

    private static void ApplyAddTransition(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        // Field names must match the patch payload emitted by the frontend
        // (handleAddTransition in DirectorEditorPage.vue): transitionId, type,
        // fromOpId, toOpId, duration. fromOpId/toOpId are clip operation ids and
        // align with ClipState.ClipId (= patchOperationId).
        state.Transitions.Add(new WorkerTransitionState
        {
            TransitionId = TryGetString(payload, "transitionId") ?? opId ?? Guid.NewGuid().ToString(),
            Type = TryGetString(payload, "type") ?? "cross-dissolve",
            DurationSeconds = TryGetDouble(payload, "duration") ?? 1.0,
            FromClipId = TryGetString(payload, "fromOpId") ?? string.Empty,
            ToClipId = TryGetString(payload, "toOpId") ?? string.Empty
        });
    }

    private static void ApplyUpdateTransition(WorkerTimelineState state, JsonElement payload)
    {
        var transitionId = TryGetString(payload, "transitionId");
        if (transitionId is null) return;

        var idx = state.Transitions.FindIndex(t => t.TransitionId == transitionId);
        if (idx < 0) return;

        state.Transitions[idx] = state.Transitions[idx] with
        {
            Type = TryGetString(payload, "type") ?? state.Transitions[idx].Type,
            DurationSeconds = TryGetDouble(payload, "duration") ?? state.Transitions[idx].DurationSeconds
        };
    }

    private static void ApplyRemoveTransition(WorkerTimelineState state, JsonElement payload)
    {
        // Frontend remove payload carries { transitionId }.
        var transitionId = TryGetString(payload, "transitionId") ?? TryGetString(payload, "targetOperationId");
        if (transitionId is not null)
            state.Transitions.RemoveAll(t => t.TransitionId == transitionId);
    }

    private static void ApplyAddSubtitleTrack(WorkerTimelineState state, JsonElement payload)
    {
        if (payload.TryGetProperty("srtContent", out var srtProp) && srtProp.ValueKind == JsonValueKind.String)
            state.SubtitlesSrt = srtProp.GetString();

        state.SubtitleMode = TryGetString(payload, "mode") ?? "hard";

        // Support both nested { style: {...} } and flat props sent directly in payload
        var styleSrc = payload.TryGetProperty("style", out var styleProp) && styleProp.ValueKind == JsonValueKind.Object
            ? styleProp
            : payload;

        state.SubtitleStyle = new WorkerSubtitleStyle
        {
            FontSize     = TryGetInt(styleSrc, "fontSize") ?? 22,
            FontName     = TryGetString(styleSrc, "fontName") ?? "Arial",
            PrimaryColor = TryGetString(styleSrc, "primaryColor") ?? "#FFFFFF",
            OutlineColor = TryGetString(styleSrc, "outlineColor") ?? "#000000",
            OutlineWidth = TryGetDouble(styleSrc, "outlineWidth") ?? 2,
            Position     = TryGetString(styleSrc, "position") ?? "bottom-center",
            MarginBottom = TryGetInt(styleSrc, "marginBottom") ?? 30,
            Bold         = TryGetBool(styleSrc, "bold") ?? false,
        };
    }

    private static void ApplySetWorkArea(WorkerTimelineState state, JsonElement payload)
    {
        state.WorkArea = new WorkerWorkAreaState
        {
            StartTime = TryGetDouble(payload, "startTime") ?? 0,
            EndTime = TryGetDouble(payload, "endTime") ?? 0
        };
    }

    private static void ApplyAddKeyframe(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        var targetClipId = TryGetString(payload, "targetOperationId");
        if (targetClipId is null) return;

        var property = TryGetString(payload, "property");
        if (property is null) return;

        var timeSeconds = TryGetDouble(payload, "timeSeconds");
        var value = TryGetDouble(payload, "value");
        if (timeSeconds is null || value is null) return;

        var clip = state.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.ClipId == targetClipId);
        if (clip is null) return;

        double cp1x = 0.4, cp1y = 0, cp2x = 0.2, cp2y = 1.0;
        if (payload.TryGetProperty("controlPoint1", out var cp1) && cp1.ValueKind == JsonValueKind.Object)
        {
            cp1x = TryGetDouble(cp1, "x") ?? cp1x;
            cp1y = TryGetDouble(cp1, "y") ?? cp1y;
        }
        if (payload.TryGetProperty("controlPoint2", out var cp2) && cp2.ValueKind == JsonValueKind.Object)
        {
            cp2x = TryGetDouble(cp2, "x") ?? cp2x;
            cp2y = TryGetDouble(cp2, "y") ?? cp2y;
        }

        clip.Keyframes.Add(new WorkerKeyframe
        {
            Id          = opId ?? Guid.NewGuid().ToString(),
            Property    = property,
            TimeSeconds = timeSeconds.Value,
            Value       = value.Value,
            Easing      = TryGetString(payload, "easing") ?? "linear",
            Cp1X = cp1x, Cp1Y = cp1y,
            Cp2X = cp2x, Cp2Y = cp2y,
        });
    }

    // High-level "Ken Burns" camera move: one operation → the equivalent zoom/pan keyframes on
    // the clip (start → end). Lets the agent (and the UI) express a cinematic move in a single op
    // instead of six raw keyframes. The clip's existing easing/camera rhythm is reused at render.
    private static void ApplyAddKenBurns(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        var targetClipId = TryGetString(payload, "targetOperationId");
        if (targetClipId is null) return;

        var clip = state.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.ClipId == targetClipId);
        if (clip is null) return;

        var zoomFrom = TryGetDouble(payload, "zoomFrom") ?? 1.0;
        var zoomTo   = TryGetDouble(payload, "zoomTo")   ?? 1.15;
        var panFromX = TryGetDouble(payload, "panFromX") ?? 0.5;
        var panToX   = TryGetDouble(payload, "panToX") ?? TryGetDouble(payload, "panX") ?? 0.5;
        var panFromY = TryGetDouble(payload, "panFromY") ?? 0.5;
        var panToY   = TryGetDouble(payload, "panToY") ?? TryGetDouble(payload, "panY") ?? 0.5;

        // Keyframe time runs in on-screen (speed-adjusted) seconds.
        var dur = clip.DurationSeconds / (clip.Speed <= 0 ? 1.0 : clip.Speed);
        var easing = TryGetString(payload, "easing") ?? "camera-punch";
        var baseId = opId ?? Guid.NewGuid().ToString();

        void Add(string prop, double t, double v) => clip.Keyframes.Add(new WorkerKeyframe
        {
            Id = $"{baseId}-{prop}-{(t <= 0 ? "0" : "1")}",
            Property = prop, TimeSeconds = t, Value = v, Easing = easing,
            Cp1X = 0.4, Cp1Y = 0, Cp2X = 0.2, Cp2Y = 1.0,
        });

        Add("zoom", 0, zoomFrom); Add("zoom", dur, zoomTo);
        Add("panX", 0, panFromX); Add("panX", dur, panToX);
        Add("panY", 0, panFromY); Add("panY", dur, panToY);
    }

    // Deterministic VLM-friendly camera: aim at a region given its bbox [x,y,w,h] (0..1, the
    // VLM's own coordinates). The worker computes the pan centre AND the zoom that frames the
    // box from its size, so the model only has to hand over the box — no error-prone arithmetic.
    //   • one bbox        → smooth push-in: zoom 1.0 → fit, centred on the box the whole way.
    //   • bbox + fromBbox → glide A→B: pans from fromBbox centre to bbox centre, zoom eased
    //     between the two box-fit zooms (e.g. chat input → AI answer).
    private static void ApplyAddFocusRegion(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        var targetClipId = TryGetString(payload, "targetOperationId");
        if (targetClipId is null) return;

        var clip = state.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.ClipId == targetClipId);
        if (clip is null) return;

        if (!TryGetBbox(payload, "bbox", out var toBox)) return;   // bbox is required
        var fill = Math.Clamp(TryGetDouble(payload, "fill") ?? 0.82, 0.4, 0.95);
        var (toCx, toCy, toZoom) = RegionCamera(toBox, fill);

        // Start: a previous region (glide) or a full-frame push-in centred on the target box.
        double fromCx = toCx, fromCy = toCy, fromZoom = 1.0;
        if (TryGetBbox(payload, "fromBbox", out var fromBox))
            (fromCx, fromCy, fromZoom) = RegionCamera(fromBox, fill);

        var dur = clip.DurationSeconds / (clip.Speed <= 0 ? 1.0 : clip.Speed);
        var easing = TryGetString(payload, "easing") ?? "camera-punch";
        var baseId = opId ?? Guid.NewGuid().ToString();
        void Add(string prop, double t, double v) => clip.Keyframes.Add(new WorkerKeyframe
        {
            Id = $"{baseId}-{prop}-{(t <= 0 ? "0" : "1")}",
            Property = prop, TimeSeconds = t, Value = v, Easing = easing,
            Cp1X = 0.4, Cp1Y = 0, Cp2X = 0.2, Cp2Y = 1.0,
        });

        Add("zoom", 0, fromZoom); Add("zoom", dur, toZoom);
        Add("panX", 0, fromCx);   Add("panX", dur, toCx);
        Add("panY", 0, fromCy);   Add("panY", dur, toCy);
    }

    // Pan centre + box-fitting zoom from a bbox. zoom makes the box fill ~`fill` of the frame:
    // the crop covers 1/zoom of the frame in each (frame-normalised) axis, so 1/zoom = max(w,h)/fill
    // leaves a (1-fill) margin around the box. Clamped so screen-recording upscale stays acceptable.
    private static (double cx, double cy, double zoom) RegionCamera((double x, double y, double w, double h) b, double fill)
    {
        var cx = Math.Clamp(b.x + b.w / 2, 0, 1);
        var cy = Math.Clamp(b.y + b.h / 2, 0, 1);
        var span = Math.Max(Math.Max(b.w, b.h), 0.05);   // guard tiny/zero boxes
        var zoom = Math.Clamp(fill / span, 1.12, 1.85);
        return (cx, cy, zoom);
    }

    // Parses a bbox payload field: a JSON array [x,y,w,h] of 4 numbers (0..1).
    private static bool TryGetBbox(JsonElement payload, string key, out (double x, double y, double w, double h) box)
    {
        box = default;
        if (!payload.TryGetProperty(key, out var arr) || arr.ValueKind != JsonValueKind.Array) return false;
        var nums = arr.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.Number).Select(e => e.GetDouble()).ToList();
        if (nums.Count < 4) return false;
        box = (nums[0], nums[1], nums[2], nums[3]);
        return true;
    }

    private static void ApplyAddSpotlight(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        var targetClipId = TryGetString(payload, "targetOperationId");
        if (targetClipId is null) return;

        var clip = state.Tracks.SelectMany(t => t.Clips).FirstOrDefault(c => c.ClipId == targetClipId);
        if (clip is null) return;

        clip.Spotlights.Add(new WorkerSpotlightState
        {
            Id              = opId ?? Guid.NewGuid().ToString(),
            X               = TryGetDouble(payload, "x") ?? 0.3,
            Y               = TryGetDouble(payload, "y") ?? 0.3,
            W               = TryGetDouble(payload, "w") ?? 0.4,
            H               = TryGetDouble(payload, "h") ?? 0.4,
            Feather         = TryGetDouble(payload, "feather") ?? 0.1,
            Intensity       = TryGetDouble(payload, "intensity") ?? 0.6,
            StartSeconds    = TryGetDouble(payload, "startSeconds"),
            DurationSeconds = TryGetDouble(payload, "durationSeconds"),
        });
    }

    private static void ApplyRemoveSpotlight(WorkerTimelineState state, JsonElement payload)
    {
        var targetId = TryGetString(payload, "targetOperationId");
        if (targetId is null) return;
        foreach (var clip in state.Tracks.SelectMany(t => t.Clips))
        {
            var idx = clip.Spotlights.FindIndex(s => s.Id == targetId);
            if (idx >= 0) { clip.Spotlights.RemoveAt(idx); return; }
        }
    }

    private static void ApplyAddText(WorkerTimelineState state, JsonElement payload, string? opId)
    {
        state.TextOverlays.Add(new WorkerTextOverlayState
        {
            TextId            = TryGetString(payload, "textId") ?? opId ?? Guid.NewGuid().ToString(),
            Text              = TryGetString(payload, "text") ?? string.Empty,
            FontSize          = TryGetInt(payload, "fontSize") ?? 48,
            Color             = TryGetString(payload, "color") ?? "#FFFFFF",
            X                 = TryGetDouble(payload, "x") ?? 0.5,
            Y                 = TryGetDouble(payload, "y") ?? 0.85,
            StartSeconds      = TryGetDouble(payload, "startSeconds") ?? 0,
            DurationSeconds   = TryGetDouble(payload, "durationSeconds") ?? 3,
            BackgroundColor   = TryGetString(payload, "backgroundColor"),
            BackgroundOpacity = TryGetDouble(payload, "backgroundOpacity") ?? 0.5,
            OutlineWidth      = TryGetDouble(payload, "outlineWidth") ?? 2,
            OutlineColor      = TryGetString(payload, "outlineColor") ?? "#000000",
            Bold              = TryGetBool(payload, "bold") ?? false,
            Animation         = TryGetString(payload, "animation") ?? "none",
        });
    }

    private static void ApplyRemoveText(WorkerTimelineState state, JsonElement payload)
    {
        var targetId = TryGetString(payload, "textId") ?? TryGetString(payload, "targetOperationId");
        if (targetId is not null)
            state.TextOverlays.RemoveAll(t => t.TextId == targetId);
    }

    private static void ApplyRemoveKeyframe(WorkerTimelineState state, JsonElement payload)
    {
        // targetOperationId is the patchOperationId of the add-keyframe op (= WorkerKeyframe.Id)
        var targetId = TryGetString(payload, "targetOperationId");
        if (targetId is null) return;

        foreach (var track in state.Tracks)
            foreach (var clip in track.Clips)
            {
                var idx = clip.Keyframes.FindIndex(k => k.Id == targetId);
                if (idx >= 0) { clip.Keyframes.RemoveAt(idx); return; }
            }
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

    private static int? TryGetInt(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Number)
            return null;
        return el.TryGetInt32(out var result) ? result : null;
    }

    private static string? TryGetString(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.String)
            return null;
        return el.GetString();
    }

    private static bool? TryGetBool(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || (el.ValueKind != JsonValueKind.True && el.ValueKind != JsonValueKind.False))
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

    private static WorkerClipTransformState? TryGetWorkerClipTransform(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out var el) || el.ValueKind != JsonValueKind.Object)
            return null;

        return new WorkerClipTransformState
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

/// <summary>
/// Lightweight node instruction used by WorkerTimelineAssembler.
/// </summary>
public sealed record ExecutionNodeInstruction(
    Guid ExecutionNodeId,
    string OperationType,
    string InstructionJson,
    int SortOrder);
