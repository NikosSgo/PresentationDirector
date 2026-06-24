import { ref, computed, type Ref } from 'vue'
import { useEditorStore } from '@/stores/editor'

export type DragType = 'move' | 'trim-left' | 'trim-right' | null

export interface DragInfo {
  type: Exclude<DragType, null>
  clipId: string
  startMouseX: number
  startMouseY: number
  startSeconds: number
  startTrackIndex: number
  startSourceIn: number
  startDuration: number
  maxDurationSeconds: number
  currentDeltaSeconds: number
  currentDeltaTracks: number
}

export interface ClipEdge {
  id: string
  start: number
  end: number
}

export interface SnapLine {
  seconds: number
  edge: 'left' | 'right' | 'both'
}

const SNAP_THRESHOLD_SEC = 0.1

export function useTimelineDrag(pxPerSec: Ref<number>) {
  const dragState = ref<DragInfo | null>(null)
  const clipEdges = ref<ClipEdge[]>([])
  const snapLine = ref<SnapLine | null>(null)

  const isDragging = computed(() => dragState.value !== null)

  function setClipEdges(edges: ClipEdge[]) {
    clipEdges.value = edges
  }

  function pxToSec(px: number): number {
    return px / pxPerSec.value
  }

  function snapValue(value: number, excludeId?: string): number {
    let closest = value
    let minDist = SNAP_THRESHOLD_SEC
    for (const edge of clipEdges.value) {
      if (excludeId !== undefined && edge.id === excludeId) continue
      const dStart = Math.abs(value - edge.start)
      const dEnd = Math.abs(value - edge.end)
      if (dStart < minDist) { minDist = dStart; closest = edge.start }
      if (dEnd < minDist) { minDist = dEnd; closest = edge.end }
    }
    return closest
  }

  const editorStore = useEditorStore()
  function computeSnap(value: number, excludeId?: string): number {
    if (!editorStore.snapEnabled) return value
    let closest = value
    let minDist = SNAP_THRESHOLD_SEC
    for (const edge of clipEdges.value) {
      if (excludeId !== undefined && edge.id === excludeId) continue
      const dStart = Math.abs(value - edge.start)
      const dEnd = Math.abs(value - edge.end)
      if (dStart < minDist) { minDist = dStart; closest = edge.start }
      if (dEnd < minDist) { minDist = dEnd; closest = edge.end }
    }
    return closest
  }

  function startDrag(
    type: Exclude<DragType, null>,
    clipId: string,
    event: PointerEvent,
    startSeconds: number,
    trackIndex: number,
    sourceInSeconds: number,
    durationSeconds: number,
    maxDurationSeconds: number = Infinity,
  ) {
    if (event.button !== 0) return // only primary button
    event.preventDefault()
    const el = event.currentTarget as HTMLElement
    el.setPointerCapture(event.pointerId)

    dragState.value = {
      type,
      clipId,
      startMouseX: event.clientX,
      startMouseY: event.clientY,
      startSeconds,
      startTrackIndex: trackIndex,
      startSourceIn: sourceInSeconds,
      startDuration: durationSeconds,
      maxDurationSeconds,
      currentDeltaSeconds: 0,
      currentDeltaTracks: 0,
    }
  }

  function onPointerMove(event: PointerEvent) {
    const d = dragState.value
    if (!d) return

    const dx = event.clientX - d.startMouseX
    const dy = event.clientY - d.startMouseY

    d.currentDeltaSeconds = pxToSec(dx)
    d.currentDeltaTracks = Math.round(dy / 62)
    updateSnapLineForDrag()
  }

  function updateSnapLineForDrag() {
    const d = dragState.value
    if (!d) { snapLine.value = null; return }

    if (d.type === 'move') {
      const startSec = Math.max(0, d.startSeconds + d.currentDeltaSeconds)
      const rightSec = startSec + d.startDuration
      const snapLeft = computeSnap(startSec, d.clipId)
      const snapRight = computeSnap(rightSec, d.clipId)
      const dLeft = Math.abs(snapLeft - startSec)
      const dRight = Math.abs(snapRight - rightSec)

      if (dLeft < SNAP_THRESHOLD_SEC && dRight < SNAP_THRESHOLD_SEC && Math.abs(snapLeft - snapRight) < 0.01) {
        snapLine.value = { seconds: snapLeft, edge: 'both' }
      } else if (dLeft <= dRight && dLeft < SNAP_THRESHOLD_SEC) {
        snapLine.value = { seconds: snapLeft, edge: 'left' }
      } else if (dRight < SNAP_THRESHOLD_SEC) {
        snapLine.value = { seconds: snapRight, edge: 'right' }
      } else {
        snapLine.value = null
      }
    } else if (d.type === 'trim-left') {
      const newStart = Math.max(0, d.startSeconds + d.currentDeltaSeconds)
      const snappedStart = computeSnap(newStart, d.clipId)
      snapLine.value = Math.abs(snappedStart - newStart) < SNAP_THRESHOLD_SEC
        ? { seconds: snappedStart, edge: 'left' }
        : null
    } else if (d.type === 'trim-right') {
      const rightEdge = d.startSeconds + d.startDuration + d.currentDeltaSeconds
      const snappedRight = computeSnap(rightEdge, d.clipId)
      snapLine.value = Math.abs(snappedRight - rightEdge) < SNAP_THRESHOLD_SEC
        ? { seconds: snappedRight, edge: 'right' }
        : null
    } else {
      snapLine.value = null
    }
  }

  function endDrag(): {
    type: Exclude<DragType, null>
    clipId: string
    newStartSeconds: number
    newTrackIndex: number
    newSourceInSeconds: number
    newDurationSeconds: number
  } | null {
    const d = dragState.value
    if (!d) return null

    let newStartSeconds = d.startSeconds
    let newTrackIndex = d.startTrackIndex
    let newSourceInSeconds = d.startSourceIn
    let newDurationSeconds = d.startDuration

    if (d.type === 'move') {
      newStartSeconds = Math.max(0, d.startSeconds + d.currentDeltaSeconds)
      newTrackIndex = Math.max(0, d.startTrackIndex + d.currentDeltaTracks)
      // Snap left and right edges
      const snapped = snapValue(newStartSeconds, d.clipId)
      const rightEdge = newStartSeconds + newDurationSeconds
      const snappedRight = snapValue(rightEdge, d.clipId)
      // Prefer snapping the closer edge
      if (Math.abs(snapped - newStartSeconds) <= Math.abs(snappedRight - rightEdge)) {
        newStartSeconds = snapped
      } else {
        newStartSeconds = snappedRight - newDurationSeconds
      }
      newStartSeconds = Math.max(0, newStartSeconds)
    } else if (d.type === 'trim-left') {
      const delta = d.currentDeltaSeconds
      newStartSeconds = Math.max(0, d.startSeconds + delta)
      newSourceInSeconds = Math.max(0, d.startSourceIn + delta)
      newDurationSeconds = Math.max(0.5, d.startDuration - delta)
      // Enforce source asset bounds: sourceIn + duration <= maxDurationSeconds
      if (newSourceInSeconds + newDurationSeconds > d.maxDurationSeconds) {
        newDurationSeconds = Math.max(0.5, d.maxDurationSeconds - newSourceInSeconds)
      }
      // Snap left edge
      newStartSeconds = snapValue(newStartSeconds, d.clipId)
      newStartSeconds = Math.max(0, newStartSeconds)
      // Recalculate duration based on snapped start
      newDurationSeconds = Math.max(0.5, d.startDuration - (newStartSeconds - d.startSeconds))
      // Re-enforce bounds after snap recalc
      if (newSourceInSeconds + newDurationSeconds > d.maxDurationSeconds) {
        newDurationSeconds = Math.max(0.5, d.maxDurationSeconds - newSourceInSeconds)
      }
    } else if (d.type === 'trim-right') {
      newDurationSeconds = Math.max(0.5, d.startDuration + d.currentDeltaSeconds)
      // Enforce source asset bounds: sourceIn + duration <= maxDurationSeconds
      const maxAllowedDuration = d.maxDurationSeconds - newSourceInSeconds
      newDurationSeconds = Math.min(newDurationSeconds, Math.max(0.5, maxAllowedDuration))
      // Snap right edge
      const rightEdge = newStartSeconds + newDurationSeconds
      const snapped = snapValue(rightEdge, d.clipId)
      newDurationSeconds = Math.max(0.5, snapped - newStartSeconds)
      // Re-enforce bounds after snap recalc
      const maxAllowedAfterSnap = d.maxDurationSeconds - newSourceInSeconds
      newDurationSeconds = Math.min(newDurationSeconds, Math.max(0.5, maxAllowedAfterSnap))
    }

    dragState.value = null
    snapLine.value = null

    return {
      type: d.type,
      clipId: d.clipId,
      newStartSeconds,
      newTrackIndex,
      newSourceInSeconds,
      newDurationSeconds,
    }
  }

  function cancelDrag() {
    dragState.value = null
    snapLine.value = null
  }

  function getWorkingValues(clipId: string, defaultStart: number, defaultTrack: number, defaultSourceIn: number, defaultDuration: number) {
    const d = dragState.value
    if (!d || d.clipId !== clipId) {
      return {
        startSeconds: defaultStart,
        trackIndex: defaultTrack,
        sourceInSeconds: defaultSourceIn,
        durationSeconds: defaultDuration,
      }
    }

    let startSeconds = defaultStart
    let trackIndex = defaultTrack
    let sourceInSeconds = defaultSourceIn
    let durationSeconds = defaultDuration

    if (d.type === 'move') {
      startSeconds = Math.max(0, d.startSeconds + d.currentDeltaSeconds)
      trackIndex = Math.max(0, d.startTrackIndex + d.currentDeltaTracks)
    } else if (d.type === 'trim-left') {
      const delta = d.currentDeltaSeconds
      startSeconds = Math.max(0, d.startSeconds + delta)
      sourceInSeconds = Math.max(0, d.startSourceIn + delta)
      durationSeconds = Math.max(0.5, d.startDuration - delta)
      // Clamp to source asset bounds
      if (sourceInSeconds + durationSeconds > d.maxDurationSeconds) {
        durationSeconds = Math.max(0.5, d.maxDurationSeconds - sourceInSeconds)
      }
    } else if (d.type === 'trim-right') {
      durationSeconds = Math.max(0.5, d.startDuration + d.currentDeltaSeconds)
      // Clamp to source asset bounds
      const maxAllowedDuration = d.maxDurationSeconds - sourceInSeconds
      durationSeconds = Math.min(durationSeconds, Math.max(0.5, maxAllowedDuration))
    }

    return { startSeconds, trackIndex, sourceInSeconds, durationSeconds }
  }

  return {
    dragState,
    snapLine,
    isDragging,
    setClipEdges,
    pxToSec,
    computeSnap,
    snapValue,
    startDrag,
    onPointerMove,
    endDrag,
    cancelDrag,
    getWorkingValues,
  }
}
