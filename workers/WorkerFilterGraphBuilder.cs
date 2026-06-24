using System.Globalization;

namespace DirectorWorkers;

public sealed record InputSeek(double StartSeconds, double DurationSeconds);

public sealed class WorkerFilterGraphResult
{
    public string FilterArgs { get; init; } = string.Empty;
    public List<string> InputFiles { get; init; } = [];
    public List<InputSeek?> InputSeeks { get; init; } = [];
    /// <summary>
    /// Parallel to InputFiles. Non-null entries are already-downloaded local paths
    /// (motion graphic WebM files) — the handler skips downloading them.
    /// </summary>
    public List<string?> PredownloadedFiles { get; init; } = [];
    public int OutputWidth { get; init; } = 1280;
    public int OutputHeight { get; init; } = 720;
    public string? FinalVideoLabel { get; init; }
    public string? FinalAudioLabel { get; init; }
}

/// <summary>
/// Builds an ffmpeg filter_complex from worker timeline state.
///
/// Composition model:
/// - The first video track (lowest SortOrder) with clips is the base: its clips are
///   concatenated (or cross-faded) in StartTime order into one contiguous stream.
/// - Clips on higher video tracks are overlaid on top of the base individually, offset
///   to their timeline StartTime and enabled only for their duration.
/// - Per-clip transform (scale/rotation/position) and opacity are applied in RGBA after
///   conforming in yuv420p, then composited back: onto a black background for base-track
///   clips (keeps the concat chain alpha-free), or directly via overlay for upper tracks.
/// - Audio: base track audio is concatenated; every other clip's audio is delayed to its
///   StartTime and mixed in.
/// </summary>
public sealed class WorkerFilterGraphBuilder
{
    public WorkerFilterGraphResult Build(
        WorkerTimelineState state,
        bool preview = true,
        string? subtitleFilePath = null,
        IReadOnlyList<(WorkerMotionGraphicState Graphic, string LocalPath)>? motionGraphics = null,
        WorkerSubtitleStyle? subtitleStyle = null,
        bool draft = false,
        IReadOnlySet<string>? audiolessAssets = null,
        bool debugCamera = false,
        IReadOnlyList<(string Label, double X, double Y, double W, double H)>? debugRegions = null)
    {
        if (state.Tracks.Count == 0)
            return new WorkerFilterGraphResult { FilterArgs = "", InputFiles = [] };

        // A clip contributes no audio if it's muted OR its source has no audio stream (probed by
        // the handler). Pulling [N:a] from an audioless input crashes ffmpeg, so we emit silence
        // (base track, to keep concat timing) or skip it (other tracks).
        bool ClipIsSilent(WorkerClipState clip) =>
            clip.Volume <= 0.001
            || (audiolessAssets is not null && clip.AssetId.HasValue
                && audiolessAssets.Contains(clip.AssetId.Value.ToString()));

        var canvasWidth = state.CanvasWidth;
        var canvasHeight = state.CanvasHeight;
        // Draft: run the WHOLE filtergraph at reduced resolution (not just the output scale).
        // The heavy per-clip composite/zoompan/drawtext all operate at canvas size, so lowering
        // it here is the biggest draft speedup. Positions are normalized, so this is safe.
        if (draft && canvasWidth > 960)
        {
            var s = 960.0 / canvasWidth;
            canvasWidth = (int)Math.Round(canvasWidth * s / 2) * 2;
            canvasHeight = (int)Math.Round(canvasHeight * s / 2) * 2;
        }
        var targetWidth = preview ? Math.Min(1280, canvasWidth) : canvasWidth;
        var targetHeight = preview
            ? Math.Max(2, (int)Math.Round(targetWidth * ((double)canvasHeight / canvasWidth) / 2) * 2)
            : canvasHeight;

        var videoTracks = state.Tracks.Where(t => t.Kind == "video").OrderBy(t => t.SortOrder).ToList();
        var audioTracks = state.Tracks.Where(t => t.Kind == "audio").OrderBy(t => t.SortOrder).ToList();

        var filterParts = new List<string>();
        var inputFiles = new List<string>();
        var inputSeeks = new List<InputSeek?>();

        int inputIndex = 0;

        List<WorkerClipState> EnabledClips(WorkerTrackState track) => track.Clips
            .Where(c => c.Enabled && c.AssetId.HasValue)
            .OrderBy(c => c.StartTime)
            .ToList();

        int AddClipInput(WorkerClipState clip)
        {
            var idx = inputIndex++;
            inputFiles.Add(clip.AssetId!.Value.ToString());
            // Input-level seeking (-ss/-t before -i) instead of trim filter for fast seek
            inputSeeks.Add(new InputSeek(clip.SourceInSeconds, clip.DurationSeconds));
            return idx;
        }

        // Virtual camera (T1): a crop rectangle (the "viewport") that pans/zooms over the source and
        // is ALWAYS kept fully INSIDE the source frame — the model pro editors use (DaVinci "Dynamic
        // Zoom", Premiere/AE Transform). zoom=1 → whole frame; zoom>1 → a smaller window magnified to
        // canvas. The window's top-left is clamped to [0..iw-iw/zoom]×[0..ih-ih/zoom], so you NEVER
        // see black/blurred padding or content sliced off the edge — only real pixels. panX/panY in
        // [0,1] are the desired focus centre; if it would push the window past an edge, it sits
        // against that edge (closest framing that stays inside). No blurred-pad backdrop — for
        // screen recordings we want crisp UI, not a mushy bleed.
        //
        // Sharpness: bare zoompan crops integer pixels and snaps ±1px per frame ("earthquake"). At
        // preview quality we supersample the source first (long edge ~3840px) so each crop step is
        // sub-pixel and downscales to canvas cleanly; draft skips the supersample for speed.
        void AppendZoomPan(List<string> parts, WorkerClipState clip, string inLabel, string outLabel)
        {
            // in_time is clip-local seconds after setpts=PTS-STARTPTS. zoom/pan are continuous,
            // eased curves locked together across the whole clip (BuildCameraExprs).
            var (zExpr, cxExpr, cyExpr) = BuildCameraExprs(clip, "in_time");
            // Window top-left from the focus centre, clamped to keep the viewport inside the source.
            var xD = $"max(0,min(iw-iw/zoom,iw*({cxExpr})-(iw/zoom)/2))";
            var yD = $"max(0,min(ih-ih/zoom,ih*({cyExpr})-(ih/zoom)/2))";

            var srcLabel = inLabel;
            if (!draft)
            {
                var ss = Math.Clamp((int)Math.Round(3840.0 / Math.Max(canvasWidth, canvasHeight)), 2, 4);
                var ssl = $"_zss_{outLabel}";
                parts.Add($"[{inLabel}]scale={canvasWidth * ss}:{canvasHeight * ss}:flags=bicubic[{ssl}]");
                srcLabel = ssl;
            }
            parts.Add($"[{srcLabel}]zoompan=z='{zExpr}':x='{xD}':y='{yD}':d=1:s={canvasWidth}x{canvasHeight}:fps=30[{outLabel}]");
        }

        // ── Debug overlay (T2): see the camera & VLM, don't crop ──
        // Instead of cropping with the virtual camera, keep the FULL conformed frame and draw on it:
        // the camera START rect (green) + its centre dot, the END rect (red) + centre dot, and any
        // VLM regions (yellow box + label). Lets you SEE where the camera aims vs what the VLM marked.
        // Enabled by render payload {debugCamera:true}; regions come from {debugRegions:[{label,bbox}]}.
        void AppendCameraDebug(List<string> parts, WorkerClipState clip, string inLabel, string outLabel)
        {
            double KfFirst(string p, double d) { var k = ClipKfs(clip, p); return k.Count > 0 ? k[0].Value : d; }
            double KfLast(string p, double d)  { var k = ClipKfs(clip, p); return k.Count > 0 ? k[^1].Value : d; }

            string Rect(double zoom, double cx, double cy, string color)
            {
                zoom = Math.Max(1.0, zoom);
                double cw = canvasWidth / zoom, chh = canvasHeight / zoom;
                double x = Math.Clamp(canvasWidth * cx - cw / 2, 0, canvasWidth - cw);
                double y = Math.Clamp(canvasHeight * cy - chh / 2, 0, canvasHeight - chh);
                return $"drawbox=x={Fmt(x)}:y={Fmt(y)}:w={Fmt(cw)}:h={Fmt(chh)}:color={color}:thickness=5";
            }
            string Dot(double cx, double cy, string color) =>
                $"drawbox=x={Fmt(canvasWidth * cx - 7)}:y={Fmt(canvasHeight * cy - 7)}:w=14:h=14:color={color}:thickness=fill";

            var chain = new List<string>
            {
                Rect(KfFirst("zoom", 1), KfFirst("panX", 0.5), KfFirst("panY", 0.5), "lime@0.9"),    // START
                Rect(KfLast("zoom", 1),  KfLast("panX", 0.5),  KfLast("panY", 0.5),  "red@0.9"),     // END
                Dot(KfFirst("panX", 0.5), KfFirst("panY", 0.5), "lime@1.0"),
                Dot(KfLast("panX", 0.5),  KfLast("panY", 0.5),  "red@1.0"),
            };
            if (debugRegions is not null)
                foreach (var r in debugRegions)
                {
                    chain.Add($"drawbox=x={Fmt(r.X * canvasWidth)}:y={Fmt(r.Y * canvasHeight)}:" +
                              $"w={Fmt(r.W * canvasWidth)}:h={Fmt(r.H * canvasHeight)}:color=yellow@0.85:thickness=3");
                    chain.Add($"drawtext=fontfile=/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf:" +
                              $"text='{EscapeDrawText(r.Label)}':x={Fmt(r.X * canvasWidth + 4)}:y={Fmt(r.Y * canvasHeight + 4)}:" +
                              $"fontsize=24:fontcolor=yellow:box=1:boxcolor=black@0.5:boxborderw=4");
                }
            parts.Add($"[{inLabel}]{string.Join(",", chain)}[{outLabel}]");
        }

        // Focus-blur "spotlight": the conformed (canvas-sized, yuv420p) frame is split into a
        // sharp copy and a blurred+darkened copy; a feathered rectangular alpha mask keeps the
        // sharp region and reveals the blur elsewhere. Outside the optional time window the mask
        // is forced opaque so the frame plays fully sharp. Multiple spotlights chain in sequence.
        void AppendSpotlight(List<string> parts, WorkerClipState clip, string inLabel, string outLabel)
        {
            var shortEdge = Math.Min(canvasWidth, canvasHeight);
            var cur = inLabel;
            var list = clip.Spotlights;
            for (int i = 0; i < list.Count; i++)
            {
                var sp = list[i];
                var last = i == list.Count - 1;
                var dst = last ? outLabel : $"{outLabel}_{i}";

                // Region in pixels (clamped to frame), feather in pixels (≥1).
                double x1 = Math.Clamp(sp.X, 0, 1) * canvasWidth;
                double y1 = Math.Clamp(sp.Y, 0, 1) * canvasHeight;
                double x2 = Math.Clamp(sp.X + sp.W, 0, 1) * canvasWidth;
                double y2 = Math.Clamp(sp.Y + sp.H, 0, 1) * canvasHeight;
                double f = Math.Max(1, Math.Clamp(sp.Feather, 0, 1) * shortEdge);
                var intensity = Math.Clamp(sp.Intensity, 0, 1);
                var sigma = Fmt(4 + intensity * 24);          // blur strength
                var bright = Fmt(-0.10 * intensity);          // darken the surround
                var sat = Fmt(1 - 0.35 * intensity);          // desaturate the surround

                // Feathered rectangular mask: 1 inside, ramps to 0 over `f` px at each edge, 0 outside.
                var mask = $"clip(min(min((X-{Fmt(x1)})/{Fmt(f)},({Fmt(x2)}-X)/{Fmt(f)})," +
                           $"min((Y-{Fmt(y1)})/{Fmt(f)},({Fmt(y2)}-Y)/{Fmt(f)})),0,1)";
                // Time-gate: opaque (=full sharp) outside the spotlight window.
                string alpha;
                if (sp.StartSeconds is { } s && sp.DurationSeconds is { } d && d > 0)
                    alpha = $"if(between(T,{Fmt(s)},{Fmt(s + d)}),{mask},1)";
                else
                    alpha = mask;

                var bg = $"_spb_{dst}";
                var fg = $"_spf_{dst}";
                parts.Add($"[{cur}]split[{bg}][{fg}]");
                parts.Add($"[{bg}]gblur=sigma={sigma},eq=brightness={bright}:saturation={sat}[{bg}o]");
                parts.Add($"[{fg}]format=yuva420p,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='255*({alpha})'[{fg}o]");
                parts.Add($"[{bg}o][{fg}o]overlay=0:0:format=auto,format=yuv420p[{dst}]");
                cur = dst;
            }
        }

        // Frame-averaging motion blur: tmix runs a sliding average over the last N frames so
        // fast movement (camera punch-in/pan, or a sped-up clip) smears instead of stuttering.
        // amount in (0,1] maps to 3..7 averaged frames; weights ramp toward the newest frame so
        // the blur trails behind motion rather than lagging the whole image symmetrically.
        void AppendMotionBlur(List<string> parts, WorkerClipState clip, string inLabel, string outLabel)
        {
            int frames = Math.Clamp((int)Math.Round(2 + Math.Clamp(clip.MotionBlur, 0, 1) * 5), 2, 7);
            var weights = string.Join(" ", Enumerable.Range(1, frames)); // 1 2 3 … (newest weighted most)
            parts.Add($"[{inLabel}]tmix=frames={frames}:weights='{weights}'[{outLabel}]");
        }

        string ConformFilter(WorkerClipState clip) => clip.SpatialConform switch
        {
            // fps=30 normalizes framerate so concat doesn't duplicate frames when mixing sources
            WorkerSpatialConformMode.Fill =>
                $"scale={canvasWidth}:{canvasHeight}:force_original_aspect_ratio=increase," +
                $"crop={canvasWidth}:{canvasHeight},fps=30,setsar=1,format=yuv420p",
            WorkerSpatialConformMode.Stretch =>
                $"scale={canvasWidth}:{canvasHeight}:flags=bicubic,fps=30,setsar=1,format=yuv420p",
            WorkerSpatialConformMode.None =>
                $"scale='min({canvasWidth},iw)':'min({canvasHeight},ih)':force_original_aspect_ratio=decrease," +
                $"pad={canvasWidth}:{canvasHeight}:(ow-iw)/2:(oh-ih)/2,fps=30,setsar=1,format=yuv420p",
            _ =>
                $"scale={canvasWidth}:{canvasHeight}:force_original_aspect_ratio=decrease," +
                $"pad={canvasWidth}:{canvasHeight}:(ow-iw)/2:(oh-ih)/2,fps=30,setsar=1,format=yuv420p"
        };

        static double TimelineDuration(WorkerClipState clip) =>
            clip.DurationSeconds / (clip.Speed <= 0 ? 1.0 : clip.Speed);

        // ── Base video track: concat / xfade chain ──

        var baseTrack = videoTracks.FirstOrDefault(t => EnabledClips(t).Count > 0);
        var overlayVideoTracks = videoTracks.Where(t => !ReferenceEquals(t, baseTrack)).ToList();

        string? composedVideo = null;
        var audioMixLabels = new List<string>();

        if (baseTrack is not null)
        {
            var enabledClips = EnabledClips(baseTrack);
            var trackVideoLabels = new List<string>();
            var trackAudioLabels = new List<string>();

            foreach (var clip in enabledClips)
            {
                var clipInputIdx = AddClipInput(clip);
                var vLabel = $"v_t{baseTrack.SortOrder}_c{trackVideoLabels.Count}";
                // Input is already seeked — just reset PTS and apply speed
                var trimPts = $"setpts=(PTS-STARTPTS)/{Fmt(clip.Speed)}";
                var conform = ConformFilter(clip);
                if (NeedsComposite(clip) || NeedsZoomPan(clip) || NeedsSpotlight(clip) || NeedsMotionBlur(clip))
                {
                    // Conform in yuv420p; optionally focus-blur (spotlight), crop-zoom and
                    // motion-blur; then RGBA transform/opacity composited onto opaque black
                    // background so the concat chain stays yuv420p.
                    var src = $"_src_{vLabel}";
                    filterParts.Add($"[{clipInputIdx}:v]{trimPts},{conform}[{src}]");

                    if (NeedsSpotlight(clip))
                    {
                        var sl = $"_sl_{vLabel}";
                        AppendSpotlight(filterParts, clip, src, sl);
                        src = sl;
                    }

                    if (NeedsZoomPan(clip))
                    {
                        var zp = $"_zp_{vLabel}";
                        if (debugCamera) AppendCameraDebug(filterParts, clip, src, zp);
                        else AppendZoomPan(filterParts, clip, src, zp);
                        src = zp;
                    }

                    if (NeedsMotionBlur(clip))
                    {
                        var mb = $"_mb_{vLabel}";
                        AppendMotionBlur(filterParts, clip, src, mb);
                        src = mb;
                    }

                    if (NeedsComposite(clip))
                    {
                        var fg = $"_fg_{vLabel}";
                        var bg = $"_bg_{vLabel}";
                        filterParts.Add($"[{src}]{AnimatedTransformChain(clip)}[{fg}]");
                        filterParts.Add(
                            $"color=black:size={canvasWidth}x{canvasHeight}:rate=30:duration={Fmt(TimelineDuration(clip))}[{bg}]");
                        filterParts.Add(
                            $"[{bg}][{fg}]overlay={AnimatedOverlayPos(clip)}:format=auto:shortest=1," +
                            $"fps=30,setsar=1,format=yuv420p[{vLabel}]");
                    }
                    else
                    {
                        // Spotlight and/or zoompan only — already canvas-sized yuv420p.
                        filterParts.Add($"[{src}]null[{vLabel}]");
                    }
                }
                else
                {
                    filterParts.Add($"[{clipInputIdx}:v]{trimPts},{conform}[{vLabel}]");
                }
                // Fade in/out to black (clips on a track are concatenated, so a per-clip
                // video fade reads as fade-from/to-black at the clip's edges).
                var finalLabel = vLabel;
                if (clip.FadeInSeconds > 0.01 || clip.FadeOutSeconds > 0.01)
                {
                    var dur = TimelineDuration(clip);
                    var fIn = Math.Min(clip.FadeInSeconds, dur);
                    var fOut = Math.Min(clip.FadeOutSeconds, dur);
                    var segs = new List<string>();
                    if (fIn > 0.01) segs.Add($"fade=t=in:st=0:d={Fmt(fIn)}");
                    if (fOut > 0.01) segs.Add($"fade=t=out:st={Fmt(Math.Max(0, dur - fOut))}:d={Fmt(fOut)}");
                    var vfd = $"{vLabel}_fd";
                    filterParts.Add($"[{vLabel}]{string.Join(",", segs)}[{vfd}]");
                    finalLabel = vfd;
                }
                // Normalize EVERY base-track clip to EXACTLY its on-screen length (TimelineDuration)
                // so concat/xfade offsets are exact. tpad clones the last frame to FILL a clip whose
                // stream is shorter than claimed (durationSeconds > source, or an over-stretched
                // motion graphic via set-clip-speed); trim caps a longer one. Without this a too-short
                // clip starves the next xfade and SWALLOWS/FREEZES the following clip.
                var tdur = TimelineDuration(clip);
                var vnorm = $"{vLabel}_n";
                filterParts.Add(
                    $"[{finalLabel}]tpad=stop_mode=clone:stop_duration={Fmt(tdur)},trim=duration={Fmt(tdur)},setpts=PTS-STARTPTS[{vnorm}]");
                trackVideoLabels.Add(vnorm);

                // Also extract audio from the same clip input (video clips carry audio too).
                // Muted clips (volume 0) emit silence instead of pulling the input's audio —
                // this lets clips WITHOUT an audio stream (silent screen captures, motion
                // graphics) be used safely; otherwise ffmpeg aborts the whole render with
                // "Stream specifier ':a' ... matches no streams".
                var aLabel = $"a_t{baseTrack.SortOrder}_c{trackAudioLabels.Count}";
                if (ClipIsSilent(clip))
                {
                    filterParts.Add(
                        $"anullsrc=channel_layout=stereo:sample_rate=48000,atrim=0:{Fmt(TimelineDuration(clip))},asetpts=PTS-STARTPTS[{aLabel}]");
                }
                else
                {
                    var volFilter = AudioVolFilter(clip);
                    filterParts.Add($"[{clipInputIdx}:a]asetpts=PTS-STARTPTS{volFilter}[{aLabel}]");
                }
                if (clip.FadeInSeconds > 0.01 || clip.FadeOutSeconds > 0.01)
                {
                    var dur = TimelineDuration(clip);
                    var fIn = Math.Min(clip.FadeInSeconds, dur);
                    var fOut = Math.Min(clip.FadeOutSeconds, dur);
                    var segs = new List<string>();
                    if (fIn > 0.01) segs.Add($"afade=t=in:st=0:d={Fmt(fIn)}");
                    if (fOut > 0.01) segs.Add($"afade=t=out:st={Fmt(Math.Max(0, dur - fOut))}:d={Fmt(fOut)}");
                    var afd = $"{aLabel}_fd";
                    filterParts.Add($"[{aLabel}]{string.Join(",", segs)}[{afd}]");
                    trackAudioLabels.Add(afd);
                }
                else
                {
                    trackAudioLabels.Add(aLabel);
                }
            }

            // Video concat with optional xfade transitions
            if (trackVideoLabels.Count == 1)
            {
                composedVideo = trackVideoLabels[0];
            }
            else
            {
                var currentLabel = trackVideoLabels[0];
                // Tracks the actual playback length of `currentLabel` so far — xfade's
                // `offset` must be measured against this cumulative length, not just the
                // immediately-preceding clip's own duration, otherwise chains of 3+ clips
                // with multiple transitions compute the 2nd+ offset too small (referencing
                // only the latest clip's length) and the transition fires early, cutting the
                // rest of the composed stream off (it freezes on the last available frame).
                // Use the on-screen (speed-adjusted) length: a clip stretched/compressed with
                // set-clip-speed plays for DurationSeconds/Speed, so a raw-DurationSeconds offset
                // would put the transition at the wrong point (the reel stretches every block to
                // its VO line → every xfade fired seconds early and ate the rest of the clip).
                var cumulativeDuration = TimelineDuration(enabledClips[0]);
                for (int i = 1; i < trackVideoLabels.Count; i++)
                {
                    var prevClip = enabledClips[i - 1];
                    var nextClip = enabledClips[i];
                    var transition = FindTransition(state, prevClip, nextClip);

                    var outLabel = i == trackVideoLabels.Count - 1
                        ? $"v_track_{baseTrack.SortOrder}"
                        : $"v_track_{baseTrack.SortOrder}_seg{i}";

                    if (transition is not null && transition.DurationSeconds > 0.001)
                    {
                        var offset = Math.Max(0, cumulativeDuration - transition.DurationSeconds);
                        filterParts.Add(
                            $"[{currentLabel}][{trackVideoLabels[i]}]xfade=transition={MapXfadeTransition(transition.Type)}:duration={Fmt(transition.DurationSeconds)}:offset={Fmt(offset)}[{outLabel}]");
                        cumulativeDuration = offset + TimelineDuration(nextClip);
                    }
                    else
                    {
                        filterParts.Add(
                            $"[{currentLabel}][{trackVideoLabels[i]}]concat=n=2:v=1:a=0[{outLabel}]");
                        cumulativeDuration += TimelineDuration(nextClip);
                    }

                    currentLabel = outLabel;
                }
                composedVideo = currentLabel;
            }

            // Audio concat with optional acrossfade transitions
            if (trackAudioLabels.Count == 1)
            {
                audioMixLabels.Add(trackAudioLabels[0]);
            }
            else if (trackAudioLabels.Count > 1)
            {
                var currentLabel = trackAudioLabels[0];
                for (int i = 1; i < trackAudioLabels.Count; i++)
                {
                    var prevClip = enabledClips[i - 1];
                    var nextClip = enabledClips[i];
                    var transition = FindTransition(state, prevClip, nextClip);

                    var outLabel = i == trackAudioLabels.Count - 1
                        ? $"a_track_{baseTrack.SortOrder}"
                        : $"a_track_{baseTrack.SortOrder}_seg{i}";

                    if (transition is not null && transition.DurationSeconds > 0.001)
                    {
                        filterParts.Add(
                            $"[{currentLabel}][{trackAudioLabels[i]}]acrossfade=d={Fmt(transition.DurationSeconds)}:c1=nofade:c2=nofade[{outLabel}]");
                    }
                    else
                    {
                        filterParts.Add(
                            $"[{currentLabel}][{trackAudioLabels[i]}]concat=n=2:v=0:a=1[{outLabel}]");
                    }

                    currentLabel = outLabel;
                }
                audioMixLabels.Add(currentLabel);
            }
        }

        // ── Deterministic A/V sync (T3): rawTime → renderedTime map ──
        // The base video track is CONCATENATED (clip StartTime is ignored) and every xfade
        // transition of duration d OVERLAPS its two clips, so the rendered video is
        // Σ(timeline clip lengths) − Σ(transition durations) long — shorter than the raw
        // back-to-back grid. Audio clips and titles, however, are placed at ABSOLUTE timeline
        // seconds. If those absolute times are the raw cumulative grid (which is what both a
        // human laying clips end-to-end and the orchestrator produce), they drift later than the
        // picture by Σ(transitions). So we compute the same compression here and remap every
        // absolute audio/title time onto the rendered timeline — the model no longer has to do
        // the transition arithmetic. No transitions ⇒ identity ⇒ existing timelines unchanged.
        Func<double, double> RenderedTime = t => t;
        if (baseTrack is not null)
        {
            var ec = EnabledClips(baseTrack);
            var shifts = new List<(double At, double Shift)>();
            double cum = ec.Count > 0 ? TimelineDuration(ec[0]) : 0;
            for (int i = 1; i < ec.Count; i++)
            {
                var tr = FindTransition(state, ec[i - 1], ec[i]);
                if (tr is not null && tr.DurationSeconds > 0.001)
                    shifts.Add((cum, tr.DurationSeconds));   // cum == raw start of clip i
                cum += TimelineDuration(ec[i]);
            }
            if (shifts.Count > 0)
                RenderedTime = t =>
                {
                    double off = 0;
                    foreach (var (at, shift) in shifts)
                        if (t >= at - 1e-3) off += shift;
                    return Math.Max(0, t - off);
                };
        }

        // ── Upper video tracks: overlay each clip at its timeline position ──

        foreach (var track in overlayVideoTracks)
        {
            foreach (var clip in EnabledClips(track))
            {
                if (composedVideo is null) break;

                var clipInputIdx = AddClipInput(clip);
                var label = $"v_ov_t{track.SortOrder}_i{clipInputIdx}";
                // Compress the overlay's timeline position by the base-track transition overlaps
                // so a PiP inset stays aligned with the (xfade-shortened) base picture.
                var start = RenderedTime(clip.StartTime);
                var end = start + TimelineDuration(clip);
                var conform = ConformFilter(clip);

                // Conform; optionally crop-zoom (blurred-padding subgraph); apply animated
                // or static transform/opacity in RGBA; shift PTS to timeline position.
                var transformPart = NeedsComposite(clip) ? $",{AnimatedTransformChain(clip)}" : "";
                var cur = $"_ovsrc_{clipInputIdx}";
                filterParts.Add($"[{clipInputIdx}:v]setpts=(PTS-STARTPTS)/{Fmt(clip.Speed)},{conform}[{cur}]");
                if (NeedsSpotlight(clip))
                {
                    var sl = $"_ovsl_{clipInputIdx}";
                    AppendSpotlight(filterParts, clip, cur, sl);
                    cur = sl;
                }
                if (NeedsZoomPan(clip))
                {
                    var zp = $"_ovzp_{clipInputIdx}";
                    AppendZoomPan(filterParts, clip, cur, zp);
                    cur = zp;
                }
                if (NeedsMotionBlur(clip))
                {
                    var mb = $"_ovmb_{clipInputIdx}";
                    AppendMotionBlur(filterParts, clip, cur, mb);
                    cur = mb;
                }
                filterParts.Add($"[{cur}]{(transformPart.Length > 0 ? transformPart[1..] + "," : "")}setpts=PTS+{Fmt(start)}/TB[{label}]");

                var overlayTimeVar = $"(t-{Fmt(start)})";
                var next = $"v_comp_i{clipInputIdx}";
                filterParts.Add(
                    $"[{composedVideo}][{label}]overlay={AnimatedOverlayPos(clip, overlayTimeVar)}:format=auto:" +
                    $"enable='between(t,{Fmt(start)},{Fmt(end)})'[{next}]");
                composedVideo = next;

                // Audio: delay to the clip's timeline position, mixed in at the end.
                // Silent clips (muted or no audio stream) add nothing to the mix — omit them.
                if (!ClipIsSilent(clip))
                {
                    var aLabel = $"a_ov_t{track.SortOrder}_i{clipInputIdx}";
                    var volFilter = AudioVolFilter(clip);
                    var delayMs = (long)Math.Round(start * 1000);
                    filterParts.Add(
                        $"[{clipInputIdx}:a]asetpts=PTS-STARTPTS{volFilter},adelay={delayMs}:all=1[{aLabel}]");
                    audioMixLabels.Add(aLabel);
                }
            }
        }

        // ── Dedicated audio tracks: delay each clip to its timeline position ──

        foreach (var track in audioTracks)
        {
            foreach (var clip in EnabledClips(track))
            {
                // Skip audioless clips placed on an audio track (would crash on [N:a]).
                if (ClipIsSilent(clip)) continue;
                var clipInputIdx = AddClipInput(clip);
                var aLabel = $"a_t{track.SortOrder}_i{clipInputIdx}";
                var volFilter = AudioVolFilter(clip);
                // Remap the VO/audio clip's absolute start onto the rendered (xfade-compressed)
                // timeline so narration stays locked to the picture (T3).
                var delayMs = (long)Math.Round(RenderedTime(clip.StartTime) * 1000);
                filterParts.Add(
                    $"[{clipInputIdx}:a]asetpts=PTS-STARTPTS{volFilter},adelay={delayMs}:all=1[{aLabel}]");
                audioMixLabels.Add(aLabel);
            }
        }

        if (composedVideo is null && audioMixLabels.Count == 0)
            return new WorkerFilterGraphResult { FilterArgs = "", InputFiles = [] };

        var finalVideo = composedVideo;

        string? finalAudio = null;
        if (audioMixLabels.Count == 1)
        {
            finalAudio = audioMixLabels[0];
        }
        else if (audioMixLabels.Count > 1)
        {
            var aOut = "a_mix";
            var mixInputs = string.Join("", audioMixLabels.Select(l => $"[{l}]"));
            filterParts.Add($"{mixInputs}amix=inputs={audioMixLabels.Count}:duration=first:normalize=0[{aOut}]");
            finalAudio = aOut;
        }

        if (preview && finalVideo is not null)
        {
            var scaled = "v_scaled";
            filterParts.Add($"[{finalVideo}]scale=width={targetWidth}:height={targetHeight}:flags=bicubic[{scaled}]");
            finalVideo = scaled;
        }

        // Overlay motion graphics (pre-rendered VP8/RGBA WebM files, transparent background)
        // Applied AFTER scale but BEFORE subtitle/null to keep the chain clean.
        var predownloaded = new List<string?>();
        for (int i = 0; i < inputFiles.Count; i++) predownloaded.Add(null); // existing clips = null (download normally)

        if (motionGraphics?.Count > 0 && finalVideo is not null)
        {
            var current = finalVideo;
            foreach (var (graphic, localPath) in motionGraphics.OrderBy(m => m.Graphic.StartSeconds))
            {
                var idx = inputIndex++;
                inputFiles.Add(graphic.GraphicId);   // key used by handler to find the predownloaded path
                inputSeeks.Add(null);
                predownloaded.Add(localPath);         // already-downloaded — handler skips downloading

                var next = $"vmg_{idx}";
                var shifted = $"vmgs_{idx}";
                // Compress onto the rendered timeline like the rest of the overlay/title layer (T3).
                var ss = Fmt(RenderedTime(graphic.StartSeconds));
                var se = Fmt(RenderedTime(graphic.StartSeconds + graphic.DurationSeconds));
                // Shift the graphic's PTS so its own animation (frame 0) starts at StartSeconds.
                // Without this, overlay shows the graphic's frame at the absolute timeline time,
                // i.e. an already-finished/blank tail for any graphic placed after t≈0.
                filterParts.Add($"[{idx}:v]setpts=PTS+{ss}/TB[{shifted}]");
                // format=auto enables alpha-blending from VP8/yuva420p WebM
                filterParts.Add(
                    $"[{current}][{shifted}]overlay=0:0:" +
                    $"enable='between(t,{ss},{se})':format=auto[{next}]");
                current = next;
            }
            finalVideo = current;
        }

        // Timeline text overlays (drawtext) — lower-thirds, titles, callouts. Applied after
        // motion graphics so text sits on top; enabled only during each overlay's window.
        if (state.TextOverlays.Count > 0 && finalVideo is not null)
        {
            var current = finalVideo;
            var chain = new List<string>();
            foreach (var t in state.TextOverlays.Where(t => !string.IsNullOrWhiteSpace(t.Text)))
            {
                // Remap title windows onto the rendered (xfade-compressed) timeline so a title
                // stays on its block instead of drifting past it by Σ(transitions) (T3).
                var rStart = RenderedTime(t.StartSeconds);
                var rEnd = RenderedTime(t.StartSeconds + Math.Max(0.1, t.DurationSeconds));
                var mapped = t with { StartSeconds = rStart, DurationSeconds = Math.Max(0.1, rEnd - rStart) };
                chain.Add(BuildDrawText(mapped, targetWidth, targetHeight));
            }
            if (chain.Count > 0)
            {
                var next = "v_text";
                filterParts.Add($"[{current}]{string.Join(",", chain)}[{next}]");
                finalVideo = next;
            }
        }

        string? finalVideoLabel = null;
        if (finalVideo is not null)
        {
            if (subtitleFilePath is not null)
            {
                var escapedPath = subtitleFilePath.Replace("'", "\\'");
                var style = subtitleStyle ?? new WorkerSubtitleStyle();
                var forceStyle = BuildForceStyle(style);
                // format=yuv420p drops any alpha picked up by overlay format=auto before encoding
                filterParts.Add(
                    $"[{finalVideo}]format=yuv420p,subtitles='{escapedPath}':force_style='{forceStyle}'[vout]");
            }
            else
            {
                filterParts.Add($"[{finalVideo}]format=yuv420p[vout]");
            }
            finalVideoLabel = "vout";
        }
        string? finalAudioLabel = null;
        if (finalAudio is not null)
        {
            filterParts.Add($"[{finalAudio}]anull[aout]");
            finalAudioLabel = "aout";
        }

        return new WorkerFilterGraphResult
        {
            FilterArgs = string.Join("; ", filterParts),
            InputFiles = inputFiles,
            InputSeeks = inputSeeks,
            PredownloadedFiles = predownloaded,
            OutputWidth = targetWidth,
            OutputHeight = targetHeight,
            FinalVideoLabel = finalVideoLabel,
            FinalAudioLabel = finalAudioLabel
        };
    }

    private static string Fmt(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

    // ── Keyframe animation helpers ──────────────────────────────────────────────

    private static double ApplyEasing(double t, WorkerKeyframe kf)
    {
        t = Math.Clamp(t, 0, 1);
        return kf.Easing switch
        {
            "ease-in"     => t * t,
            "ease-out"    => t * (2 - t),
            "ease-in-out" => t < 0.5 ? 2 * t * t : -1 + (4 - 2 * t) * t,
            // Snappy camera punch: ease-out-quint — covers most of the move fast, then a short
            // gentle settle (still moving, never a dead freeze). For ken-burns / focus moves.
            "camera-punch" => 1 - Math.Pow(1 - t, 5),
            // Spring: ease with a gentle overshoot then settle (easeOutBack).
            "spring"      => 1 + 2.0158 * Math.Pow(t - 1, 3) + 1.0158 * Math.Pow(t - 1, 2),
            "bezier"      => CubicBezier(t, kf.Cp1X, kf.Cp1Y, kf.Cp2X, kf.Cp2Y),
            _             => t,
        };
    }

    private static double CubicBezier(double t, double p1x, double p1y, double p2x, double p2y)
    {
        double t0 = t;
        for (int i = 0; i < 10; i++)
        {
            double mt = 1 - t0;
            double x = 3 * p1x * mt * mt * t0 + 3 * p2x * mt * t0 * t0 + t0 * t0 * t0 - t;
            double dx = 3 * p1x * mt * mt + 6 * p2x * mt * t0 - 6 * p1x * mt * t0 + 3 * t0 * t0;
            if (Math.Abs(dx) < 1e-7) break;
            t0 -= x / dx;
        }
        t0 = Math.Clamp(t0, 0, 1);
        double mt2 = 1 - t0;
        return 3 * p1y * mt2 * mt2 * t0 + 3 * p2y * mt2 * t0 * t0 + t0 * t0 * t0;
    }

    // Builds a piecewise-linear FFmpeg expression for a set of keyframes.
    // For non-linear easing each segment is sampled into sub-points so the
    // expression approximates the curve without complex maths in filter-graph land.
    // timeVar is the FFmpeg expression variable representing clip-local time (seconds).
    private static string BuildKfExpr(List<WorkerKeyframe> rawKfs, string timeVar = "t")
    {
        if (rawKfs.Count == 0) return "1";
        var kfs = rawKfs.OrderBy(k => k.TimeSeconds).ToList();
        if (kfs.Count == 1) return Fmt(kfs[0].Value);

        // Sample each keyframe segment into (time, value) points
        var pts = new List<(double t, double v)>();
        pts.Add((kfs[0].TimeSeconds, kfs[0].Value));

        // Cap total interior sample points so the nested-if expression stays small enough
        // for ffmpeg's zoompan to configure its pad. Deep expressions (≳100 points) make
        // zoompan fail with "Failed to configure output pad" / "Invalid argument". A long
        // LLM-authored focus journey can have 19+ keyframes; without this, 18 segments × 6
        // steps = 108 points blows the limit. ~60 points (the proven-good size) renders fine.
        int segCount = kfs.Count - 1;
        int perSegCap = Math.Max(1, 60 / Math.Max(1, segCount));

        for (int i = 0; i < kfs.Count - 1; i++)
        {
            var a = kfs[i]; var b = kfs[i + 1];
            double dt = b.TimeSeconds - a.TimeSeconds;
            if (dt < 1e-6) continue;

            // Linear needs no extra samples; curves use interior points for quality.
            // Spring overshoots and settles, so it needs finer sampling to stay smooth.
            int baseSteps = b.Easing switch
            {
                "linear" => 1,
                "spring" => 14,
                _ => 6,
            };
            int steps = Math.Min(baseSteps, perSegCap);
            for (int s = 1; s <= steps; s++)
            {
                double rawT   = (double)s / steps;
                double easedT = ApplyEasing(rawT, b);
                pts.Add((a.TimeSeconds + rawT * dt, a.Value + (b.Value - a.Value) * easedT));
            }
        }

        return PointsToExpr(pts, timeVar);
    }

    // Turns a list of (time, value) samples into a nested-if piecewise-linear FFmpeg
    // expression (clamped flat before the first / after the last point).
    private static string PointsToExpr(List<(double t, double v)> rawPts, string timeVar)
    {
        var pts = rawPts.DistinctBy(p => p.t).OrderBy(p => p.t).ToList();
        if (pts.Count == 0) return "0";
        if (pts.Count == 1) return Fmt(pts[0].v);

        // Build nested if chain from right to left:
        // if(lte(tv, t1), lerp, if(lte(tv, t2), lerp, ... lastV))
        string expr = Fmt(pts[^1].v);
        for (int i = pts.Count - 2; i >= 0; i--)
        {
            var (t0, v0) = pts[i];
            var (t1, v1) = pts[i + 1];
            double ddt = t1 - t0;
            string seg = ddt < 1e-9
                ? Fmt(v0)
                : $"{Fmt(v0)}+({Fmt(v1 - v0)})*({timeVar}-{Fmt(t0)})/{Fmt(ddt)}";
            expr = $"if(lte({timeVar},{Fmt(t1)}),{seg},{expr})";
        }

        // Clamp before first keyframe → first value
        expr = $"if(lt({timeVar},{Fmt(pts[0].t)}),{Fmt(pts[0].v)},{expr})";
        return expr;
    }

    // ── Camera motion (continuous, eased) ───────────────────────────────────────
    //
    // A ken-burns / focus move animates the virtual camera (zoom + pan centre) CONTINUOUSLY
    // across the whole span between its keyframes, with the per-keyframe easing (ease-in-out
    // by default) applied over the FULL segment. That makes a push / pull / glide read as a
    // real, perceptible camera move for the entire clip — instead of snapping to the target
    // in ~0.5s and then freezing into what looks like a static off-centre crop. All three
    // channels (zoom / panX / panY) share the ken-burns keyframe times, so they stay locked
    // together on diagonals. timeVar is clip-local time (seconds).
    private static (string Zoom, string PanX, string PanY) BuildCameraExprs(WorkerClipState clip, string timeVar)
    {
        var zk = ClipKfs(clip, "zoom");
        var xk = ClipKfs(clip, "panX");
        var yk = ClipKfs(clip, "panY");

        // zoom ≥ 1 always (the virtual camera never pulls back past the full frame); the pan
        // centre defaults to 0.5 (frame middle) when a channel is not animated.
        string zExpr = zk.Count >= 2 ? $"max(1,{BuildKfExpr(zk, timeVar)})"
                     : zk.Count == 1 ? Fmt(Math.Max(1.0, zk[0].Value))
                     : "1";
        string xExpr = xk.Count >= 1 ? BuildKfExpr(xk, timeVar) : "0.5";
        string yExpr = yk.Count >= 1 ? BuildKfExpr(yk, timeVar) : "0.5";
        return (zExpr, xExpr, yExpr);
    }

    // Returns keyframes for a clip/property pair sorted by time.
    private static List<WorkerKeyframe> ClipKfs(WorkerClipState clip, string property) =>
        clip.Keyframes.Where(k => k.Property == property).OrderBy(k => k.TimeSeconds).ToList();

    // Audio gain filter for a clip: keyframed volume (≥2 kfs) becomes a clip-local time
    // expression (gain automation / fades drawn on the clip); otherwise the constant
    // set-clip-volume value. Returns a leading-comma fragment, or "" for unity gain.
    private static string AudioVolFilter(WorkerClipState clip)
    {
        var volKfs = ClipKfs(clip, "volume");
        if (volKfs.Count >= 2)
            return $",volume=eval=frame:volume='{BuildKfExpr(volKfs, "t")}'";
        return Math.Abs(clip.Volume - 1.0) > 0.01 ? $",volume={Fmt(clip.Volume)}" : "";
    }

    // True if clip has enough keyframes to animate the given property.
    private static bool HasKfAnim(WorkerClipState clip, string property) =>
        ClipKfs(clip, property).Count >= 2;

    // Whether a clip needs crop-zoom/pan via zoompan filter (yuv420p, before RGBA path).
    private static bool NeedsZoomPan(WorkerClipState clip) =>
        HasKfAnim(clip, "zoom") || HasKfAnim(clip, "panX") || HasKfAnim(clip, "panY");

    // Whether a clip has any focus-blur spotlight effect.
    private static bool NeedsSpotlight(WorkerClipState clip) => clip.Spotlights.Count > 0;

    // Whether a clip has a frame-averaging motion blur (tmix) applied.
    private static bool NeedsMotionBlur(WorkerClipState clip) => clip.MotionBlur > 0.01;

    // Whether a clip needs the RGBA transform/composite path (animated OR static).
    private static bool NeedsComposite(WorkerClipState clip) =>
        HasAnyStaticTransform(clip) || EffectiveStaticOpacity(clip) is not null ||
        HasKfAnim(clip, "scale")    || HasKfAnim(clip, "rotation") ||
        HasKfAnim(clip, "opacity")  || HasKfAnim(clip, "posX")     || HasKfAnim(clip, "posY");

    private static bool HasAnyStaticTransform(WorkerClipState clip) =>
        clip.Transform is { } t &&
        (Math.Abs(t.ScaleX - 1.0) > 0.01 || Math.Abs(t.ScaleY - 1.0) > 0.01 ||
         Math.Abs(t.PositionX)    > 0.01  || Math.Abs(t.PositionY)    > 0.01  ||
         Math.Abs(t.Rotation)     > 0.01);

    private static double? EffectiveStaticOpacity(WorkerClipState clip) =>
        clip.Opacity is { } o && o < 0.999 ? Math.Max(0, o) : null;

    // Builds the RGBA filter chain for scale / rotation / opacity — supports both
    // animated keyframe expressions and static transform fallback values.
    private static string AnimatedTransformChain(WorkerClipState clip)
    {
        var t = clip.Transform;
        var parts = new List<string> { "format=rgba" };

        // ── Scale ──
        if (HasKfAnim(clip, "scale"))
        {
            var expr = BuildKfExpr(ClipKfs(clip, "scale"));
            parts.Add($"scale=w='iw*({expr})':h='ih*({expr})':flags=bicubic");
        }
        else if (t is not null && (Math.Abs(t.ScaleX - 1) > 0.01 || Math.Abs(t.ScaleY - 1) > 0.01))
        {
            parts.Add($"scale=iw*{Fmt(t.ScaleX)}:ih*{Fmt(t.ScaleY)}:flags=bicubic");
        }

        // ── Rotation ──
        if (HasKfAnim(clip, "rotation"))
        {
            var expr = BuildKfExpr(ClipKfs(clip, "rotation"));
            parts.Add($"rotate=angle='({expr})*PI/180':ow='hypot(iw,ih)':oh='hypot(iw,ih)':c=black@0");
        }
        else if (t is not null && Math.Abs(t.Rotation) > 0.01)
        {
            parts.Add($"rotate={Fmt(t.Rotation)}*PI/180:ow='hypot(iw,ih)':oh='hypot(iw,ih)':c=black@0");
        }

        // ── Opacity ──
        if (HasKfAnim(clip, "opacity"))
        {
            // geq uses T (uppercase) for time, not t.
            var expr = BuildKfExpr(ClipKfs(clip, "opacity"), timeVar: "T");
            // format=yuva420p adds alpha channel (255=opaque), then geq modulates it per-frame.
            // FFmpeg's eval uses 'clip', not 'clamp'.
            parts.Add($"format=yuva420p,geq=r='r(X,Y)':g='g(X,Y)':b='b(X,Y)':a='clip(({expr})*255,0,255)'");
        }
        else if (EffectiveStaticOpacity(clip) is { } staticOpac)
        {
            parts.Add($"colorchannelmixer=aa={Fmt(staticOpac)}");
        }

        return string.Join(",", parts);
    }

    // Builds the overlay x/y expression — timeVar should be the FFmpeg time variable
    // that matches clip-local time (e.g. "t" for per-clip chains, "(t-startSec)" for overlays).
    private static string AnimatedOverlayPos(WorkerClipState clip, string timeVar = "t")
    {
        string xExpr = HasKfAnim(clip, "posX")
            ? BuildKfExpr(ClipKfs(clip, "posX"), timeVar)
            : Fmt(clip.Transform?.PositionX ?? 0);
        string yExpr = HasKfAnim(clip, "posY")
            ? BuildKfExpr(ClipKfs(clip, "posY"), timeVar)
            : Fmt(clip.Transform?.PositionY ?? 0);
        return $"x=(main_w-overlay_w)/2+({xExpr}):y=(main_h-overlay_h)/2+({yExpr})";
    }

    // Finds the transition sitting on the cut between two adjacent base-track clips.
    // Primary match: both FromClipId==prev and ToClipId==next (the wiring the UI/orchestrator
    // emit). Fallback: match by the DESTINATION clip alone (ToClipId==next) — a cut is uniquely
    // identified by the clip it lands on, so this rescues a transition whose FromClipId got wired
    // to the wrong/earlier clip (e.g. the model pointed past an interleaved motion-graphic clip),
    // which otherwise silently dropped the transition from the assembled reel.
    private static WorkerTransitionState? FindTransition(
        WorkerTimelineState state, WorkerClipState prev, WorkerClipState next)
    {
        var exact = state.Transitions.FirstOrDefault(t =>
            string.Equals(t.FromClipId, prev.ClipId, StringComparison.Ordinal) &&
            string.Equals(t.ToClipId, next.ClipId, StringComparison.Ordinal));
        if (exact is not null) return exact;
        return state.Transitions.FirstOrDefault(t =>
            string.Equals(t.ToClipId, next.ClipId, StringComparison.Ordinal) &&
            (string.IsNullOrEmpty(t.FromClipId) || string.Equals(t.FromClipId, prev.ClipId, StringComparison.Ordinal)));
    }

    // Maps the frontend transition type ids (SourcePanel TRANSITION_TYPES /
    // InspectorPanel) to ffmpeg xfade transition names. Unknown types fall back
    // to a plain cross dissolve so an export never fails on an invalid filter arg.
    private static string MapXfadeTransition(string type) => type switch
    {
        "cross-dissolve" => "fade",
        "dip-to-black" => "fadeblack",
        "fade-to-white" => "fadewhite",
        "slide-left" => "slideleft",
        "slide-right" => "slideright",
        "wipe-left" => "wipeleft",
        "wipe-right" => "wiperight",
        // Dynamic transitions (ffmpeg ≥4.3; hblur/zoomin/squeeze ≥5.0). Friendly ids
        // the orchestrator/UI emit; vary them at block boundaries for energy.
        "smooth-left" => "smoothleft",
        "smooth-right" => "smoothright",
        "circle-open" => "circleopen",
        "circle-close" => "circleclose",
        "radial" => "radial",
        "dissolve" => "dissolve",        // grainy pixel dissolve (≠ smooth cross-dissolve)
        "pixelize" => "pixelize",
        "blur-dissolve" => "hblur",      // soft blur dissolve — the cinematic "dreamy" cut
        "zoom-in" => "zoomin",
        "squeeze-h" => "squeezeh",
        "squeeze-v" => "squeezev",
        "fade" => "fade",
        // Accept raw ffmpeg xfade names verbatim too (omit ones already handled above
        // so the switch has no duplicate patterns).
        "fadeblack" or "fadewhite"
            or "slideleft" or "slideright" or "slideup" or "slidedown"
            or "wipeleft" or "wiperight" or "wipeup" or "wipedown"
            or "smoothleft" or "smoothright" or "smoothup" or "smoothdown"
            or "circleopen" or "circleclose" or "circlecrop" or "rectcrop"
            or "hblur" or "fadegrays" or "zoomin" or "squeezeh" or "squeezev"
            or "diagtl" or "diagtr" or "diagbl" or "diagbr" => type,
        _ => "fade",
    };

    private static string BuildForceStyle(WorkerSubtitleStyle s)
    {
        var alignment = s.Position switch
        {
            "bottom-left"   => 1,
            "bottom-center" => 2,
            "bottom-right"  => 3,
            "middle-center" => 5,
            "top-left"      => 7,
            "top-center"    => 8,
            "top-right"     => 9,
            _               => 2,
        };
        var parts = new List<string>
        {
            $"Fontname={s.FontName}",
            $"Fontsize={s.FontSize}",
            $"Bold={(s.Bold ? 1 : 0)}",
            $"PrimaryColour={HexToAss(s.PrimaryColor)}",
            $"OutlineColour={HexToAss(s.OutlineColor)}",
            $"Outline={s.OutlineWidth.ToString("0.##", CultureInfo.InvariantCulture)}",
            "Shadow=0",
            $"Alignment={alignment}",
            $"MarginV={s.MarginBottom}",
        };
        return string.Join(",", parts);
    }

    // Builds a single drawtext filter for one timeline text overlay. outW/outH are the
    // final (possibly preview-scaled) video dimensions; font size scales off a 1080 ref so
    // text looks the same in preview and export. Time vars are absolute timeline seconds.
    private static string BuildDrawText(WorkerTextOverlayState t, int outW, int outH)
    {
        var font = t.Bold
            ? "/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf"
            : "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf";
        var size = Math.Max(8, (int)Math.Round(t.FontSize * (outH / 1080.0)));
        var start = t.StartSeconds;
        var end = t.StartSeconds + Math.Max(0.1, t.DurationSeconds);
        var xN = Fmt(Math.Clamp(t.X, 0, 1));
        var yN = Fmt(Math.Clamp(t.Y, 0, 1));

        var opts = new List<string>
        {
            $"fontfile={font}",
            $"text='{EscapeDrawText(t.Text)}'",
            $"fontsize={size}",
            $"fontcolor={HexToFf(t.Color)}",
        };

        if (t.OutlineWidth > 0.01)
        {
            opts.Add($"borderw={Fmt(t.OutlineWidth)}");
            opts.Add($"bordercolor={HexToFf(t.OutlineColor)}");
        }
        if (!string.IsNullOrWhiteSpace(t.BackgroundColor))
        {
            opts.Add("box=1");
            opts.Add($"boxcolor={HexToFf(t.BackgroundColor)}@{Fmt(Math.Clamp(t.BackgroundOpacity, 0, 1))}");
            opts.Add($"boxborderw={Math.Max(4, size / 4)}");
        }

        // Position; optional slide-up easing on Y.
        var yExpr = $"(h-text_h)*{yN}";
        if (t.Animation == "slide-up")
            yExpr = $"(h-text_h)*{yN}+(1-clip((t-{Fmt(start)})/0.4,0,1))*{Math.Max(20, size / 2)}";
        // Quote x/y — slide-up's y expression contains commas (clip(...,0,1)) which would
        // otherwise be parsed as filtergraph separators.
        opts.Add($"x='(w-text_w)*{xN}'");
        opts.Add($"y='{yExpr}'");

        // Fade in/out (also used by slide-up for a smooth entrance).
        if (t.Animation is "fade" or "slide-up")
            // ffmpeg's min()/max() are strictly 2-arg — nest them.
            opts.Add($"alpha='clip(min(min((t-{Fmt(start)})/0.4,({Fmt(end)}-t)/0.4),1),0,1)'");

        opts.Add($"enable='between(t,{Fmt(start)},{Fmt(end)})'");

        return "drawtext=" + string.Join(":", opts);
    }

    // Escapes user text for drawtext: backslash and % at the drawtext layer; straight
    // apostrophes become typographic ’ to avoid filtergraph single-quote hell; newlines
    // collapse to spaces. Colons must be escaped as \: even inside the surrounding single
    // quotes — ffmpeg's drawtext still treats an unescaped ':' as an option separator and
    // fails ("Both text and text file provided"). Backslash is escaped first so the \ we
    // add for ':' isn't doubled. Commas are safe inside the single quotes.
    private static string EscapeDrawText(string s) => s
        .Replace("\\", "\\\\")
        .Replace("%", "\\%")
        .Replace(":", "\\:")
        .Replace("'", "’")
        .Replace("\r", " ")
        .Replace("\n", " ");

    // CSS #RRGGBB → ffmpeg 0xRRGGBB; passes through named colours unchanged.
    private static string HexToFf(string color)
    {
        if (string.IsNullOrWhiteSpace(color)) return "white";
        var c = color.Trim();
        return c.StartsWith('#') ? "0x" + c[1..] : c;
    }

    // Converts CSS #RRGGBB to ASS &HAABBGGRR (alpha always 00 = opaque)
    private static string HexToAss(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) return "&H00FFFFFF";
        var r = hex[..2];
        var g = hex[2..4];
        var b = hex[4..6];
        return $"&H00{b}{g}{r}".ToUpperInvariant();
    }
}
