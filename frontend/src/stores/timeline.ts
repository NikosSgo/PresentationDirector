import { defineStore } from 'pinia'
import { computed, ref } from 'vue'
import { usePatchStore } from '@/stores/patch'
import { useProjectStore } from '@/stores/project'
import { safeParsePayload } from '@/utils/safeParse'
import { OP } from '@/constants/operation-types'
import type { DirectorAsset } from '@/types/director-project'
import type { TimelineClipData, TimelineTrackData, TimelineTransitionData, TimelineMarkerData, TimelineWorkArea } from '@/types/director-timeline'
import type { DirectorPatchOperation } from '@/types/director-patch'

export const useTimelineStore = defineStore('timeline', () => {
  const patchStore = usePatchStore()
  const projectStore = useProjectStore()

  // Monotonically increasing epoch — bumped after each successful mutation round-trip.
  const lastRefreshEpoch = ref(0)

  function bumpEpoch() {
    lastRefreshEpoch.value++
  }

  // ── Clips derivation ──
  // Replays all clip-related operations in order, building a mutable map.

  const clips = computed<TimelineClipData[]>(() => {
    const patch = patchStore.activeEditPatch
    if (!patch) return []

    const items = new Map<string, TimelineClipData>()
    const assets = projectStore.assets
    const ops = Array.isArray(patch.operations) ? patch.operations : []
    const removedOpIds = new Set<string>()

    for (const op of [...ops].sort((a, b) => a.sortOrder - b.sortOrder)) {
      const payload = safeParsePayload(op.payloadJson)

      if (op.operationType === OP.ADD_ASSET_TO_TIMELINE) {
        const assetId = String(payload['assetId'] ?? '')
        const asset = assets.find((a: DirectorAsset) => a.assetId === assetId)
        const trackIndex = Number(payload['trackIndex'] ?? 0)
        const trackId = String(payload['trackId'] ?? `track-synthetic-${trackIndex}`)
        const assetDuration = asset?.durationSeconds ?? 1
        items.set(op.patchOperationId, {
          patchOperationId: op.patchOperationId,
          trackIndex,
          trackId,
          startSeconds: Number(payload['startSeconds'] ?? 0),
          sourceInSeconds: Number(payload['sourceInSeconds'] ?? 0),
          durationSeconds: Number(payload['durationSeconds'] ?? assetDuration),
          maxDurationSeconds: assetDuration,
          assetName: (asset?.name ?? assetId) || 'Missing asset',
          assetId,
          speed: 1,
          volume: 1,
          motionBlur: 0,
          transform: null,
          enabled: true,
          fadeInSeconds: 0,
          fadeOutSeconds: 0,
        })
      }

      if (op.operationType === OP.TRIM_CLIP) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const sourceInSeconds = Number(payload['sourceInSeconds'] ?? 0)
        const durationSeconds = Number(payload['durationSeconds'] ?? 1)
        if (targetOperationId && items.has(targetOperationId)) {
          const clip = items.get(targetOperationId)!
          clip.sourceInSeconds = sourceInSeconds
          clip.durationSeconds = durationSeconds
          if (payload['startSeconds'] !== undefined) {
            clip.startSeconds = Number(payload['startSeconds'])
          }
        } else {
          const assetId = String(payload['assetId'] ?? '')
          for (const clip of items.values()) {
            if (clip.assetId === assetId) {
              clip.sourceInSeconds = sourceInSeconds
              clip.durationSeconds = durationSeconds
              if (payload['startSeconds'] !== undefined) {
                clip.startSeconds = Number(payload['startSeconds'])
              }
            }
          }
        }
      }

      if (op.operationType === OP.MOVE_CLIP) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          existing.trackIndex = Number(payload['trackIndex'] ?? existing.trackIndex)
          existing.startSeconds = Number(payload['startSeconds'] ?? existing.startSeconds)
          if (payload['trackId'] !== undefined) {
            existing.trackId = String(payload['trackId'])
          }
        }
      }

      if (op.operationType === OP.REMOVE_CLIP) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        if (targetOperationId) {
          removedOpIds.add(targetOperationId)
        }
      }

      if (op.operationType === OP.SPLIT_CLIP) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const splitTime = Number(payload['splitTime'] ?? 0)
        const existing = items.get(targetOperationId)
        if (existing && splitTime > 0 && splitTime < existing.durationSeconds) {
          // Left half: keep original id, trim duration
          const originalDuration = existing.durationSeconds
          existing.durationSeconds = splitTime

          // Right half: create new clip entry
          const rightId = `${op.patchOperationId}.split`
          items.set(rightId, {
            patchOperationId: rightId,
            trackIndex: existing.trackIndex,
            trackId: existing.trackId,
            startSeconds: existing.startSeconds + splitTime,
            sourceInSeconds: existing.sourceInSeconds + splitTime,
            durationSeconds: originalDuration - splitTime,
            maxDurationSeconds: existing.maxDurationSeconds,
            assetName: existing.assetName,
            assetId: existing.assetId,
            speed: existing.speed,
            volume: existing.volume,
            motionBlur: existing.motionBlur,
            transform: existing.transform,
            enabled: existing.enabled,
            fadeInSeconds: existing.fadeInSeconds,
            fadeOutSeconds: existing.fadeOutSeconds,
          })
        }
      }

      if (op.operationType === OP.SET_CLIP_SPEED) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          existing.speed = Number(payload['speed'] ?? 1)
        }
      }

      if (op.operationType === OP.SET_CLIP_VOLUME) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          existing.volume = Number(payload['volume'] ?? 1)
        }
      }

      if (op.operationType === OP.SET_CLIP_MOTION_BLUR) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          existing.motionBlur = Number(payload['amount'] ?? 0)
        }
      }

      if (op.operationType === OP.SET_CLIP_FADE) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          if (payload['fadeInSeconds'] != null) existing.fadeInSeconds = Math.max(0, Number(payload['fadeInSeconds']))
          if (payload['fadeOutSeconds'] != null) existing.fadeOutSeconds = Math.max(0, Number(payload['fadeOutSeconds']))
        }
      }

      if (op.operationType === OP.SET_CLIP_TRANSFORM) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          existing.transform = {
            posX: Number(payload['posX'] ?? existing.transform?.posX ?? 0),
            posY: Number(payload['posY'] ?? existing.transform?.posY ?? 0),
            scale: Number(payload['scale'] ?? existing.transform?.scale ?? 1),
            rotation: Number(payload['rotation'] ?? existing.transform?.rotation ?? 0),
            opacity: Number(payload['opacity'] ?? existing.transform?.opacity ?? 1),
          }
        }
      }

      if (op.operationType === OP.SET_CLIP_ENABLED) {
        const targetOperationId = String(payload['targetOperationId'] ?? '')
        const existing = items.get(targetOperationId)
        if (existing) {
          existing.enabled = payload['enabled'] !== false
        }
      }

      if (op.operationType === OP.MERGE_CLIPS) {
        const clipIds: string[] = Array.isArray(payload['clipIds']) ? payload['clipIds'] : []
        const mergedStartSeconds = Number(payload['mergedStartSeconds'] ?? 0)
        const mergedDurationSeconds = Number(payload['mergedDurationSeconds'] ?? 5)
        const trackId = String(payload['trackId'] ?? '')

        const firstClipId = clipIds[0]
        if (firstClipId) {
          const firstClip = items.get(firstClipId)
          if (firstClip) {
            items.set(op.patchOperationId, {
              patchOperationId: op.patchOperationId,
              trackIndex: firstClip.trackIndex,
              trackId: trackId || firstClip.trackId,
              startSeconds: mergedStartSeconds,
              sourceInSeconds: 0,
              durationSeconds: mergedDurationSeconds,
              maxDurationSeconds: mergedDurationSeconds,
              assetName: `Merged (${clipIds.length} clips)`,
              assetId: firstClip.assetId,
              speed: 1,
              volume: 1,
              motionBlur: 0,
              transform: null,
              enabled: true,
              fadeInSeconds: 0,
              fadeOutSeconds: 0,
            })
          }
        }
      }
    }

    for (const removedId of removedOpIds) {
      items.delete(removedId)
    }

    return Array.from(items.values())
  })

  // ── Tracks derivation ──
  // First pass: process add-track / update-track / remove-track / reorder-track operations.
  // Second pass: distribute clips into their tracks.
  // Fallback: if no add-track operations exist, derive tracks from clip trackIndex (backward compat).

  interface DraftTrack {
    trackId: string
    index: number
    type: 'video' | 'audio' | 'text'
    label: string
    muted: boolean
    locked: boolean
    solo: boolean
    height: number | null
    blendMode: string
  }

  const tracks = computed<TimelineTrackData[]>(() => {
    const patch = patchStore.activeEditPatch
    if (!patch) return []

    const ops = Array.isArray(patch.operations) ? patch.operations : []

    // Phase 1: build track definitions from add-track operations
    const trackDefs = new Map<string, DraftTrack>()
    let hasAddTrackOps = false

    for (const op of [...ops].sort((a, b) => a.sortOrder - b.sortOrder)) {
      const payload = safeParsePayload(op.payloadJson)

      if (op.operationType === OP.ADD_TRACK) {
        hasAddTrackOps = true
        const trackId = String(payload['trackId'] ?? '')
        if (!trackId) continue
        trackDefs.set(trackId, {
          trackId,
          index: Number(payload['index'] ?? 0),
          type: (payload['type'] as 'video' | 'audio' | 'text') ?? 'video',
          label: String(payload['label'] ?? `Track ${(Number(payload['index'] ?? 0)) + 1}`),
          muted: payload['muted'] === true,
          locked: payload['locked'] === true,
          solo: payload['solo'] === true,
          height: payload['height'] != null ? Number(payload['height']) : null,
          blendMode: String(payload['blendMode'] ?? 'normal'),
        })
      }

      if (op.operationType === OP.UPDATE_TRACK) {
        const trackId = String(payload['trackId'] ?? '')
        const existing = trackDefs.get(trackId)
        if (existing) {
          const props = (payload['props'] as Record<string, unknown>) ?? {}
          if (typeof props['muted'] === 'boolean') existing.muted = props['muted']
          if (typeof props['locked'] === 'boolean') existing.locked = props['locked']
          if (typeof props['solo'] === 'boolean') existing.solo = props['solo']
          if (typeof props['height'] === 'number') existing.height = props['height']
          if (typeof props['blendMode'] === 'string') existing.blendMode = props['blendMode']
          if (typeof props['label'] === 'string') existing.label = props['label']
          if (typeof props['index'] === 'number') existing.index = props['index']
          if (props['type'] === 'video' || props['type'] === 'audio' || props['type'] === 'text') {
            existing.type = props['type']
          }
        }
      }

      if (op.operationType === OP.REMOVE_TRACK) {
        const trackId = String(payload['trackId'] ?? '')
        trackDefs.delete(trackId)
      }

      if (op.operationType === OP.REORDER_TRACK) {
        const trackId = String(payload['trackId'] ?? '')
        const existing = trackDefs.get(trackId)
        if (existing) {
          existing.index = Number(payload['newIndex'] ?? existing.index)
        }
      }
    }

    // Phase 2: group clips into tracks
    const clipsByTrackId = new Map<string, TimelineClipData[]>()
    for (const clip of clips.value) {
      const list = clipsByTrackId.get(clip.trackId) ?? []
      list.push(clip)
      clipsByTrackId.set(clip.trackId, list)
    }

    // Phase 3: build output tracks
    if (hasAddTrackOps) {
      return Array.from(trackDefs.values())
        .sort((a, b) => a.index - b.index)
        .map((def) => ({
          trackId: def.trackId,
          index: def.index,
          type: def.type,
          label: def.label,
          muted: def.muted,
          locked: def.locked,
          solo: def.solo,
          height: def.height,
          blendMode: def.blendMode,
          clips: (clipsByTrackId.get(def.trackId) ?? []).sort(
            (a, b) => a.startSeconds - b.startSeconds,
          ),
        }))
    }

    // Fallback: derive tracks from clip trackIndex (for projects without add-track ops)
    const byIndex = new Map<number, TimelineClipData[]>()
    for (const clip of clips.value) {
      const list = byIndex.get(clip.trackIndex) ?? []
      list.push(clip)
      byIndex.set(clip.trackIndex, list)
    }
    return Array.from(byIndex.entries())
      .sort((a, b) => a[0] - b[0])
      .map(([trackIndex, trackClips]) => ({
        trackId: `track-synthetic-${trackIndex}`,
        index: trackIndex,
        type: 'video' as const,
        label: `V${trackIndex + 1}`,
        muted: false,
        locked: false,
        solo: false,
        height: null,
        blendMode: 'normal',
        clips: trackClips.sort((a, b) => a.startSeconds - b.startSeconds),
      }))
  })

  // ── Transitions derivation ──

  const transitions = computed<TimelineTransitionData[]>(() => {
    const patch = patchStore.activeEditPatch
    if (!patch) return []

    const ops = Array.isArray(patch.operations) ? patch.operations : []
    const result: TimelineTransitionData[] = []
    const removedIds = new Set<string>()

    for (const op of [...ops].sort((a, b) => a.sortOrder - b.sortOrder)) {
      const payload = safeParsePayload(op.payloadJson)

      if (op.operationType === OP.ADD_TRANSITION) {
        const transitionId = String(payload['transitionId'] ?? '')
        if (!transitionId) continue
        result.push({
          transitionId,
          type: String(payload['type'] ?? 'cross-dissolve'),
          fromOpId: String(payload['fromOpId'] ?? ''),
          toOpId: String(payload['toOpId'] ?? ''),
          duration: Number(payload['duration'] ?? 0),
          label: payload['label'] != null ? String(payload['label']) : undefined,
        })
      }

      if (op.operationType === OP.UPDATE_TRANSITION) {
        const transitionId = String(payload['transitionId'] ?? '')
        const existing = result.find((t) => t.transitionId === transitionId)
        if (existing) {
          if (payload['type'] != null) existing.type = String(payload['type'])
          if (payload['duration'] != null) existing.duration = Number(payload['duration'])
        }
      }

      if (op.operationType === OP.REMOVE_TRANSITION) {
        const transitionId = String(payload['transitionId'] ?? '')
        if (transitionId) removedIds.add(transitionId)
      }
    }

    return result.filter((t) => !removedIds.has(t.transitionId))
  })

  // ── Markers derivation ──
  // Aggregated from ALL non-discarded patches so chapter markers remain visible
  // even after their patch has been submitted/applied.
  const markers = computed<TimelineMarkerData[]>(() => {
    const allPatches = patchStore.patches
    if (!allPatches.length) return []

    const ignoredStatuses = new Set(['discarded', 'failed'])
    const result: TimelineMarkerData[] = []
    const removedIds = new Set<string>()

    const allOps = allPatches
      .filter((p) => !ignoredStatuses.has(p.status))
      .flatMap((p) => Array.isArray(p.operations) ? p.operations : [])
      .sort((a, b) => a.sortOrder - b.sortOrder)

    for (const op of allOps) {
      const payload = safeParsePayload(op.payloadJson)

      if (op.operationType === OP.ADD_MARKER) {
        const markerId = String(payload['markerId'] ?? '')
        if (!markerId) continue
        result.push({
          markerId,
          time: Number(payload['time'] ?? 0),
          label: payload['label'] != null ? String(payload['label']) : undefined,
          color: payload['color'] != null ? String(payload['color']) : undefined,
        })
      }

      if (op.operationType === OP.REMOVE_MARKER) {
        const markerId = String(payload['markerId'] ?? '')
        if (markerId) removedIds.add(markerId)
      }
    }

    return result.filter((m) => !removedIds.has(m.markerId))
  })

  // ── Work area derivation ──

  const workArea = computed<TimelineWorkArea | null>(() => {
    const patch = patchStore.activeEditPatch
    if (!patch) return null

    const ops = Array.isArray(patch.operations) ? patch.operations : []
    let area: TimelineWorkArea | null = null

    for (const op of [...ops].sort((a, b) => a.sortOrder - b.sortOrder)) {
      const payload = safeParsePayload(op.payloadJson)
      if (op.operationType === OP.SET_WORK_AREA) {
        area = {
          inTime: Number(payload['inTime'] ?? 0),
          outTime: Number(payload['outTime'] ?? 0),
        }
      }
    }

    return area
  })

  // ── Edit duration ──

  const editDuration = computed(() =>
    Math.max(...clips.value.map((c) => c.startSeconds + c.durationSeconds), 0),
  )

  return {
    clips,
    tracks,
    transitions,
    markers,
    workArea,
    editDuration,
    lastRefreshEpoch,
    bumpEpoch,
  }
})
