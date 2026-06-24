<script setup lang="ts">
import { computed, ref, watch, watchEffect, onMounted, onUnmounted } from 'vue'
import { useEditorStore } from '@/stores/editor'
import { useTimelineStore } from '@/stores/timeline'
import TimelineTrack from './TimelineTrack.vue'
import SubtitleTrackRow from './SubtitleTrackRow.vue'
import AppSlider from '@/components/ui/AppSlider.vue'
import type { TimelineClipData, TimelineTrackData, TimelineTransitionData, TimelineMarkerData } from '@/types/director-timeline'
import type { KeyframeData, AnimatedProperty, EasingType } from '@/types/director-keyframe'
import { useTimelineDrag, type ClipEdge, type SnapLine } from '@/composables/useTimelineInteractions'
import { useSubtitleStore } from '@/stores/subtitle'

const props = defineProps<{
  tracks: TimelineTrackData[]
  durationSeconds: number
  clipCount: number
  transitions: TimelineTransitionData[]
  keyframesByClip: Map<string, Map<AnimatedProperty, KeyframeData[]>>
  projectId?: string
}>()

const onboardingDismissed = ref(props.projectId ? localStorage.getItem(`tl-onboarding-${props.projectId}`) === '1' : false)

const emit = defineEmits([
  'moveClip',
  'trimClip',
  'removeClip',
  'addClip',
  'addTransition',
  'undo',
  'redo',
  'updateTrack',
  'reorderTrack',
  'openKeyframeEditor',
  'openCurveEditor',
  'splitClip',
  'setClipSpeed',
  'askAiAboutClip',
  'setClipFade',
  'bladeSplit',
  'addMarker',
  'removeMarker',
  'importMedia',
  'askAi',
])

const editorStore = useEditorStore()
const timelineStore = useTimelineStore()
const subtitleStore = useSubtitleStore()

const markers = computed<TimelineMarkerData[]>(() => timelineStore.markers)

// ── Clip right-click context menu (event-delegated via data-clip-id) ──
const ctxMenu = ref<{ x: number; y: number; clipId: string } | null>(null)

function onClipContextMenu(event: MouseEvent) {
  const el = (event.target as HTMLElement).closest('[data-clip-id]') as HTMLElement | null
  const clipId = el?.dataset.clipId
  if (!clipId) return // not on a clip — let the browser's native menu show
  event.preventDefault()
  editorStore.selectClip(clipId)
  // Clamp x so the menu doesn't overflow the right edge.
  ctxMenu.value = { x: Math.min(event.clientX, window.innerWidth - 190), y: event.clientY, clipId }
}
function closeCtxMenu() { ctxMenu.value = null }
function ctxSplit() { emit('splitClip'); closeCtxMenu() }
function ctxSetSpeed(speed: number) { if (ctxMenu.value) emit('setClipSpeed', ctxMenu.value.clipId, speed); closeCtxMenu() }
function ctxDelete() { if (ctxMenu.value) emit('removeClip', [ctxMenu.value.clipId]); closeCtxMenu() }
function ctxAskAi() { if (ctxMenu.value) emit('askAiAboutClip', ctxMenu.value.clipId); closeCtxMenu() }

function onWindowKeydown(e: KeyboardEvent) { if (e.key === 'Escape') closeCtxMenu() }
onMounted(() => {
  window.addEventListener('keydown', onWindowKeydown)
  window.addEventListener('resize', closeCtxMenu)
})
onUnmounted(() => {
  window.removeEventListener('keydown', onWindowKeydown)
  window.removeEventListener('resize', closeCtxMenu)
})

const MIN_ZOOM = 8
const MAX_ZOOM = 300
const ZOOM_STEP = 1.25

const pxPerSec = ref(72)
const TRACK_HEADER_OFFSET_PX = 64 // 56px (w-14 header) + 8px (gap-2 between header and clip area)
const { dragState, snapLine, setClipEdges, computeSnap, startDrag, onPointerMove: clipDragPointerMove, endDrag, cancelDrag, getWorkingValues } = useTimelineDrag(pxPerSec)

const scrollContainer = ref<HTMLElement | null>(null)

const dragTargetTrackIndex = ref<number | null>(null)

// ── Track reorder drag state ──
const reorderDragTrackId = ref<string | null>(null)
const reorderDragTargetIndex = ref<number | null>(null)

function onTrackUpdate(trackId: string, props: Record<string, unknown>) {
  emit('updateTrack', trackId, props)
}

function onReorderTrackStart(trackId: string, event: PointerEvent) {
  // Don't start reorder for synthetic tracks (no add-track operation)
  if (trackId.startsWith('track-synthetic-')) return
  reorderDragTrackId.value = trackId
  reorderDragTargetIndex.value = null
  ;(event.target as HTMLElement).setPointerCapture(event.pointerId)
}

function onReorderPointerMove(event: PointerEvent) {
  if (!reorderDragTrackId.value) return
  const container = scrollContainer.value
  if (!container) return

  // Find all track elements and compute target index from pointer Y
  const trackEls = container.querySelectorAll('[data-track-index]')
  let targetIdx: number | null = null
  for (const el of trackEls) {
    const rect = el.getBoundingClientRect()
    const midY = rect.top + rect.height / 2
    if (event.clientY < midY) {
      targetIdx = parseInt(el.getAttribute('data-track-index') ?? '0', 10)
      break
    }
  }
  if (targetIdx === null) {
    // Below all tracks — place at end
    const lastEl = trackEls[trackEls.length - 1]
    if (lastEl) {
      targetIdx = parseInt(lastEl.getAttribute('data-track-index') ?? '0', 10) + 1
    }
  }
  reorderDragTargetIndex.value = targetIdx
}

function onReorderPointerUp() {
  if (reorderDragTrackId.value && reorderDragTargetIndex.value !== null) {
    emit('reorderTrack', reorderDragTrackId.value, reorderDragTargetIndex.value)
  }
  reorderDragTrackId.value = null
  reorderDragTargetIndex.value = null
}

function onReorderPointerCancel() {
  reorderDragTrackId.value = null
  reorderDragTargetIndex.value = null
}

// Holds the final drag position after drag ends, until server data refreshes
const committedDrag = ref<{
  clipId: string
  startSeconds: number
  trackIndex: number
  sourceInSeconds: number
  durationSeconds: number
} | null>(null)

// Clear committed position once fresh data arrives from the server (tracks prop changes)
watch(() => props.tracks, () => {
  committedDrag.value = null
}, { deep: true })

// ── Zoom ──
const previousZoom = ref<number | null>(null)

function zoomIn() {
  pxPerSec.value = Math.min(MAX_ZOOM, pxPerSec.value * ZOOM_STEP)
}

function zoomOut() {
  pxPerSec.value = Math.max(MIN_ZOOM, pxPerSec.value / ZOOM_STEP)
}

function setZoom(v: number) {
  pxPerSec.value = Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, v))
}

function zoomToFit() {
  const container = scrollContainer.value
  if (!container) return
  const availWidth = container.clientWidth - 68
  if (availWidth <= 0) return
  const fitZoom = availWidth / Math.max(props.durationSeconds, 1)
  if (Math.abs(fitZoom - pxPerSec.value) < 0.5) {
    if (previousZoom.value !== null) {
      pxPerSec.value = previousZoom.value
      previousZoom.value = null
    }
    return
  }
  previousZoom.value = pxPerSec.value
  pxPerSec.value = Math.max(MIN_ZOOM, Math.min(MAX_ZOOM, fitZoom))
}

const timelineWidth = computed(() => {
  return Math.max(props.durationSeconds, 10) * pxPerSec.value + 200
})

// ── Keyboard shortcuts ──
function onKeyDown(e: KeyboardEvent) {
  if (e.target instanceof HTMLInputElement || e.target instanceof HTMLTextAreaElement) return
  if (e.key === '=' || e.key === '+') { e.preventDefault(); zoomIn() }
  else if (e.key === '-') { e.preventDefault(); zoomOut() }
  else if (e.key === '\\') { e.preventDefault(); zoomToFit() }
  else if ((e.key === 'v' || e.key === 'V') && !e.ctrlKey && !e.metaKey) { editorStore.setActiveTool('select') }
  else if ((e.key === 'c' || e.key === 'C') && !e.ctrlKey && !e.metaKey) { editorStore.setActiveTool('cut') }
  else if ((e.key === 's' || e.key === 'S') && !e.ctrlKey && !e.metaKey) { editorStore.toggleSnap() }
  else if ((e.key === 'm' || e.key === 'M') && !e.ctrlKey && !e.metaKey) { emit('addMarker', editorStore.playheadTime) }
  else if ((e.key === 'Delete' || e.key === 'Backspace') && editorStore.selectedClipIds.length > 0) {
    e.preventDefault()
    const ids = [...editorStore.selectedClipIds]
    editorStore.deselectAll()
    emit('removeClip', ids)
  }
}

onMounted(() => window.addEventListener('keydown', onKeyDown))
onUnmounted(() => window.removeEventListener('keydown', onKeyDown))

// ── Playhead ──
const isScrubbing = ref(false)
const rulerEl = ref<HTMLElement | null>(null)

// Snap line shown during ruler scrubbing (separate from clip-drag snap line)
const rulerSnapLine = ref<SnapLine | null>(null)

function updateCurrentTimeFromPointer(event: PointerEvent) {
  const el = rulerEl.value
  if (!el) return
  const rect = el.getBoundingClientRect()
  const rawTime = (event.clientX - rect.left) / pxPerSec.value
  const snappedTime = computeSnap(rawTime)
  editorStore.setPlayhead(snappedTime)

  // Show snap line when snapping actually moved the playhead
  if (Math.abs(snappedTime - rawTime) < 0.001) {
    rulerSnapLine.value = null
  } else {
    rulerSnapLine.value = { seconds: snappedTime, edge: 'left' }
  }
}

function handleRulerPointerDown(event: PointerEvent) {
  if (event.button !== 0) return
  const el = rulerEl.value
  if (!el) return
  el.setPointerCapture(event.pointerId)
  isScrubbing.value = true
  updateCurrentTimeFromPointer(event)
}

function onRulerPointerMove(event: PointerEvent) {
  if (!isScrubbing.value) return
  updateCurrentTimeFromPointer(event)
}

function onRulerPointerUp() {
  isScrubbing.value = false
  rulerSnapLine.value = null
}

function onRulerPointerCancel() {
  isScrubbing.value = false
  rulerSnapLine.value = null
}

// ── Scroll wheel (Ctrl+scroll zooms) ──
function onContainerWheel(event: WheelEvent) {
  if (event.ctrlKey || event.metaKey) {
    event.preventDefault()
    if (event.deltaY < 0) zoomIn()
    else zoomOut()
  }
}

// ── Snap-to-edges wiring ──
const clipEdgesList = computed(() => {
  const edges: ClipEdge[] = []
  for (const track of props.tracks) {
    for (const clip of track.clips) {
      edges.push({
        id: clip.patchOperationId,
        start: clip.startSeconds,
        end: clip.startSeconds + clip.durationSeconds,
      })
    }
  }
  return edges
})

watchEffect(() => {
  setClipEdges(clipEdgesList.value)
})

const trackList = computed(() => {
  const tracks = [...props.tracks]
  if (tracks.length === 0) {
    tracks.push({
      trackId: 'track-synthetic-0',
      index: 0,
      type: 'video',
      label: 'V1',
      muted: false,
      locked: false,
      solo: false,
      height: null,
      blendMode: 'normal',
      clips: [],
    })
  }
  return tracks
})

function findClip(clipId: string): TimelineClipData | null {
  for (const track of props.tracks) {
    for (const clip of track.clips) {
      if (clip.patchOperationId === clipId) return clip
    }
  }
  return null
}

function getWorking(clipId: string) {
  if (committedDrag.value?.clipId === clipId) {
    return {
      startSeconds: committedDrag.value.startSeconds,
      trackIndex: committedDrag.value.trackIndex,
      sourceInSeconds: committedDrag.value.sourceInSeconds,
      durationSeconds: committedDrag.value.durationSeconds,
    }
  }

  for (const track of props.tracks) {
    for (const clip of track.clips) {
      if (clip.patchOperationId === clipId) {
        return getWorkingValues(clipId, clip.startSeconds, clip.trackIndex, clip.sourceInSeconds, clip.durationSeconds)
      }
    }
  }
  return { startSeconds: 0, trackIndex: 0, sourceInSeconds: 0, durationSeconds: 1 }
}

// Consolidated pointer handlers (clip drag + track reorder)
function onPointerMove(event: PointerEvent) {
  clipDragPointerMove(event)  // update drag state with current position
  onTrackPointerMove(event)
  onReorderPointerMove(event)
}

function onPointerUp(event: PointerEvent) {
  onTrackPointerUp(event)
  onReorderPointerUp()
}

function onPointerCancel() {
  onTrackPointerCancel()
  onReorderPointerCancel()
}

// Clip drag pointer handlers
function onTrackPointerMove(event: PointerEvent) {
  if (dragState.value && dragState.value.type === 'move') {
    // Hit-test: find which track the pointer is actually over
    const elements = document.elementsFromPoint(event.clientX, event.clientY)
    let targetIndex: number | null = null
    for (const el of elements) {
      const trackEl = el.closest('[data-track-index]') as HTMLElement | null
      if (trackEl) {
        targetIndex = parseInt(trackEl.dataset.trackIndex ?? '', 10)
        break
      }
    }
    // Only show indicator if hovering a different track
    dragTargetTrackIndex.value =
      (targetIndex !== null && targetIndex !== dragState.value.startTrackIndex) ? targetIndex : null
  } else {
    dragTargetTrackIndex.value = null
  }
}

function onTrackPointerUp(_event: PointerEvent) {
  const result = endDrag()
  dragTargetTrackIndex.value = null
  if (!result) return

  committedDrag.value = {
    clipId: result.clipId,
    startSeconds: Math.round(result.newStartSeconds * 10) / 10,
    trackIndex: result.newTrackIndex,
    sourceInSeconds: Math.round(result.newSourceInSeconds * 10) / 10,
    durationSeconds: Math.round(result.newDurationSeconds * 10) / 10,
  }

  if (result.type === 'move') {
    emit('moveClip', committedDrag.value.clipId, committedDrag.value.startSeconds, committedDrag.value.trackIndex)
  } else if (result.type === 'trim-left' || result.type === 'trim-right') {
    emit('trimClip', committedDrag.value.clipId, committedDrag.value.startSeconds, committedDrag.value.sourceInSeconds, committedDrag.value.durationSeconds)
  }
}

function onTrackPointerCancel() {
  cancelDrag()
  dragTargetTrackIndex.value = null
}

function handleClipDragStart(clipId: string, event: PointerEvent) {
  const clip = findClip(clipId)
  if (!clip) return
  dragTargetTrackIndex.value = null
  startDrag('move', clipId, event, clip.startSeconds, clip.trackIndex, clip.sourceInSeconds, clip.durationSeconds, clip.maxDurationSeconds)
}

function handleTrimLeftStart(clipId: string, event: PointerEvent) {
  dragTargetTrackIndex.value = null
  const clip = findClip(clipId)
  if (!clip) return
  startDrag('trim-left', clipId, event, clip.startSeconds, clip.trackIndex, clip.sourceInSeconds, clip.durationSeconds, clip.maxDurationSeconds)
}

function handleTrimRightStart(clipId: string, event: PointerEvent) {
  dragTargetTrackIndex.value = null
  const clip = findClip(clipId)
  if (!clip) return
  startDrag('trim-right', clipId, event, clip.startSeconds, clip.trackIndex, clip.sourceInSeconds, clip.durationSeconds, clip.maxDurationSeconds)
}

function handleClipSelect(clipId: string, event?: PointerEvent) {
  editorStore.selectClip(clipId, event)
}

function handleClipRemove(clipId: string) {
  editorStore.deselectAll()
  emit('removeClip', [clipId])
}

function dismiss() {
  onboardingDismissed.value = true
  if (props.projectId) localStorage.setItem(`tl-onboarding-${props.projectId}`, '1')
}

watch(() => props.clipCount, (val) => {
  if (val > 0) dismiss()
})
function onImportMedia() {
  dismiss()
  emit('importMedia')
}
function onAskAi() {
  dismiss()
  emit('askAi')
}

function handleDropAsset(assetId: string, trackIndex: number, startSeconds: number) {
  dismiss()
  emit('addClip', assetId, trackIndex, startSeconds)
}

function handleTransitionSelect(transitionId: string) {
  editorStore.selectTransition(transitionId)
}

function handleAddTransition(fromOpId: string, toOpId: string, type: string, duration: number) {
  emit('addTransition', fromOpId, toOpId, type, duration)
}

function handleDeselect(event: MouseEvent) {
  const target = event.target as HTMLElement
  if (target.closest('[data-track-area]') && !target.closest('[data-clip]')) {
    editorStore.deselectAll()
  }
}

function formatTime(seconds: number): string {
  const total = Math.max(0, Math.round(seconds))
  const m = Math.floor(total / 60)
  const s = total % 60
  return `${m}:${s.toString().padStart(2, '0')}`
}

// Generate ruler ticks
const rulerTicks = computed(() => {
  const maxSeconds = Math.max(props.durationSeconds + 2, 10)
  const ticks: { sec: number; major: boolean }[] = []
  for (let s = 0; s <= maxSeconds; s++) {
    ticks.push({ sec: s, major: s % 5 === 0 })
  }
  return ticks
})

// ── Ruler transition indicators ──
interface RulerTransitionRegion {
  transitionId: string
  type: string
  startSec: number
  endSec: number
}
const rulerTransitionRegions = computed<RulerTransitionRegion[]>(() => {
  const regions: RulerTransitionRegion[] = []
  for (const trans of props.transitions) {
    // Find the from-clip to determine where the transition starts
    for (const track of props.tracks) {
      const fromClip = track.clips.find((c) => c.patchOperationId === trans.fromOpId)
      if (fromClip) {
        const fromEnd = fromClip.startSeconds + fromClip.durationSeconds
        regions.push({
          transitionId: trans.transitionId,
          type: trans.type,
          startSec: fromEnd - trans.duration,
          endSec: fromEnd,
        })
        break
      }
    }
  }
  return regions
})
</script>

<template>
  <div class="flex flex-col h-full overflow-hidden">
    <!-- Header -->
    <div class="flex items-center justify-between gap-4 shrink-0 px-1">
      <div>
        <p class="text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">Edit timeline</p>
        <p class="text-sm text-text-strong font-medium">
          {{ clipCount }} clips · {{ formatTime(durationSeconds) }}
        </p>
      </div>
      <div class="flex items-center gap-1">
        <!-- Tool: Select (V) / Blade (C) -->
        <div class="flex items-center rounded border border-surface-border overflow-hidden mr-1">
          <button
            class="px-1.5 py-0.5 text-[0.6rem] uppercase tracking-wider transition-colors"
            :class="editorStore.activeTool !== 'cut' ? 'bg-accent/20 text-accent' : 'text-text-muted hover:text-text-strong hover:bg-raise'"
            title="Select tool (V)"
            @click="editorStore.setActiveTool('select')"
          >▝ Select</button>
          <button
            class="px-1.5 py-0.5 text-[0.6rem] uppercase tracking-wider transition-colors border-l border-surface-border"
            :class="editorStore.activeTool === 'cut' ? 'bg-accent/20 text-accent' : 'text-text-muted hover:text-text-strong hover:bg-raise'"
            title="Blade tool — click a clip to split it (C)"
            @click="editorStore.setActiveTool('cut')"
          >✂ Blade</button>
        </div>
        <!-- Snap toggle (S) -->
        <button
          class="text-[0.6rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors mr-1"
          :class="editorStore.snapEnabled
            ? 'bg-accent/20 text-accent'
            : 'text-text-muted hover:text-text-strong hover:bg-raise'"
          title="Snap to clip edges & playhead (S)"
          @click="editorStore.toggleSnap()"
        >🧲 Snap</button>
        <button
          class="text-[0.6rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors text-text-muted hover:text-text-strong hover:bg-raise mr-1"
          title="Add marker at playhead (M)"
          @click="emit('addMarker', editorStore.playheadTime)"
        >🚩 Mark</button>
        <button
          class="text-[0.6rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors"
          :class="editorStore.canUndo
            ? 'text-text-strong hover:bg-raise-strong'
            : 'text-text-muted/30 cursor-not-allowed'"
          title="Undo (Ctrl+Z)"
          :disabled="!editorStore.canUndo"
          @click="emit('undo')"
        >↩ Undo</button>
        <button
          class="text-[0.6rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors"
          :class="editorStore.canRedo
            ? 'text-text-strong hover:bg-raise-strong'
            : 'text-text-muted/30 cursor-not-allowed'"
          title="Redo (Ctrl+Y / Ctrl+Shift+Z)"
          :disabled="!editorStore.canRedo"
          @click="emit('redo')"
        >↪ Redo</button>
        <div class="w-px h-4 bg-raise-strong mx-1" />
        <button
          class="text-[0.6rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors"
          :class="editorStore.rippleMode
            ? 'text-accent bg-accent/10 hover:bg-accent/15'
            : 'text-text-muted hover:text-text-strong hover:bg-raise-strong'"
          title="Toggle ripple editing mode"
          @click="editorStore.toggleRippleMode()"
        >⏎ Ripple</button>
      </div>
    </div>

    <div class="flex-1 min-h-0 flex flex-col mt-2">
      <!-- Ruler -->
      <div
        ref="rulerEl"
        class="flex ml-[4.25rem] h-6 shrink-0 relative overflow-hidden cursor-pointer"
        @pointerdown="handleRulerPointerDown"
        @pointermove="onRulerPointerMove"
        @pointerup="onRulerPointerUp"
        @pointercancel="onRulerPointerCancel"
      >
        <div
          v-for="tick in rulerTicks"
          :key="tick.sec"
          class="absolute top-0 h-full"
          :style="{ left: tick.sec * pxPerSec + 'px', width: pxPerSec + 'px' }"
        >
          <div class="flex flex-col items-start pl-1">
            <span class="text-[0.55rem] text-text-muted/60 leading-none">{{ tick.major ? formatTime(tick.sec) : '' }}</span>
            <div
              class="h-2"
              :class="tick.major ? 'w-px bg-raise-strong' : 'w-px bg-raise-strong'"
            />
          </div>
        </div>

        <!-- Transition indicators on ruler -->
        <div
          v-for="region in rulerTransitionRegions"
          :key="region.transitionId"
          class="absolute top-0 z-[2] pointer-events-none rounded-[1px]"
          :style="{
            left: region.startSec * pxPerSec + 'px',
            width: Math.max(2, (region.endSec - region.startSec) * pxPerSec) + 'px',
            height: '3px',
            background: 'linear-gradient(90deg, rgba(99,102,241,0.5), rgba(139,92,246,0.6))',
            boxShadow: '0 0 4px rgba(99,102,241,0.25)',
          }"
        />

        <!-- Chapter markers on ruler -->
        <div
          v-for="marker in markers"
          :key="marker.markerId"
          class="absolute top-0 bottom-0 z-[8] pointer-events-auto group cursor-pointer"
          :style="{ left: marker.time * pxPerSec + 'px' }"
          :title="marker.label"
          @click.stop="editorStore.setPlayhead(marker.time)"
        >
          <div
            class="w-px h-full opacity-50 group-hover:opacity-100 transition-opacity"
            :style="{ background: marker.color ?? '#a78bfa' }"
          />
          <div class="absolute top-0 left-0">
            <div
              class="w-2 h-2 rotate-45 origin-top-left translate-x-[-1px]"
              :style="{ background: marker.color ?? '#a78bfa', opacity: 0.8 }"
            />
          </div>
          <div
            v-if="marker.label"
            class="absolute top-3 left-1.5 hidden group-hover:block z-20 pointer-events-none
                   text-[9px] font-medium whitespace-nowrap px-1.5 py-0.5 rounded text-white shadow-lg"
            :style="{ background: marker.color ?? '#a78bfa' }"
          >
            {{ marker.label }}
          </div>
          <!-- Remove marker (hover) -->
          <button
            class="absolute top-0 left-1.5 hidden group-hover:flex items-center justify-center w-3 h-3 rounded-full bg-black/70 text-white text-[8px] leading-none z-30"
            title="Remove marker"
            @click.stop="emit('removeMarker', marker.markerId)"
          >×</button>
        </div>

        <!-- Playhead indicator on ruler -->
        <div
          v-if="editorStore.playheadTime >= 0"
          class="absolute top-0 bottom-0 z-10 pointer-events-none"
          :style="{ left: editorStore.playheadTime * pxPerSec + 'px' }"
        >
          <div class="w-2.5 h-2.5 bg-red-400 rotate-45 translate-x-[-3px] -translate-y-[3px]" />
          <div class="w-px bg-red-400/70 mx-auto" style="height: calc(100% - 6px)" />
        </div>
      </div>

      <!-- Tracks container -->
      <div
        ref="scrollContainer"
        class="flex-1 overflow-y-auto min-h-0 relative scrollbar-track-area"
        @pointermove="onPointerMove"
        @pointerup="onPointerUp"
        @pointercancel="onPointerCancel"
        @wheel="onContainerWheel"
        @click="handleDeselect"
      >
        <div v-if="trackList.length === 0" class="flex items-center justify-center h-full">
          <div class="text-center">
            <p class="text-sm text-text-muted">No tracks</p>
            <p class="text-xs text-text-muted mt-1">Drag media from the source panel to start editing.</p>
          </div>
        </div>

        <div v-if="trackList.length > 0" class="pr-4" data-track-area :style="{ minWidth: timelineWidth + 'px' }" @pointermove="onTrackPointerMove" @contextmenu="onClipContextMenu">

          <TimelineTrack
            v-for="track in trackList"
            :key="track.trackId"
            :trackId="track.trackId"
            :index="track.index"
            :label="track.label"
            :type="track.type"
            :muted="track.muted"
            :locked="track.locked"
            :solo="track.solo"
            :clips="track.clips"
            :transitions="props.transitions"
            :keyframesByClip="props.keyframesByClip"
            :pxPerSec="pxPerSec"
            :selectedClipIds="editorStore.selectedClipIds"
            :durationSeconds="durationSeconds"
            :dragClipId="dragState?.clipId ?? null"
            :isDragTarget="dragTargetTrackIndex === track.index"
            :currentTime="editorStore.playheadTime"
            :getWorkingValues="getWorking"
            @clipDragStart="handleClipDragStart"
            @clipTrimLeftStart="handleTrimLeftStart"
            @clipTrimRightStart="handleTrimRightStart"
            @clipSelect="handleClipSelect"
            @clipRemove="handleClipRemove"
            @clipSetFade="(clipId, fin, fout) => emit('setClipFade', clipId, fin, fout)"
            @clipBladeSplit="(clipId, s) => emit('bladeSplit', clipId, s)"
            @dropAsset="handleDropAsset"
            @transitionSelect="handleTransitionSelect"
            @addTransition="handleAddTransition"
            @updateTrack="onTrackUpdate"
            @reorderTrackStart="onReorderTrackStart"
            @openKeyframeEditor="(...args) => emit('openKeyframeEditor', ...args)"
            @openCurveEditor="(...args) => emit('openCurveEditor', ...args)"
          />

          <!-- Subtitle track row -->
          <SubtitleTrackRow
            v-if="subtitleStore.hasCues"
            :pxPerSec="pxPerSec"
            :durationSeconds="durationSeconds"
            :currentTime="editorStore.playheadTime"
          />

          <!-- Chapter marker vertical lines through track area -->
          <div
            v-for="marker in markers"
            :key="'ml-' + marker.markerId"
            class="absolute top-0 z-[3] pointer-events-none"
            :style="{
              left: TRACK_HEADER_OFFSET_PX + marker.time * pxPerSec + 'px',
              height: '100%',
              width: '1px',
              background: (marker.color ?? '#a78bfa') + '28',
            }"
          />

          <div
            v-if="snapLine || rulerSnapLine"
            class="absolute top-0 z-[15] pointer-events-none"
            :style="{ left: (TRACK_HEADER_OFFSET_PX + (snapLine?.seconds ?? rulerSnapLine?.seconds ?? 0) * pxPerSec) + 'px' }"
          >
            <div class="w-px bg-amber-400/80" style="height: 3000px" />
          </div>
        </div>

        <!-- Onboarding overlay (outside tracks div, centered in scrollContainer) -->
        <div v-if="trackList.length > 0 && clipCount === 0 && !onboardingDismissed" class="absolute inset-0 z-[5] flex items-center justify-center pointer-events-none">
          <div class="pointer-events-auto text-center max-w-xs px-6 py-5 rounded-xl border border-surface-border bg-surface-overlay/85 backdrop-blur-sm shadow-[var(--shadow-3)]">
            <p class="text-sm font-medium text-text-strong">Your timeline is empty</p>
            <p class="text-xs text-text-muted mt-1 mb-3">Add media and drag it onto a track — or let the AI build a first cut.</p>
            <div class="flex items-center justify-center gap-2">
              <button class="px-2.5 py-1.5 rounded-lg bg-accent/20 text-accent text-xs font-medium hover:bg-accent/30 transition-colors" @click="onImportMedia()">Import media</button>
              <button class="px-2.5 py-1.5 rounded-lg border border-surface-border text-text-soft text-xs font-medium hover:text-text-strong hover:bg-raise transition-colors" @click="onAskAi()">Ask AI to build it</button>
            </div>
          </div>
        </div>
      </div>
    </div>

      <!-- Debug: drag target + reorder indicators -->
      <div class="flex items-center gap-2 shrink-0 mt-0.5 px-1">
        <span class="text-[0.55rem] text-text-muted/40 font-mono">
          targetTrack: {{ dragTargetTrackIndex ?? '—' }}
          {{ dragState?.type ? `· ${dragState.type}` : '' }}
          deltaTracks: {{ dragState?.currentDeltaTracks ?? '—' }}
          {{ reorderDragTrackId ? `· reorder: → idx ${reorderDragTargetIndex ?? '—'}` : '' }}
        </span>
      </div>

      <!-- Zoom controls -->
      <div class="flex items-center gap-2 shrink-0 mt-1.5 px-1">
        <button
          class="text-[0.6rem] uppercase tracking-wider text-text-muted hover:text-text-strong transition-colors px-1.5 py-0.5 rounded hover:bg-raise"
          title="Zoom out (-)"
          @click="zoomOut"
        >−</button>

        <AppSlider
          :model-value="Math.round(pxPerSec)"
          :min="MIN_ZOOM"
          :max="MAX_ZOOM"
          :step="1"
          label="Zoom level"
          class="w-24"
          @update:model-value="setZoom"
        />

        <button
          class="text-[0.6rem] uppercase tracking-wider text-text-muted hover:text-text-strong transition-colors px-1.5 py-0.5 rounded hover:bg-raise"
          title="Zoom in (+)"
          @click="zoomIn"
        >+</button>

        <span class="text-[0.55rem] text-text-muted/60 w-12 text-right tabular-nums">{{ Math.round(pxPerSec) }}px/s</span>

        <button
          class="text-[0.6rem] uppercase tracking-wider text-text-muted hover:text-text-strong transition-colors px-1.5 py-0.5 rounded hover:bg-raise ml-auto"
          title="Fit to sequence (\)"
          @click="zoomToFit"
        >Fit</button>
      </div>
    </div>

    <!-- Clip context menu (right-click) -->
    <Teleport to="body">
      <div v-if="ctxMenu" class="fixed inset-0 z-[60]" @pointerdown="closeCtxMenu" @contextmenu.prevent="closeCtxMenu">
        <div
          class="absolute min-w-[180px] py-1 rounded-lg border border-surface-border bg-surface-overlay shadow-[var(--shadow-3)] text-sm"
          :style="{ left: ctxMenu.x + 'px', top: ctxMenu.y + 'px' }"
          @pointerdown.stop
          @contextmenu.prevent.stop
        >
          <button class="w-full flex items-center justify-between gap-4 px-3 py-1.5 text-text-soft hover:text-text-strong hover:bg-raise transition-colors" @click="ctxSplit">
            <span>Split at playhead</span><span class="text-text-muted text-[0.7rem]">S</span>
          </button>
          <div class="my-1 border-t border-surface-border/50" />
          <div class="px-3 pb-0.5 text-[0.6rem] uppercase tracking-wider text-text-muted">Speed</div>
          <div class="flex gap-1 px-2 pb-1">
            <button
              v-for="s in [0.5, 1, 1.5, 2]"
              :key="s"
              class="flex-1 px-1 py-1 rounded text-[0.7rem] tabular-nums text-text-soft hover:text-text-strong hover:bg-raise transition-colors"
              @click="ctxSetSpeed(s)"
            >{{ s }}×</button>
          </div>
          <div class="my-1 border-t border-surface-border/50" />
          <button class="w-full flex items-center justify-between gap-4 px-3 py-1.5 text-text-soft hover:text-text-strong hover:bg-raise transition-colors" @click="ctxAskAi">
            <span>Ask AI about this clip</span><span class="text-[0.7rem]">✨</span>
          </button>
          <div class="my-1 border-t border-surface-border/50" />
          <button class="w-full flex items-center justify-between gap-4 px-3 py-1.5 text-red-400 hover:bg-red-500/10 transition-colors" @click="ctxDelete">
            <span>Delete</span><span class="text-[0.7rem]">⌫</span>
          </button>
        </div>
      </div>
    </Teleport>
</template>
