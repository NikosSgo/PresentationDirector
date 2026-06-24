import { ref, type Ref } from 'vue'
import type { TimelineTrackData, TimelineTransitionData } from '@/types/director-timeline'
import { computeVideoTime, getCompositingOrder } from './useTimelineUtils'
import type { RenderFrame, CompositeStats } from '@/types/director-composite'

const BLEND_MODE_MAP: Record<string, GlobalCompositeOperation> = {
  normal: 'source-over',
  multiply: 'multiply',
  screen: 'screen',
  overlay: 'overlay',
  darken: 'darken',
  lighten: 'lighten',
  'color-dodge': 'color-dodge',
  'color-burn': 'color-burn',
  hardlight: 'hard-light',
  softlight: 'soft-light',
  difference: 'difference',
  exclusion: 'exclusion',
}

interface ActiveTransition {
  fromClipId: string
  toClipId: string
  fromTrackId: string
  toTrackId: string
  progress: number
  duration: number
  fromStartSeconds: number
  toSourceInSeconds: number
  toSpeed: number
  toAssetId: string
  toMaxDuration: number
  toStartSeconds: number
}

function buildActiveTransitions(
  transitions: TimelineTransitionData[],
  tracks: TimelineTrackData[],
  playheadTime: number,
): ActiveTransition[] {
  const result: ActiveTransition[] = []

  for (const trans of transitions) {
    let fromClip: TimelineTrackData['clips'][number] | undefined
    let toClip: TimelineTrackData['clips'][number] | undefined
    let fromTrack: TimelineTrackData | undefined

    for (const track of tracks) {
      for (const clip of track.clips) {
        if (clip.patchOperationId === trans.fromOpId) {
          fromClip = clip
          fromTrack = track
        }
        if (clip.patchOperationId === trans.toOpId) {
          toClip = clip
        }
      }
    }

    if (!fromClip || !toClip || !fromTrack) continue

    const transitionStart = fromClip.startSeconds + fromClip.durationSeconds - trans.duration
    const transitionEnd = fromClip.startSeconds + fromClip.durationSeconds

    if (playheadTime >= transitionStart && playheadTime < transitionEnd) {
      const progress = Math.min(1, Math.max(0,
        (playheadTime - transitionStart) / trans.duration,
      ))
      result.push({
        fromClipId: fromClip.patchOperationId,
        toClipId: toClip.patchOperationId,
        fromTrackId: fromTrack.trackId,
        toTrackId: toClip.trackId,
        progress,
        duration: trans.duration,
        fromStartSeconds: fromClip.startSeconds,
        toSourceInSeconds: toClip.sourceInSeconds,
        toSpeed: toClip.speed,
        toAssetId: toClip.assetId,
        toMaxDuration: toClip.maxDurationSeconds,
        toStartSeconds: toClip.startSeconds,
      })
    }
  }

  return result
}

function findClipInTracks(
  tracks: TimelineTrackData[],
  clipId: string,
): TimelineTrackData['clips'][number] | undefined {
  for (const track of tracks) {
    for (const clip of track.clips) {
      if (clip.patchOperationId === clipId) return clip
    }
  }
  return undefined
}

export function useCompositeRenderer(
  canvasRef: Ref<HTMLCanvasElement | null>,
  getVideoEl: (clipKey: string, assetId: string) => HTMLVideoElement | null,
) {
  const stats = ref<CompositeStats>({ drawCalls: 0, poolHits: 0, poolMisses: 0, frameTimeMs: 0 })

  // Offscreen canvas that stores the last composite frame produced from valid
  // video data. When all videos are mid-seek or not yet loaded we restore this
  // instead of showing black.
  let cacheCanvas: HTMLCanvasElement | null = null
  let cacheCtx: CanvasRenderingContext2D | null = null

  function renderFrame(
    tracks: TimelineTrackData[],
    playheadTime: number,
    frame: RenderFrame,
    noSeek = false,
    transitions: TimelineTransitionData[] = [],
  ): void {
    const canvas = canvasRef.value
    if (!canvas) return

    const t0 = performance.now()

    const w = Math.max(1, canvas.clientWidth)
    const h = Math.max(1, canvas.clientHeight)

    canvas.width = Math.round(w * frame.scale)
    canvas.height = Math.round(h * frame.scale)
    const ctx = canvas.getContext('2d')
    if (!ctx) return

    ctx.scale(frame.scale, frame.scale)

    ctx.fillStyle = '#000000'
    ctx.fillRect(0, 0, w, h)

    const { videoTracks } = getCompositingOrder(tracks)
    const activeTransitions = transitions.length > 0
      ? buildActiveTransitions(transitions, tracks, playheadTime)
      : []

    // Build lookup: clipId → whether it's the outgoing (from) part of a transition
    const fromTransitionAlpha = new Map<string, number>()
    const toTransitionClipIds = new Set<string>()
    for (const at of activeTransitions) {
      fromTransitionAlpha.set(at.fromClipId, 1 - at.progress)
      toTransitionClipIds.add(at.toClipId)
    }

    let drawCalls = 0
    let anyDrawn = false

    for (const track of videoTracks) {
      if (track.muted || track.locked) continue

      for (const clip of track.clips) {
        if (!clip.enabled) continue
        const end = clip.startSeconds + clip.durationSeconds
        if (playheadTime < clip.startSeconds || playheadTime >= end) continue

        const clipKey = clip.patchOperationId ?? clip.assetId
        const video = getVideoEl(clipKey, clip.assetId)
        if (!video) continue

        if (!video.seeking && video.readyState >= 2) {
          ctx.save()

          // Apply clip transform + transition fade alpha
          const transitionAlpha = fromTransitionAlpha.get(clip.patchOperationId)
          const effectiveAlpha = (clip.transform?.opacity ?? 1) * (transitionAlpha ?? 1)
          ctx.globalAlpha = effectiveAlpha

          if (clip.transform) {
            ctx.translate(w / 2 + clip.transform.posX, h / 2 + clip.transform.posY)
            ctx.scale(clip.transform.scale ?? 1, clip.transform.scale ?? 1)
            ctx.rotate((clip.transform.rotation ?? 0) * Math.PI / 180)
            ctx.translate(-w / 2, -h / 2)
          }

          const blendOp = BLEND_MODE_MAP[track.blendMode] ?? 'source-over'
          ctx.globalCompositeOperation = blendOp

          ctx.drawImage(video, 0, 0, w, h)
          ctx.restore()
          anyDrawn = true
        }

        if (!noSeek && !video.seeking) {
          const targetTime = computeVideoTime(clip, playheadTime)
          if (Math.abs(video.currentTime - targetTime) > 0.05) {
            video.currentTime = targetTime
          }
        }

        drawCalls++
      }

      // Render incoming transition clips (fade-in) — these may be outside
      // their normal time range because the transition shifts them earlier.
      for (const at of activeTransitions) {
        if (at.toTrackId !== track.trackId) continue

        const clip = findClipInTracks([track], at.toClipId)
        if (!clip) continue

        const clipKey = at.toClipId
        const video = getVideoEl(clipKey, at.toAssetId)
        if (!video) continue

        // Calculate effective time within the incoming clip during transition
        const elapsedInTransition = playheadTime - (clip.startSeconds - at.duration)
        const effectiveTime = at.toSourceInSeconds + at.toSpeed * Math.max(0, elapsedInTransition)

        if (!video.seeking && video.readyState >= 2) {
          ctx.save()
          ctx.globalAlpha = (clip.transform?.opacity ?? 1) * at.progress
          if (clip.transform) {
            ctx.translate(w / 2 + clip.transform.posX, h / 2 + clip.transform.posY)
            ctx.scale(clip.transform.scale ?? 1, clip.transform.scale ?? 1)
            ctx.rotate((clip.transform.rotation ?? 0) * Math.PI / 180)
            ctx.translate(-w / 2, -h / 2)
          }
          const blendOp = BLEND_MODE_MAP[track.blendMode] ?? 'source-over'
          ctx.globalCompositeOperation = blendOp
          ctx.drawImage(video, 0, 0, w, h)
          ctx.restore()
          anyDrawn = true
        }

        if (!noSeek && !video.seeking) {
          if (Math.abs(video.currentTime - effectiveTime) > 0.05) {
            video.currentTime = effectiveTime
          }
        }

        drawCalls++
      }
    }

    if (anyDrawn) {
      if (!cacheCanvas) {
        cacheCanvas = document.createElement('canvas')
        cacheCtx = cacheCanvas.getContext('2d')
      }
      if (cacheCtx) {
        cacheCanvas.width = canvas.width
        cacheCanvas.height = canvas.height
        cacheCtx.drawImage(canvas, 0, 0)
      }
    } else if (cacheCanvas) {
      ctx.save()
      ctx.setTransform(frame.scale, 0, 0, frame.scale, 0, 0)
      ctx.drawImage(cacheCanvas, 0, 0)
      ctx.restore()
    }

    const t1 = performance.now()
    stats.value = { drawCalls, poolHits: 0, poolMisses: 0, frameTimeMs: Math.round((t1 - t0) * 10) / 10 }
  }

  return { renderFrame, stats }
}
