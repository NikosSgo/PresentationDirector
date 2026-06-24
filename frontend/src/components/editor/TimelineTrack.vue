<script setup lang="ts">
import { ref, computed } from 'vue'
import TimelineClip from './TimelineClip.vue'
import type { TimelineClipData, TimelineTransitionData, TimelineTrackData } from '@/types/director-timeline'
import type { KeyframeData, AnimatedProperty, EasingType } from '@/types/director-keyframe'

const props = defineProps<{
  trackId: string
  index: number
  label: string
  type: 'video' | 'audio' | 'text'
  muted: boolean
  locked: boolean
  solo: boolean
  clips: TimelineClipData[]
  transitions: TimelineTransitionData[]
  keyframesByClip: Map<string, Map<AnimatedProperty, KeyframeData[]>>
  pxPerSec: number
  selectedClipIds: string[]
  durationSeconds: number
  dragClipId: string | null
  isDragTarget: boolean
  currentTime: number
  getWorkingValues: (clipId: string) => {
    startSeconds: number
    durationSeconds: number
    sourceInSeconds: number
    trackIndex: number
  }
}>()

const emit = defineEmits([
  'clipDragStart',
  'clipTrimLeftStart',
  'clipTrimRightStart',
  'clipSelect',
  'clipRemove',
  'clipSetFade',
  'clipBladeSplit',
  'dropAsset',
  'transitionSelect',
  'updateTrack',
  'reorderTrackStart',
  'openKeyframeEditor',
  'openCurveEditor',
  'addTransition',
  'updateTransition',
])

const TRANSITION_LABELS: Record<string, string> = {
  'cross-dissolve': 'Dissolve',
  'dip-to-black': 'Dip Black',
  'fade-to-raise-strong': 'Fade White',
  'slide-left': 'Slide ◄',
  'slide-right': 'Slide ►',
  'wipe-left': 'Wipe ◄',
  'wipe-right': 'Wipe ►',
}
const transitionLabel = (type: string) => TRANSITION_LABELS[type] ?? type

const trackAreaRef = ref<HTMLElement | null>(null)
const dropIndicator = ref<{ x: number } | null>(null)

// ── Transition drop zones ──
const hoveredBoundary = ref<string | null>(null)

const clipBoundaries = computed(() => {
  const sorted = [...props.clips].sort((a, b) => a.startSeconds - b.startSeconds)
  const existingPairs = new Set(
    props.transitions.map((t) => `${t.fromOpId}:${t.toOpId}`)
  )
  const zones: { fromOpId: string; toOpId: string; px: number }[] = []
  for (let i = 0; i < sorted.length - 1; i++) {
    const from = sorted[i]
    const to = sorted[i + 1]
    const boundaryTime = from.startSeconds + from.durationSeconds
    const gap = to.startSeconds - boundaryTime
    if (gap <= 0.5) {
      const key = `${from.patchOperationId}:${to.patchOperationId}`
      if (!existingPairs.has(key)) {
        zones.push({
          fromOpId: from.patchOperationId,
          toOpId: to.patchOperationId,
          px: boundaryTime * props.pxPerSec,
        })
      }
    }
  }
  return zones
})

function onTransitionDragOver(event: DragEvent) {
  if (!event.dataTransfer?.types.includes('application/director-transition')) return
  event.preventDefault()
  event.dataTransfer.dropEffect = 'copy'
}

function onTransitionDrop(event: DragEvent, fromOpId: string, toOpId: string) {
  event.preventDefault()
  hoveredBoundary.value = null
  const type = event.dataTransfer?.getData('application/director-transition')
  if (!type) return
  emit('addTransition', fromOpId, toOpId, type, DEFAULT_TRANSITION_DURATION)
}

// ── Click-to-add transition popover ──
const DEFAULT_TRANSITION_DURATION = 1.0
const TRANSITION_OPTIONS = Object.keys(TRANSITION_LABELS)
const addMenu = ref<{ fromOpId: string; toOpId: string; x: number; y: number } | null>(null)

const ADD_MENU_W = 176
const ADD_MENU_H = 250

function openAddMenu(event: MouseEvent, fromOpId: string, toOpId: string) {
  event.stopPropagation()
  // Clamp into the viewport so the menu never spills off the bottom/right edges.
  const x = Math.min(event.clientX, window.innerWidth - ADD_MENU_W - 8)
  const y = Math.min(event.clientY, window.innerHeight - ADD_MENU_H - 8)
  addMenu.value = { fromOpId, toOpId, x: Math.max(8, x), y: Math.max(8, y) }
}

function addTransitionFromMenu(type: string) {
  if (!addMenu.value) return
  emit('addTransition', addMenu.value.fromOpId, addMenu.value.toOpId, type, DEFAULT_TRANSITION_DURATION)
  addMenu.value = null
}

// Resolve transitions that belong to this track (both clips must be in this track)
const trackTransitions = computed(() => {
  const clipIds = new Set(props.clips.map((c) => c.patchOperationId))
  return props.transitions
    .filter((t) => clipIds.has(t.fromOpId) && clipIds.has(t.toOpId))
    .map((t) => {
      const fromClip = props.clips.find((c) => c.patchOperationId === t.fromOpId)!
      const toClip = props.clips.find((c) => c.patchOperationId === t.toOpId)!
      const cutSec = fromClip.startSeconds + fromClip.durationSeconds
      return { ...t, fromClip, toClip, cutSec }
    })
})

// ── Transition resize (drag region edges to change duration) ──
const resizing = ref<{ id: string; type: string; cutSec: number } | null>(null)
const resizePreview = ref<number | null>(null)

// Effective duration to render: live preview while dragging this transition, else stored value.
function displayDuration(tr: { transitionId: string; duration: number }): number {
  return resizing.value?.id === tr.transitionId && resizePreview.value != null
    ? resizePreview.value
    : tr.duration
}

function onTransitionResizeStart(event: PointerEvent, tr: { transitionId: string; type: string; cutSec: number }) {
  event.stopPropagation()
  event.preventDefault()
  resizing.value = { id: tr.transitionId, type: tr.type, cutSec: tr.cutSec }
  resizePreview.value = null
  window.addEventListener('pointermove', onTransitionResizeMove)
  window.addEventListener('pointerup', onTransitionResizeEnd, { once: true })
}

function onTransitionResizeMove(event: PointerEvent) {
  if (!resizing.value || !trackAreaRef.value) return
  const rect = trackAreaRef.value.getBoundingClientRect()
  const t = (event.clientX - rect.left) / props.pxPerSec
  const half = Math.abs(t - resizing.value.cutSec)
  resizePreview.value = Math.min(2.0, Math.max(0.1, Math.round(half * 2 * 10) / 10))
}

function onTransitionResizeEnd() {
  window.removeEventListener('pointermove', onTransitionResizeMove)
  if (resizing.value && resizePreview.value != null) {
    emit('updateTransition', resizing.value.id, resizing.value.type, resizePreview.value)
  }
  resizing.value = null
  resizePreview.value = null
}

function onDragOver(event: DragEvent) {
  event.preventDefault()
  if (!event.dataTransfer) return
  event.dataTransfer.dropEffect = 'copy'
  if (trackAreaRef.value) {
    const rect = trackAreaRef.value.getBoundingClientRect()
    const x = event.clientX - rect.left
    dropIndicator.value = { x }
  }
}

function onDragLeave() {
  dropIndicator.value = null
}

function onDrop(event: DragEvent) {
  dropIndicator.value = null
  event.preventDefault()
  const raw = event.dataTransfer?.getData('application/director-asset')
  if (!raw) return
  try {
    const asset = JSON.parse(raw)
    if (!asset.assetId) return
    let startSeconds = 0
    if (trackAreaRef.value) {
      const rect = trackAreaRef.value.getBoundingClientRect()
      startSeconds = Math.max(0, (event.clientX - rect.left) / props.pxPerSec)
    }
    emit('dropAsset', asset.assetId, props.index, Math.round(startSeconds * 10) / 10)
  } catch {
    // ignore invalid drag data
  }
}
</script>

<template>
  <div
    :data-track-index="index"
    class="flex gap-2 mb-2.5 last-of-type:mb-0 select-none"
  >
    <!-- Track header with controls -->
    <div
      class="w-14 shrink-0 min-h-[52px] rounded-lg border border-surface-border bg-raise
        flex flex-col items-stretch text-text-soft text-[9px] font-mono tracking-wider uppercase select-none transition-colors duration-150 overflow-hidden"
      :class="{
        'border-accent text-accent bg-accent/[0.25]': isDragTarget,
        'opacity-40': muted && !solo,
      }"
    >
      <!-- Drag handle + label row -->
      <div
        class="flex items-center gap-0.5 px-1 pt-1 cursor-grab active:cursor-grabbing hover:bg-raise"
        @pointerdown="emit('reorderTrackStart', trackId, $event)"
      >
        <span class="text-[7px] leading-none text-text-muted/40">⠿</span>
        <span class="text-[9px] font-bold leading-none truncate">{{ label }}</span>
      </div>

      <!-- Controls row -->
      <div class="flex items-center justify-center gap-0.5 px-0.5 pb-1">
        <!-- Solo -->
        <button
          class="w-4 h-3.5 flex items-center justify-center rounded-[2px] text-[7px] font-bold leading-none transition-colors"
          :class="solo
            ? 'text-yellow-400 bg-yellow-400/15'
            : 'text-text-muted/40 hover:text-text-soft hover:bg-raise'"
          title="Solo (solo this track)"
          @click.stop="emit('updateTrack', trackId, { solo: !solo })"
        >S</button>

        <!-- Mute -->
        <button
          class="w-4 h-3.5 flex items-center justify-center rounded-[2px] text-[7px] leading-none transition-colors"
          :class="muted
            ? 'text-red-400 bg-red-400/15'
            : 'text-text-muted/40 hover:text-text-soft hover:bg-raise'"
          :title="muted ? 'Unmute track' : 'Mute track'"
          @click.stop="emit('updateTrack', trackId, { muted: !muted })"
        >♪</button>

        <!-- Lock -->
        <button
          class="w-4 h-3.5 flex items-center justify-center rounded-[2px] text-[7px] leading-none transition-colors"
          :class="locked
            ? 'text-amber-400 bg-amber-400/15'
            : 'text-text-muted/40 hover:text-text-soft hover:bg-raise'"
          :title="locked ? 'Unlock track' : 'Lock track'"
          @click.stop="emit('updateTrack', trackId, { locked: !locked })"
        >🔒</button>
      </div>
    </div>

    <!-- Track clips area -->
    <div
      ref="trackAreaRef"
      class="flex-1 min-h-[52px] rounded-lg border border-surface-border relative overflow-hidden"
      :class="{
        'border-accent/30 bg-accent/[0.03]': dropIndicator !== null,
        'border-accent bg-accent/[0.12] ring-2 ring-accent shadow-[inset_0_0_30px_rgba(55,214,203,0.07)]': isDragTarget,
      }"
      :style="{
        background: 'linear-gradient(90deg, var(--t-track-grid) 1px, transparent 1px), var(--t-track-bg)',
        backgroundSize: pxPerSec + 'px 100%',
      }"
      @dragover="onDragOver"
      @dragleave="onDragLeave"
      @drop="onDrop"
    >
      <!-- Empty track hint -->
      <div v-if="clips.length === 0" class="absolute inset-0 flex items-center justify-center pointer-events-none">
        <span class="text-[0.6rem] text-text-muted/40">Drop media here</span>
      </div>

      <TimelineClip
        v-for="clip in clips"
        :key="clip.patchOperationId"
        :clip="clip"
        :pxPerSec="pxPerSec"
        :isSelected="selectedClipIds.includes(clip.patchOperationId)"
        :isDragging="dragClipId === clip.patchOperationId"
        :workingStartSeconds="getWorkingValues(clip.patchOperationId).startSeconds"
        :workingDurationSeconds="getWorkingValues(clip.patchOperationId).durationSeconds"
        :trackType="type"
        :keyframesByClip="props.keyframesByClip"
        @dragStart="emit('clipDragStart', clip.patchOperationId, $event)"
        @trimLeftStart="emit('clipTrimLeftStart', clip.patchOperationId, $event)"
        @trimRightStart="emit('clipTrimRightStart', clip.patchOperationId, $event)"
        @select="emit('clipSelect', clip.patchOperationId, $event)"
        @remove="emit('clipRemove', clip.patchOperationId)"
        @setClipFade="(fin, fout) => emit('clipSetFade', clip.patchOperationId, fin, fout)"
        @bladeSplit="(s) => emit('clipBladeSplit', clip.patchOperationId, s)"
        @openKeyframeEditor="(...args) => emit('openKeyframeEditor', ...args)"
            @openCurveEditor="(...args) => emit('openCurveEditor', ...args)"
      />

      <!-- Drop indicator (from SourcePanel) -->
      <div
        v-if="dropIndicator"
        class="absolute top-0 bottom-0 w-0.5 bg-accent z-20 pointer-events-none"
        :style="{ left: dropIndicator.x + 'px' }"
      />

      <!-- Cross-track drag target indicator -->
      <div
        v-if="isDragTarget"
        class="absolute inset-0 flex items-center justify-center pointer-events-none z-10"
      >
        <span class="text-xs font-bold tracking-wider uppercase text-accent drop-shadow-[0_0_8px_rgba(55,214,203,0.6)] bg-black/60 px-4 py-2 rounded-lg border-2 border-accent shadow-lg shadow-accent/20">↓ Drop here</span>
      </div>

      <!-- Transition as an overlap region straddling the cut (like Premiere/CapCut) -->
      <div
        v-for="tr in trackTransitions"
        :key="tr.transitionId"
        class="absolute z-[5] top-1 bottom-1 cursor-pointer group/tr select-none"
        :style="{
          left: (tr.cutSec - displayDuration(tr) / 2) * pxPerSec + 'px',
          width: Math.max(18, displayDuration(tr) * pxPerSec) + 'px',
        }"
        :title="`${transitionLabel(tr.type)} · ${displayDuration(tr).toFixed(1)}s (overlap, shortens edit by ${displayDuration(tr).toFixed(1)}s)`"
        @pointerdown.stop
        @click.stop="emit('transitionSelect', tr.transitionId)"
      >
        <!-- Region body -->
        <div
          class="w-full h-full rounded-[3px] flex items-center justify-center overflow-hidden border border-raise-strong group-hover/tr:brightness-125 transition-[filter]"
          :style="{
            background: 'repeating-linear-gradient(135deg, rgba(99,102,241,0.85) 0 6px, rgba(139,92,246,0.85) 6px 12px)',
            boxShadow: '0 0 6px rgba(99,102,241,0.3), inset 0 1px 0 rgba(255,255,255,0.12)',
          }"
        >
          <span class="px-1 text-[0.5rem] font-semibold text-white/95 leading-none tracking-wide whitespace-nowrap truncate">
            {{ transitionLabel(tr.type) }}
          </span>
        </div>
        <!-- Resize handles (drag to change duration) -->
        <div
          class="absolute left-0 top-0 bottom-0 w-1.5 cursor-col-resize opacity-0 group-hover/tr:opacity-100 bg-white/70 rounded-l-[3px]"
          @pointerdown="onTransitionResizeStart($event, tr)"
        />
        <div
          class="absolute right-0 top-0 bottom-0 w-1.5 cursor-col-resize opacity-0 group-hover/tr:opacity-100 bg-white/70 rounded-r-[3px]"
          @pointerdown="onTransitionResizeStart($event, tr)"
        />
      </div>

      <!-- Transition drop zones at clip boundaries — drag a transition here, or click + to pick -->
      <div
        v-for="zone in clipBoundaries"
        :key="`tz-${zone.fromOpId}-${zone.toOpId}`"
        class="absolute top-0 bottom-0 z-[3] cursor-copy transition-colors duration-150 group/zone flex items-center justify-center"
        :class="hoveredBoundary === `${zone.fromOpId}:${zone.toOpId}` ? 'bg-accent/20' : 'hover:bg-accent/10'"
        :style="{
          left: (zone.px - 9) + 'px',
          width: '18px',
        }"
        @dragover="onTransitionDragOver"
        @dragenter="hoveredBoundary = `${zone.fromOpId}:${zone.toOpId}`"
        @dragleave="hoveredBoundary = null"
        @drop="onTransitionDrop($event, zone.fromOpId, zone.toOpId)"
      >
        <button
          class="w-4 h-4 rounded-full bg-accent text-white text-[0.7rem] leading-none flex items-center justify-center opacity-0 group-hover/zone:opacity-100 hover:scale-110 shadow transition-all"
          title="Add transition"
          @pointerdown.stop
          @click="openAddMenu($event, zone.fromOpId, zone.toOpId)"
        >+</button>
      </div>

      <!-- Click-to-add transition picker — teleported to body so it escapes the
           track's overflow/transform/stacking contexts and renders above everything. -->
      <Teleport to="body">
        <template v-if="addMenu">
          <div class="fixed inset-0 z-[2000]" @pointerdown="addMenu = null" />
          <div
            class="fixed z-[2001] min-w-[130px] py-1 rounded-md border border-surface-border bg-surface-2 shadow-xl"
            :style="{ left: addMenu.x + 'px', top: addMenu.y + 'px' }"
            @pointerdown.stop
          >
            <p class="px-2.5 py-1 text-[0.5rem] uppercase tracking-wider text-text-muted/70">Add transition</p>
            <button
              v-for="opt in TRANSITION_OPTIONS"
              :key="opt"
              class="w-full text-left px-2.5 py-1.5 text-[0.7rem] text-text-soft hover:bg-accent/15 hover:text-text-strong transition-colors"
              @click="addTransitionFromMenu(opt)"
            >
              {{ transitionLabel(opt) }}
            </button>
          </div>
        </template>
      </Teleport>

      <!-- Playhead vertical line -->
      <div
        v-if="currentTime >= 0"
        class="absolute top-0 bottom-0 w-px bg-red-400/50 z-[5] pointer-events-none"
        :style="{ left: currentTime * pxPerSec + 'px' }"
      />
    </div>
  </div>
</template>
