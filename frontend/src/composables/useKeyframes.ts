import { computed } from 'vue'
import { usePatchStore } from '@/stores/patch'
import { OP } from '@/constants/operation-types'
import { safeParsePayload } from '@/utils/safeParse'
import type { KeyframeData, AnimatedProperty, EasingType, BezierControlPoint } from '@/types/director-keyframe'
import type { TimelineClipData, TimelineClipTransform, TimelineTrackData } from '@/types/director-timeline'

type KeyframeMap = Map<string, Map<AnimatedProperty, KeyframeData[]>>

const DEFAULT_BEZIER_CP1: BezierControlPoint = { x: 0.4, y: 0 }
const DEFAULT_BEZIER_CP2: BezierControlPoint = { x: 0.2, y: 1 }

/**
 * Evaluates a single component (x or y) of a cubic bezier curve from (0,0) to (1,1)
 * with control points P1=(p1,p1_dim) and P2=(p2,p2_dim).
 * Used both for time remapping (solving X → t) and Y evaluation, and for canvas drawing.
 */
export function evaluateBezierComponent(p1: number, p2: number, t: number): number {
  const mt = 1 - t
  return 3 * p1 * mt * mt * t + 3 * p2 * mt * t * t + t * t * t
}

function evaluateBezierDerivative(p1: number, p2: number, t: number): number {
  const mt = 1 - t
  return 3 * p1 * mt * mt + 6 * p2 * mt * t - 6 * p1 * mt * t + 3 * t * t
}

export function cubicBezier(t: number, cp1: BezierControlPoint, cp2: BezierControlPoint): number {
  if (t <= 0) return 0
  if (t >= 1) return 1

  // Newton-Raphson: solve x(t0) = t for the parametric t0
  let t0 = t
  for (let i = 0; i < 10; i++) {
    const x = evaluateBezierComponent(cp1.x, cp2.x, t0) - t
    if (Math.abs(x) < 1e-7) break
    const dx = evaluateBezierDerivative(cp1.x, cp2.x, t0)
    if (Math.abs(dx) < 1e-7) break
    t0 = t0 - x / dx
  }
  t0 = Math.max(0, Math.min(1, t0))

  return evaluateBezierComponent(cp1.y, cp2.y, t0)
}

function applyEasing(t: number, easing: EasingType, cp1?: BezierControlPoint, cp2?: BezierControlPoint): number {
  switch (easing) {
    case 'linear':
      return t
    case 'ease-in':
      return t * t
    case 'ease-out':
      return t * (2 - t)
    case 'ease-in-out':
      return t < 0.5 ? 2 * t * t : -1 + (4 - 2 * t) * t
    case 'bezier':
      return cubicBezier(t, cp1 ?? DEFAULT_BEZIER_CP1, cp2 ?? DEFAULT_BEZIER_CP2)
  }
}

function interpolate(keyframes: KeyframeData[], clipLocalTime: number): number {
  if (keyframes.length === 0) return 0
  if (clipLocalTime <= keyframes[0].timeSeconds) return keyframes[0].value
  if (clipLocalTime >= keyframes[keyframes.length - 1].timeSeconds)
    return keyframes[keyframes.length - 1].value

  for (let i = 0; i < keyframes.length - 1; i++) {
    const a = keyframes[i]
    const b = keyframes[i + 1]
    if (clipLocalTime >= a.timeSeconds && clipLocalTime <= b.timeSeconds) {
      const duration = b.timeSeconds - a.timeSeconds
      if (duration <= 0) return a.value
      const rawT = (clipLocalTime - a.timeSeconds) / duration
      const easedT = applyEasing(rawT, b.easing, b.controlPoint1, b.controlPoint2)
      return a.value + (b.value - a.value) * easedT
    }
  }

  return keyframes[keyframes.length - 1].value
}

export function useKeyframes() {
  const patchStore = usePatchStore()

  const keyframesByClip = computed<KeyframeMap>(() => {
    const patch = patchStore.draftPatch
    if (!patch) return new Map()

    const ops = Array.isArray(patch.operations) ? patch.operations : []
    const removedIds = new Set<string>()
    const result: KeyframeMap = new Map()

    for (const op of [...ops].sort((a, b) => a.sortOrder - b.sortOrder)) {
      const payload = safeParsePayload(op.payloadJson)

      if (op.operationType === OP.REMOVE_KEYFRAME) {
        const target = String(payload['targetOperationId'] ?? '')
        if (target) removedIds.add(target)
        continue
      }

      if (op.operationType === OP.ADD_KEYFRAME) {
        if (removedIds.has(op.patchOperationId)) continue

        const clipId = String(payload['targetOperationId'] ?? '')
        const property = payload['property'] as AnimatedProperty | undefined
        const timeSeconds = Number(payload['timeSeconds'] ?? 0)
        const value = Number(payload['value'] ?? 0)
        const easing = (payload['easing'] as EasingType) ?? 'linear'

        if (!clipId || !property) continue

        const kf: KeyframeData = {
          patchOperationId: op.patchOperationId,
          clipId,
          property,
          timeSeconds,
          value,
          easing,
        }

        if (!result.has(clipId)) {
          result.set(clipId, new Map())
        }
        const propMap = result.get(clipId)!
        if (!propMap.has(property)) {
          propMap.set(property, [])
        }
        propMap.get(property)!.push(kf)
      }
    }

    for (const [, propMap] of result) {
      for (const [, kfs] of propMap) {
        kfs.sort((a, b) => a.timeSeconds - b.timeSeconds)
      }
    }

    return result
  })

  const hasKeyframes = computed(() => {
    for (const [, propMap] of keyframesByClip.value) {
      if (propMap.size > 0) return true
    }
    return false
  })

  function evaluate(clipId: string, property: AnimatedProperty, clipLocalTime: number): number | null {
    const kfs = keyframesByClip.value.get(clipId)?.get(property)
    if (!kfs || kfs.length === 0) return null
    return interpolate(kfs, clipLocalTime)
  }

  function evaluateTransform(clip: TimelineClipData, clipLocalTime: number): TimelineClipTransform | null {
    const clipId = clip.patchOperationId
    const clipKfs = keyframesByClip.value.get(clipId)
    if (!clipKfs || clipKfs.size === 0) return null

    const base = clip.transform ?? { posX: 0, posY: 0, scale: 1, rotation: 0, opacity: 1 }

    const posX = clipKfs.get('posX')
    const posY = clipKfs.get('posY')
    const scale = clipKfs.get('scale')
    const rotation = clipKfs.get('rotation')
    const opacity = clipKfs.get('opacity')

    if (!posX && !posY && !scale && !rotation && !opacity) return null

    return {
      posX: posX ? interpolate(posX, clipLocalTime) : base.posX,
      posY: posY ? interpolate(posY, clipLocalTime) : base.posY,
      scale: scale ? interpolate(scale, clipLocalTime) : base.scale,
      rotation: rotation ? interpolate(rotation, clipLocalTime) : base.rotation,
      opacity: opacity ? interpolate(opacity, clipLocalTime) : base.opacity,
    }
  }

  function maybeAnimatedTransform(
    clip: TimelineClipData,
    clipLocalTime: number,
  ): TimelineClipTransform | null {
    const clipId = clip.patchOperationId
    const clipKfs = keyframesByClip.value.get(clipId)
    if (!clipKfs) return null
    const posX = clipKfs.get('posX')
    const posY = clipKfs.get('posY')
    const scale = clipKfs.get('scale')
    const rotation = clipKfs.get('rotation')
    const opacity = clipKfs.get('opacity')
    if (!posX && !posY && !scale && !rotation && !opacity) return null
    const base = clip.transform ?? { posX: 0, posY: 0, scale: 1, rotation: 0, opacity: 1 }
    return {
      posX: posX ? interpolate(posX, clipLocalTime) : base.posX,
      posY: posY ? interpolate(posY, clipLocalTime) : base.posY,
      scale: scale ? interpolate(scale, clipLocalTime) : base.scale,
      rotation: rotation ? interpolate(rotation, clipLocalTime) : base.rotation,
      opacity: opacity ? interpolate(opacity, clipLocalTime) : base.opacity,
    }
  }

  function getAnimatedVolume(clipId: string, clipLocalTime: number): number | null {
    const kfs = keyframesByClip.value.get(clipId)?.get('volume')
    if (!kfs || kfs.length === 0) return null
    return interpolate(kfs, clipLocalTime)
  }

  function getAnimatedSpeed(clipId: string, clipLocalTime: number): number | null {
    const kfs = keyframesByClip.value.get(clipId)?.get('speed')
    if (!kfs || kfs.length === 0) return null
    return interpolate(kfs, clipLocalTime)
  }

  /**
   * Merges keyframe animation into track data for a given playhead time.
   * Returns new track/clip object references only for clips with active keyframes.
   */
  function resolveAnimatedTracks(
    tracks: TimelineTrackData[],
    playheadTime: number,
  ): TimelineTrackData[] {
    const result: TimelineTrackData[] = []
    for (const track of tracks) {
      let trackModified = false
      const animatedClips = track.clips.map((clip) => {
        const clipId = clip.patchOperationId
        const clipKfs = keyframesByClip.value.get(clipId)
        if (!clipKfs || clipKfs.size === 0) return clip

        const clipLocalTime = playheadTime - clip.startSeconds
        let modified = false

        const newTransform = maybeAnimatedTransform(clip, clipLocalTime)
        if (newTransform) modified = true

        const newVolume = clipKfs.has('volume')
          ? interpolate(clipKfs.get('volume')!, clipLocalTime)
          : null
        if (newVolume !== null) modified = true

        const newSpeed = clipKfs.has('speed')
          ? interpolate(clipKfs.get('speed')!, clipLocalTime)
          : null
        if (newSpeed !== null) modified = true

        if (!modified) return clip
        trackModified = true
        return {
          ...clip,
          ...(newTransform ? { transform: newTransform } : {}),
          ...(newVolume !== null ? { volume: newVolume } : {}),
          ...(newSpeed !== null ? { speed: newSpeed } : {}),
        }
      })
      result.push(trackModified ? { ...track, clips: animatedClips } : track)
    }
    return result
  }

  return {
    keyframesByClip,
    hasKeyframes,
    evaluate,
    evaluateTransform,
    getAnimatedVolume,
    getAnimatedSpeed,
    resolveAnimatedTracks,
  }
}
