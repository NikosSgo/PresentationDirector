import type { TimelineClipData, TimelineTrackData } from '@/types/director-timeline'

/**
 * Checks whether a track should be skipped during playback/selection.
 * If ANY track has solo=true, only soloed tracks play (non-soloed are effectively muted).
 * If NO track has solo=true, falls back to standard mute/lock check.
 */
function isTrackEffectivelyMuted(track: TimelineTrackData, tracks: TimelineTrackData[]): boolean {
  if (track.locked) return true
  const hasAnySolo = tracks.some((t) => t.solo)
  if (hasAnySolo) return !track.solo
  return track.muted
}

export function findClipAtPlayhead(
  tracks: TimelineTrackData[],
  playheadTime: number,
): TimelineClipData | null {
  for (let i = tracks.length - 1; i >= 0; i--) {
    const track = tracks[i]
    if (isTrackEffectivelyMuted(track, tracks) || (track.type !== 'video' && track.type !== 'text')) continue
    for (const clip of track.clips) {
      if (!clip.enabled) continue
      const end = clip.startSeconds + clip.durationSeconds
      if (playheadTime >= clip.startSeconds && playheadTime < end) {
        return clip
      }
    }
  }
  return null
}

export function findAllClipsAtPlayhead(
  tracks: TimelineTrackData[],
  playheadTime: number,
): TimelineClipData[] {
  const result: TimelineClipData[] = []
  for (const track of tracks) {
    if (isTrackEffectivelyMuted(track, tracks)) continue
    for (const clip of track.clips) {
      if (!clip.enabled) continue
      const end = clip.startSeconds + clip.durationSeconds
      if (playheadTime >= clip.startSeconds && playheadTime < end) {
        result.push(clip)
      }
    }
  }
  return result
}

export function computeVideoTime(clip: TimelineClipData, playheadTime: number): number {
  return (playheadTime - clip.startSeconds) * clip.speed + clip.sourceInSeconds
}

export function getCompositingOrder(tracks: TimelineTrackData[]): {
  videoTracks: TimelineTrackData[]
  audioTracks: TimelineTrackData[]
} {
  const videoTracks = tracks
    .filter(t => t.type === 'video' || t.type === 'text')
    .sort((a, b) => a.index - b.index)

  const audioTracks = tracks
    .filter(t => t.type === 'audio')
    .sort((a, b) => a.index - b.index)

  return { videoTracks, audioTracks }
}
