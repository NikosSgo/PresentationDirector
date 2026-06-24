using System.Globalization;
using LooselyCoupledMonolith.Features.DirectorExecution.Domain.Models;

namespace LooselyCoupledMonolith.Features.DirectorExecution.Infrastructure.Execution;

public sealed class FilterGraphResult
{
    public string FilterArgs { get; init; } = string.Empty;
    public List<string> InputFiles { get; init; } = [];
    public int OutputWidth { get; init; } = 1280;
    public int OutputHeight { get; init; } = 720;
}

public sealed class FfmpegFilterGraphBuilder
{
    public FilterGraphResult Build(TimelineState state, bool preview = true)
    {
        if (state.Tracks.Count == 0)
            return new FilterGraphResult { FilterArgs = "", InputFiles = [] };

        var canvasWidth = state.CanvasWidth;
        var canvasHeight = state.CanvasHeight;
        var targetWidth = preview ? Math.Min(1280, canvasWidth) : canvasWidth;
        var targetHeight = preview
            ? Math.Max(2, (int)Math.Round(targetWidth * ((double)canvasHeight / canvasWidth) / 2) * 2)
            : canvasHeight;

        var videoTracks = state.Tracks.Where(t => t.Kind == "video").OrderBy(t => t.SortOrder).ToList();
        var audioTracks = state.Tracks.Where(t => t.Kind == "audio").OrderBy(t => t.SortOrder).ToList();

        var filterParts = new List<string>();
        var inputFiles = new List<string>();
        var videoOutputLabels = new List<string>();
        var audioOutputLabels = new List<string>();

        int inputIndex = 0;

        foreach (var track in videoTracks.Concat(audioTracks))
        {
            var isVideo = track.Kind == "video";
            var enabledClips = track.Clips.Where(c => c.Enabled).ToList();
            if (enabledClips.Count == 0) continue;

            var trackVideoLabels = new List<string>();
            var trackAudioLabels = new List<string>();

            foreach (var clip in enabledClips)
            {
                var clipInputIdx = inputIndex++;

                if (clip.AssetId.HasValue)
                    inputFiles.Add(clip.AssetId.Value.ToString());

                if (isVideo)
                {
                    var vLabel = $"v_t{track.SortOrder}_c{trackVideoLabels.Count}";
                    var trimPts = $"trim=start={Fmt(clip.SourceInSeconds)}:duration={Fmt(clip.DurationSeconds)}," +
                        $"setpts=(PTS-STARTPTS)/{Fmt(clip.Speed)}";

                    // Build spatial conform filter for this clip
                    var conformFilter = clip.SpatialConform switch
                    {
                        SpatialConformMode.Fill =>
                            $"scale={canvasWidth}:{canvasHeight}:force_original_aspect_ratio=increase," +
                            $"crop={canvasWidth}:{canvasHeight},setsar=1,format=yuv420p",
                        SpatialConformMode.Stretch =>
                            $"scale={canvasWidth}:{canvasHeight}:flags=bicubic,setsar=1,format=yuv420p",
                        SpatialConformMode.None =>
                            $"scale='min({canvasWidth},iw)':'min({canvasHeight},ih)':force_original_aspect_ratio=decrease," +
                            $"pad={canvasWidth}:{canvasHeight}:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p",
                        _ => // Fit (default) — letterbox
                            $"scale={canvasWidth}:{canvasHeight}:force_original_aspect_ratio=decrease," +
                            $"pad={canvasWidth}:{canvasHeight}:(ow-iw)/2:(oh-ih)/2,setsar=1,format=yuv420p"
                    };

                    // Build transform filter if clip has non-default transform values
                    string? transformFilter = null;
                    if (clip.Transform is { } t && (Math.Abs(t.ScaleX - 1.0) > 0.01 ||
                        Math.Abs(t.ScaleY - 1.0) > 0.01 ||
                        Math.Abs(t.PositionX) > 0.01 ||
                        Math.Abs(t.PositionY) > 0.01 ||
                        Math.Abs(t.Rotation) > 0.01))
                    {
                        var scaleW = canvasWidth * t.ScaleX;
                        var scaleH = canvasHeight * t.ScaleY;
                        transformFilter =
                            $"scale={Fmt(scaleW)}:{Fmt(scaleH)}:flags=bicubic," +
                            $"rotate={Fmt(t.Rotation)}*PI/180:ow={canvasWidth}:oh={canvasHeight}:c=black," +
                            $"pad={canvasWidth}:{canvasHeight}:" +
                            $"{canvasWidth / 2 + (int)t.PositionX - (int)(scaleW * t.AnchorX)}:" +
                            $"{canvasHeight / 2 + (int)t.PositionY - (int)(scaleH * t.AnchorY)}:color=black," +
                            $"setsar=1,format=yuv420p";
                    }

                    // Assemble: trim/setpts → conform → transform
                    if (transformFilter is not null)
                    {
                        var cLabel = $"_c_{vLabel}";
                        filterParts.Add(
                            $"[{clipInputIdx}:v]{trimPts},{conformFilter}[{cLabel}];" +
                            $"[{cLabel}]{transformFilter}[{vLabel}]");
                    }
                    else
                    {
                        filterParts.Add(
                            $"[{clipInputIdx}:v]{trimPts},{conformFilter}[{vLabel}]");
                    }
                    trackVideoLabels.Add(vLabel);
                }
                else
                {
                    var aLabel = $"a_t{track.SortOrder}_c{trackAudioLabels.Count}";
                    var volFilter = Math.Abs(clip.Volume - 1.0) > 0.01
                        ? $",volume={Fmt(clip.Volume)}"
                        : "";
                    filterParts.Add(
                        $"[{clipInputIdx}:a]atrim=start={Fmt(clip.SourceInSeconds)}:duration={Fmt(clip.DurationSeconds)}," +
                        $"asetpts=PTS-STARTPTS{volFilter}[{aLabel}]");
                    trackAudioLabels.Add(aLabel);
                }
            }

            if (isVideo)
            {
                if (trackVideoLabels.Count == 1)
                {
                    videoOutputLabels.Add(trackVideoLabels[0]);
                }
                else if (trackVideoLabels.Count > 1)
                {
                    // Chain clips pairwise — use xfade where a transition exists, concat otherwise
                    var currentLabel = trackVideoLabels[0];
                    // Tracks the actual playback length of `currentLabel` so far — xfade's
                    // `offset` must be measured against this cumulative length, not just the
                    // immediately-preceding clip's own duration, otherwise chains of 3+ clips
                    // with multiple transitions compute the 2nd+ offset too small (referencing
                    // only the latest clip's length) and the transition fires early, cutting
                    // the rest of the composed stream off (it freezes on the last frame).
                    var cumulativeDuration = enabledClips[0].DurationSeconds;
                    for (int i = 1; i < trackVideoLabels.Count; i++)
                    {
                        var prevClip = enabledClips[i - 1];
                        var nextClip = enabledClips[i];
                        var transition = state.Transitions.FirstOrDefault(t =>
                            string.Equals(t.FromClipId, prevClip.ClipId, StringComparison.Ordinal) &&
                            string.Equals(t.ToClipId, nextClip.ClipId, StringComparison.Ordinal));

                        var outLabel = i == trackVideoLabels.Count - 1
                            ? $"v_track_{track.SortOrder}"
                            : $"v_track_{track.SortOrder}_seg{i}";

                        if (transition is not null && transition.DurationSeconds > 0.001)
                        {
                            var offset = Math.Max(0, cumulativeDuration - transition.DurationSeconds);
                            filterParts.Add(
                                $"[{currentLabel}][{trackVideoLabels[i]}]xfade=transition={MapXfadeTransition(transition.Type)}:duration={Fmt(transition.DurationSeconds)}:offset={Fmt(offset)}[{outLabel}]");
                            cumulativeDuration = offset + nextClip.DurationSeconds;
                        }
                        else
                        {
                            filterParts.Add(
                                $"[{currentLabel}][{trackVideoLabels[i]}]concat=n=2:v=1:a=0[{outLabel}]");
                            cumulativeDuration += nextClip.DurationSeconds;
                        }

                        currentLabel = outLabel;
                    }
                    videoOutputLabels.Add(currentLabel);
                }
            }
            else
            {
                if (trackAudioLabels.Count == 1)
                {
                    audioOutputLabels.Add(trackAudioLabels[0]);
                }
                else if (trackAudioLabels.Count > 1)
                {
                    // Chain audio clips pairwise — use acrossfade where a transition exists
                    var currentLabel = trackAudioLabels[0];
                    for (int i = 1; i < trackAudioLabels.Count; i++)
                    {
                        var prevClip = enabledClips[i - 1];
                        var nextClip = enabledClips[i];
                        var transition = state.Transitions.FirstOrDefault(t =>
                            string.Equals(t.FromClipId, prevClip.ClipId, StringComparison.Ordinal) &&
                            string.Equals(t.ToClipId, nextClip.ClipId, StringComparison.Ordinal));

                        var outLabel = i == trackAudioLabels.Count - 1
                            ? $"a_track_{track.SortOrder}"
                            : $"a_track_{track.SortOrder}_seg{i}";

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
                    audioOutputLabels.Add(currentLabel);
                }
            }
        }

        if (videoOutputLabels.Count == 0 && audioOutputLabels.Count == 0)
            return new FilterGraphResult { FilterArgs = "", InputFiles = [] };

        string? finalVideo = null;
        if (videoOutputLabels.Count == 1)
        {
            finalVideo = videoOutputLabels[0];
        }
        else if (videoOutputLabels.Count > 1)
        {
            var overlayResult = $"v_overlay";
            var current = videoOutputLabels[0];
            for (int i = 1; i < videoOutputLabels.Count; i++)
            {
                var result = i == videoOutputLabels.Count - 1 ? overlayResult : $"v_overlay_{i}";
                filterParts.Add($"[{current}][{videoOutputLabels[i]}]overlay=0:0[{result}]");
                current = result;
            }
            finalVideo = overlayResult;
        }

        string? finalAudio = null;
        if (audioOutputLabels.Count == 1)
        {
            finalAudio = audioOutputLabels[0];
        }
        else if (audioOutputLabels.Count > 1)
        {
            var aOut = "a_mix";
            var mixInputs = string.Join("", audioOutputLabels.Select(l => $"[{l}]"));
            filterParts.Add($"{mixInputs}amix=inputs={audioOutputLabels.Count}:duration=first[{aOut}]");
            finalAudio = aOut;
        }

        if (preview && finalVideo is not null)
        {
            var scaled = "v_scaled";
            filterParts.Add($"[{finalVideo}]scale=width={targetWidth}:height={targetHeight}:flags=bicubic[{scaled}]");
            finalVideo = scaled;
        }

        return new FilterGraphResult
        {
            FilterArgs = string.Join("; ", filterParts),
            InputFiles = inputFiles,
            OutputWidth = targetWidth,
            OutputHeight = targetHeight
        };
    }

    private static string Fmt(double value) =>
        value.ToString("0.###", CultureInfo.InvariantCulture);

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
        "fade" => "fade",
        _ => "fade",
    };
}
