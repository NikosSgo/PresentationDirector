<template>
  <div
    class="fixed inset-0 z-50 flex items-start justify-center pt-[8vh]"
    @click.self="emit('close')"
    @keydown.escape="emit('close')"
  >
    <div
      ref="containerRef"
      class="relative w-[640px] max-w-[90vw] rounded-xl border border-surface-border bg-surface-overlay shadow-2xl overflow-hidden"
      @click.stop
    >
      <!-- Header -->
      <div class="flex items-center justify-between px-4 py-2 border-b border-surface-border">
        <div class="flex items-center gap-3">
          <h3 class="text-[0.6rem] font-bold tracking-wider uppercase text-text-strong">
            Curve Editor — {{ propertyLabel }}
          </h3>
          <span class="text-[0.5rem] text-text-muted/50 font-mono">{{ clipId.slice(0, 8) }}…</span>
        </div>
        <div class="flex items-center gap-2">
          <span class="text-[0.5rem] text-text-muted/50">Drag points to edit · Scroll to zoom</span>
          <button
            class="w-5 h-5 flex items-center justify-center rounded text-text-muted/50 hover:text-text-strong hover:bg-raise transition-colors"
            @click="emit('close')"
          >
            <svg class="w-3 h-3" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.5">
              <path d="M3 3l6 6M9 3l-6 6" />
            </svg>
          </button>
        </div>
      </div>

      <!-- Canvas -->
      <canvas
        ref="canvasRef"
        class="block w-full cursor-crosshair"
        :width="canvasWidth"
        :height="canvasHeight"
        @pointerdown="onPointerDown"
        @pointermove="onPointerMove"
        @pointerup="onPointerUp"
        @wheel.prevent="onWheel"
        @dblclick="onDoubleClick"
        @contextmenu.prevent="onContextMenu"
      />

      <!-- Bottom info bar -->
      <div class="flex items-center justify-between px-4 py-1.5 border-t border-surface-border bg-sink">
        <div class="flex items-center gap-3 text-[0.5rem] text-text-muted/60 font-mono">
          <span v-if="hoveredKf">Time: {{ hoveredKf.timeSeconds.toFixed(2) }}s · Value: {{ hoveredKf.value.toFixed(2) }}</span>
          <span v-else-if="pointerData">Canvas: {{ pointerData.x.toFixed(0) }}, {{ pointerData.y.toFixed(0) }}</span>
          <span v-else>Hover over keyframe for details</span>
        </div>
        <div class="flex items-center gap-2">
          <span class="text-[0.5rem] text-text-muted/40">{{ keyframes.length }} keyframes</span>
          <span class="text-[0.5rem] text-text-muted/40">·</span>
          <template v-if="singleSelectedIdx >= 0">
            <input
              type="number"
              class="w-14 h-5 px-1 rounded bg-sink border border-surface-border text-[0.55rem] text-text-strong font-mono text-right outline-none focus:border-accent/50 transition-colors [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
              :value="selectedKf?.value?.toFixed(2) ?? '0'"
              step="0.01"
              @change="onValueFieldChange(Number(($event.target as HTMLInputElement).value))"
            />
            <span class="text-[0.5rem] text-text-muted/40">·</span>
            <select
              class="bg-transparent text-[0.5rem] text-text-muted/40 outline-none cursor-pointer appearance-none"
              @change="selectEasingPreset(EASING_PRESETS[Number(($event.target as HTMLSelectElement).value)])"
            >
              <option
                v-for="(p, i) in EASING_PRESETS"
                :key="p.label"
                :value="i"
                :selected="matchPreset(p)"
                class="bg-surface-overlay text-text-strong"
              >
                {{ p.label }}
              </option>
            </select>
          </template>
          <template v-else-if="selectedIndices.size > 1">
            <span class="text-[0.5rem] text-text-muted/40">{{ selectedIndices.size }} selected</span>
          </template>
        </div>
      </div>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, computed, watch, onMounted, onUnmounted, nextTick } from 'vue'
import type { KeyframeData, AnimatedProperty, EasingType, BezierControlPoint } from '@/types/director-keyframe'
import {
  drawCurve,
  CANVAS_WIDTH, CANVAS_HEIGHT, PADDING, PLOT_W, PLOT_H, KF_RADIUS,
} from '@/components/editor/keyframe/drawCurve'

const props = defineProps<{
  clipId: string
  property: AnimatedProperty
  keyframes: KeyframeData[]
  valueRange?: { min: number; max: number }
  playheadTime?: number
}>()

const emit = defineEmits<{
  updateKeyframe: [kfId: string, timeSeconds: number, value: number, easing: EasingType, cp1?: BezierControlPoint, cp2?: BezierControlPoint]
  deleteKeyframe: [kfId: string]
  addKeyframe: [timeSeconds: number, value: number]
  close: []
}>()

// ── Layout (canvas-space constants colocated with the renderer) ──
const HIT_RADIUS = 10
const SNAP_THRESHOLD = 8 // canvas pixels

// ── Easing presets ──
interface EasingPreset {
  label: string
  easing: EasingType
  cp1?: BezierControlPoint
  cp2?: BezierControlPoint
}
const EASING_PRESETS: EasingPreset[] = [
  { label: 'Linear', easing: 'linear' },
  { label: 'Ease In', easing: 'ease-in' },
  { label: 'Ease Out', easing: 'ease-out' },
  { label: 'Ease In Out', easing: 'ease-in-out' },
  { label: 'Bounce', easing: 'bezier', cp1: { x: 0.68, y: -0.55 }, cp2: { x: 0.27, y: 1.55 } },
  { label: 'Elastic', easing: 'bezier', cp1: { x: 0.5, y: 1.2 }, cp2: { x: 0.5, y: -0.2 } },
  { label: 'Smooth', easing: 'bezier', cp1: { x: 0.25, y: 0.1 }, cp2: { x: 0.25, y: 1 } },
]

function selectEasingPreset(preset: EasingPreset) {
  if (singleSelectedIdx.value < 0) return
  const kf = props.keyframes[singleSelectedIdx.value]
  if (!kf) return
  emit('updateKeyframe', kf.patchOperationId, kf.timeSeconds, kf.value, preset.easing, preset.cp1, preset.cp2)
}

function matchPreset(preset: EasingPreset): boolean {
  if (singleSelectedIdx.value < 0) return preset === EASING_PRESETS[0]
  const kf = props.keyframes[singleSelectedIdx.value]
  if (!kf) return preset === EASING_PRESETS[0]
  if (kf.easing !== preset.easing) return false
  if (preset.easing === 'bezier') {
    if (!kf.controlPoint1 || !preset.cp1 || !kf.controlPoint2 || !preset.cp2) return false
    return Math.abs(kf.controlPoint1.x - preset.cp1.x) < 0.01
      && Math.abs(kf.controlPoint1.y - preset.cp1.y) < 0.01
      && Math.abs(kf.controlPoint2.x - preset.cp2.x) < 0.01
      && Math.abs(kf.controlPoint2.y - preset.cp2.y) < 0.01
  }
  return true
}

/** Called when user edits the value field in the bottom bar */
function onValueFieldChange(newValue: number) {
  if (singleSelectedIdx.value < 0) return
  const kf = props.keyframes[singleSelectedIdx.value]
  if (!kf) return
  emit('updateKeyframe', kf.patchOperationId, kf.timeSeconds, newValue, kf.easing, kf.controlPoint1, kf.controlPoint2)
}

const canvasWidth = CANVAS_WIDTH
const canvasHeight = CANVAS_HEIGHT

const containerRef = ref<HTMLElement | null>(null)
const canvasRef = ref<HTMLCanvasElement | null>(null)

// ── Property helpers ──
const propertyLabels: Record<AnimatedProperty, string> = {
  posX: 'Position X', posY: 'Position Y', scale: 'Scale',
  rotation: 'Rotation', opacity: 'Opacity', volume: 'Volume', speed: 'Speed',
  zoom: 'Zoom', panX: 'Pan X', panY: 'Pan Y',
}
const propertyLabel = computed(() => propertyLabels[props.property] ?? props.property)

const defaultRange = computed(() => {
  if (props.valueRange) return props.valueRange
  if (props.keyframes.length === 0) return { min: 0, max: 1 }
  let min = Infinity, max = -Infinity
  for (const kf of props.keyframes) {
    if (kf.value < min) min = kf.value
    if (kf.value > max) max = kf.value
  }
  const range = max - min || 1
  const pad = range * 0.2
  return { min: min - pad, max: max + pad }
})

const timeRange = computed(() => {
  if (props.keyframes.length === 0) return { min: 0, max: 1 }
  if (props.keyframes.length === 1) {
    const t = props.keyframes[0].timeSeconds
    return { min: t - 0.5, max: t + 0.5 }
  }
  return {
    min: props.keyframes[0].timeSeconds - 0.5,
    max: props.keyframes[props.keyframes.length - 1].timeSeconds + 0.5,
  }
})

// ── Coordinate transforms ──
function toCanvas(seconds: number, value: number): { x: number; y: number } {
  const r = timeRange.value
  const v = defaultRange.value
  return {
    x: PADDING.left + ((seconds - r.min) / (r.max - r.min)) * PLOT_W,
    y: PADDING.top + PLOT_H - ((value - v.min) / (v.max - v.min)) * PLOT_H,
  }
}

function toData(cx: number, cy: number): { seconds: number; value: number } {
  const r = timeRange.value
  const v = defaultRange.value
  return {
    seconds: r.min + ((cx - PADDING.left) / PLOT_W) * (r.max - r.min),
    value: v.max - ((cy - PADDING.top) / PLOT_H) * (v.max - v.min),
  }
}

function dist(a: { x: number; y: number }, b: { x: number; y: number }): number {
  return Math.sqrt((a.x - b.x) ** 2 + (a.y - b.y) ** 2)
}

// ── Snapping ──
const snapActive = ref<{ snapTime: boolean; snapValue: boolean } | null>(null)

const gridStepX = computed(() =>
  Math.max(0.5, Math.pow(10, Math.floor(Math.log10(timeRange.value.max - timeRange.value.min) - 0.5))),
)
const gridStepY = computed(() =>
  Math.max(0.1, Math.pow(10, Math.floor(Math.log10(defaultRange.value.max - defaultRange.value.min) - 0.5))),
)

function snapTime(seconds: number, canvasX: number, selfIdx: number): number {
  const r = timeRange.value
  // Snap to grid
  const gridSnap = Math.round(seconds / gridStepX.value) * gridStepX.value
  const gridCx = toCanvas(gridSnap, 0).x
  if (Math.abs(gridCx - canvasX) < SNAP_THRESHOLD) {
    return Math.max(r.min, Math.min(r.max, gridSnap))
  }
  // Snap to other keyframe times
  for (let i = 0; i < props.keyframes.length; i++) {
    if (i === selfIdx) continue
    const kfCx = toCanvas(props.keyframes[i].timeSeconds, 0).x
    if (Math.abs(kfCx - canvasX) < SNAP_THRESHOLD) {
      return props.keyframes[i].timeSeconds
    }
  }
  return seconds
}

function snapValue(value: number, canvasY: number, selfIdx: number): number {
  const v = defaultRange.value
  // Snap to grid
  const gridSnap = Math.round(value / gridStepY.value) * gridStepY.value
  const gridCy = toCanvas(0, gridSnap).y
  if (Math.abs(gridCy - canvasY) < SNAP_THRESHOLD) {
    return Math.max(v.min, Math.min(v.max, gridSnap))
  }
  // Snap to other keyframe values
  for (let i = 0; i < props.keyframes.length; i++) {
    if (i === selfIdx) continue
    const kfCy = toCanvas(0, props.keyframes[i].value).y
    if (Math.abs(kfCy - canvasY) < SNAP_THRESHOLD) {
      return props.keyframes[i].value
    }
  }
  return value
}

// ── Interaction state ──
const selectedIndices = ref<Set<number>>(new Set())
const hoveredKf = ref<KeyframeData | null>(null)
const pointerData = ref<{ x: number; y: number } | null>(null)

const singleSelectedIdx = computed(() =>
  selectedIndices.value.size === 1 ? [...selectedIndices.value][0] : -1,
)

const dragState = ref<{
  type: 'kf' | 'handle1' | 'handle2'
  idx: number // anchor index (the one pointer went down on)
  offsetX: number
  offsetY: number
  // for batch kf drag: snapshots of all selected keyframes
  snapshots?: Array<{ idx: number; startSeconds: number; startValue: number }>
  // for handle drag
  startCp1?: BezierControlPoint
  startCp2?: BezierControlPoint
} | null>(null)

const rectSelectStart = ref<{ x: number; y: number } | null>(null)
const currentPtr = ref<{ x: number; y: number } | null>(null)

// ── Clipboard for copy/paste keyframes ──
const clipboard = ref<{ keyframes: KeyframeData[]; originTime: number } | null>(null)

const selectedKf = computed(() =>
  singleSelectedIdx.value >= 0 && singleSelectedIdx.value < props.keyframes.length
    ? props.keyframes[singleSelectedIdx.value]
    : null,
)

// ── Rendering ──
function draw() {
  const canvas = canvasRef.value
  if (!canvas) return
  const ctx = canvas.getContext('2d')
  if (!ctx) return

  drawCurve(ctx, {
    keyframes: props.keyframes,
    playheadTime: props.playheadTime,
    timeRange: timeRange.value,
    valueRange: defaultRange.value,
    gridStepX: gridStepX.value,
    gridStepY: gridStepY.value,
    toCanvas,
    selectedIndices: selectedIndices.value,
    selectedKf: selectedKf.value,
    singleSelectedIdx: singleSelectedIdx.value,
    rectSelect: rectSelectStart.value && currentPtr.value
      ? { start: rectSelectStart.value, end: currentPtr.value }
      : null,
    snap: snapActive.value
      ? {
          snapTime: snapActive.value.snapTime,
          snapValue: snapActive.value.snapValue,
          dragKfIdx: dragState.value?.type === 'kf' ? dragState.value.idx : null,
        }
      : null,
  })
}

// ── Interaction ──
function hitTest(cx: number, cy: number): { type: 'kf' | 'handle1' | 'handle2'; idx: number } | null {
  // Check bezier handles first (only for selected keyframe with bezier easing)
  if (selectedKf.value && selectedKf.value.easing === 'bezier') {
    const idx = singleSelectedIdx.value
    const kf = selectedKf.value
    const pt = toCanvas(kf.timeSeconds, kf.value)
    const cp1 = kf.controlPoint1 ?? { x: 0.4, y: 0 }
    const cp2 = kf.controlPoint2 ?? { x: 0.2, y: 1 }

    const prevT = idx > 0 ? props.keyframes[idx - 1].timeSeconds : kf.timeSeconds - 1
    const nextT = idx < props.keyframes.length - 1 ? props.keyframes[idx + 1].timeSeconds : kf.timeSeconds + 1
    const segDur = nextT - prevT

    const h1Time = kf.timeSeconds - segDur * cp1.x * 0.5
    const h1Val = kf.value - segDur * (cp1.y - 0.5) * 0.5
    const h1 = toCanvas(h1Time, h1Val)

    if (dist({ x: cx, y: cy }, h1) < HIT_RADIUS) return { type: 'handle1', idx }

    const h2Time = kf.timeSeconds + segDur * cp2.x * 0.5
    const h2Val = kf.value + segDur * (cp2.y - 0.5) * 0.5
    const h2 = toCanvas(h2Time, h2Val)

    if (dist({ x: cx, y: cy }, h2) < HIT_RADIUS) return { type: 'handle2', idx }
  }

  // Check keyframe points (reverse order so topmost renders are hit first)
  for (let i = props.keyframes.length - 1; i >= 0; i--) {
    const kf = props.keyframes[i]
    const pt = toCanvas(kf.timeSeconds, kf.value)
    if (dist({ x: cx, y: cy }, pt) < HIT_RADIUS) return { type: 'kf', idx: i }
  }

  return null
}

function getCanvasPointer(event: PointerEvent): { x: number; y: number } {
  const rect = canvasRef.value!.getBoundingClientRect()
  const scaleX = CANVAS_WIDTH / rect.width
  const scaleY = CANVAS_HEIGHT / rect.height
  return {
    x: (event.clientX - rect.left) * scaleX,
    y: (event.clientY - rect.top) * scaleY,
  }
}

function onPointerDown(event: PointerEvent) {
  const ptr = getCanvasPointer(event)
  const hit = hitTest(ptr.x, ptr.y)

  if (hit) {
    if (hit.type === 'kf') {
      // Shift+click to toggle, otherwise set selection
      if (event.shiftKey) {
        const next = new Set(selectedIndices.value)
        if (next.has(hit.idx)) {
          next.delete(hit.idx)
        } else {
          next.add(hit.idx)
        }
        selectedIndices.value = next
      } else if (!selectedIndices.value.has(hit.idx)) {
        // Click on unselected keyframe → replace selection
        selectedIndices.value = new Set([hit.idx])
      }
      // else: clicking already-selected → keep selection (batch move)

      // Build snapshots for all selected keyframes
      const snapshots: Array<{ idx: number; startSeconds: number; startValue: number }> = []
      for (const si of selectedIndices.value) {
        const skf = props.keyframes[si]
        snapshots.push({ idx: si, startSeconds: skf.timeSeconds, startValue: skf.value })
      }

      dragState.value = {
        type: 'kf',
        idx: hit.idx,
        offsetX: ptr.x - toCanvas(props.keyframes[hit.idx].timeSeconds, props.keyframes[hit.idx].value).x,
        offsetY: ptr.y - toCanvas(props.keyframes[hit.idx].timeSeconds, props.keyframes[hit.idx].value).y,
        snapshots,
      }
    } else if (hit.type === 'handle1' || hit.type === 'handle2') {
      // Handle drag — only on single selection
      if (!selectedIndices.value.has(hit.idx)) {
        selectedIndices.value = new Set([hit.idx])
      }
      const kf = props.keyframes[hit.idx]
      dragState.value = {
        type: hit.type,
        idx: hit.idx,
        offsetX: 0,
        offsetY: 0,
        startCp1: kf.controlPoint1 ? { ...kf.controlPoint1 } : { x: 0.4, y: 0 },
        startCp2: kf.controlPoint2 ? { ...kf.controlPoint2 } : { x: 0.2, y: 1 },
      }
    }
    canvasRef.value?.setPointerCapture(event.pointerId)
  } else {
    // Click on empty space — clear selection and start rect select
    selectedIndices.value = new Set()
    rectSelectStart.value = { x: ptr.x, y: ptr.y }
    canvasRef.value?.setPointerCapture(event.pointerId)
  }
  draw()
}

function onPointerMove(event: PointerEvent) {
  const ptr = getCanvasPointer(event)
  currentPtr.value = ptr
  const ds = dragState.value

  if (ds) {
    if (ds.type === 'kf' && ds.snapshots) {
      // Batch keyframe drag
      const anchorSnapshot = ds.snapshots.find(s => s.idx === ds.idx)!
      const anchorKf = props.keyframes[ds.idx]
      const anchorData = toData(ptr.x - ds.offsetX, ptr.y - ds.offsetY)
      // Constrain anchor time
      const kfs = props.keyframes
      const minT = ds.idx > 0 ? kfs[ds.idx - 1].timeSeconds + 0.01 : -Infinity
      const maxT = ds.idx < kfs.length - 1 ? kfs[ds.idx + 1].timeSeconds - 0.01 : Infinity
      const anchorTime = Math.max(minT, Math.min(maxT, anchorData.seconds))
      // Apply snapping to anchor
      const snapCx = toCanvas(anchorTime, 0).x
      const snapCy = toCanvas(0, anchorData.value).y
      const snappedTime = snapTime(anchorTime, snapCx, ds.idx)
      const snappedVal = snapValue(anchorData.value, snapCy, ds.idx)
      const newAnchorTime = Math.max(minT, Math.min(maxT, snappedTime))
      const newAnchorVal = snappedVal

      // Track snap state
      const newSnapActive = {
        snapTime: Math.abs(newAnchorTime - anchorData.seconds) > 0.0001,
        snapValue: Math.abs(newAnchorVal - anchorData.value) > 0.0001,
      }
      snapActive.value = newSnapActive.snapTime || newSnapActive.snapValue ? newSnapActive : null

      // Compute delta from anchor start
      const deltaTime = newAnchorTime - anchorSnapshot.startSeconds
      const deltaVal = newAnchorVal - anchorSnapshot.startValue

      // Apply delta to all snapshots
      for (const snap of ds.snapshots) {
        const skf = props.keyframes[snap.idx]
        let newTime = snap.startSeconds + deltaTime
        let newVal = snap.startValue + deltaVal
        // Constrain each between its own neighbors
        const saMinT = snap.idx > 0 ? kfs[snap.idx - 1].timeSeconds + 0.01 : -Infinity
        const saMaxT = snap.idx < kfs.length - 1 ? kfs[snap.idx + 1].timeSeconds - 0.01 : Infinity
        newTime = Math.max(saMinT, Math.min(saMaxT, newTime))
        emit('updateKeyframe', skf.patchOperationId, newTime, newVal, skf.easing, skf.controlPoint1, skf.controlPoint2)
      }
    } else if (ds.type === 'kf' && !ds.snapshots) {
      // Single keyframe drag (legacy fallback — keep for safety)
      const idx = ds.idx
      const kfs = props.keyframes
      const data = toData(ptr.x - ds.offsetX, ptr.y - ds.offsetY)
      const minT = idx > 0 ? kfs[idx - 1].timeSeconds + 0.01 : -Infinity
      const maxT = idx < kfs.length - 1 ? kfs[idx + 1].timeSeconds - 0.01 : Infinity
      const clampedTime = Math.max(minT, Math.min(maxT, data.seconds))
      const clampedVal = data.value
      const snapCx = toCanvas(clampedTime, 0).x
      const snapCy = toCanvas(0, clampedVal).y
      const snappedTime = snapTime(clampedTime, snapCx, idx)
      const snappedVal = snapValue(clampedVal, snapCy, idx)
      const newTime = Math.max(minT, Math.min(maxT, snappedTime))
      const newVal = snappedVal
      const newSnapActive = {
        snapTime: Math.abs(newTime - clampedTime) > 0.0001,
        snapValue: Math.abs(newVal - clampedVal) > 0.0001,
      }
      snapActive.value = newSnapActive.snapTime || newSnapActive.snapValue ? newSnapActive : null
      const kf = kfs[ds.idx]
      emit('updateKeyframe', kf.patchOperationId, newTime, newVal, kf.easing, kf.controlPoint1, kf.controlPoint2)
    } else if (ds.type === 'handle1' || ds.type === 'handle2') {
      const kf = props.keyframes[ds.idx]
      const pt = toCanvas(kf.timeSeconds, kf.value)
      const dx = (ptr.x - pt.x) / PLOT_W
      const dy = -(ptr.y - pt.y) / PLOT_H

      // Shift+drag: constrain to horizontal or vertical axis
      const constrainedDx = event.shiftKey ? (Math.abs(dy) > Math.abs(dx) ? 0 : dx) : dx
      const constrainedDy = event.shiftKey ? (Math.abs(dx) > Math.abs(dy) ? 0 : dy) : dy

      let cp1 = ds.startCp1 ?? { x: 0.4, y: 0 }
      let cp2 = ds.startCp2 ?? { x: 0.2, y: 1 }

      if (ds.type === 'handle1') {
        cp1 = { ...cp1, x: Math.max(0, Math.min(1, 0.5 + constrainedDx)), y: 0.5 + constrainedDy }
      } else {
        cp2 = { ...cp2, x: Math.max(0, Math.min(1, 0.5 + constrainedDx)), y: 0.5 + constrainedDy }
      }

      emit('updateKeyframe', kf.patchOperationId, kf.timeSeconds, kf.value, kf.easing, cp1, cp2)
    }
  } else if (rectSelectStart.value) {
    // Draw selection rectangle (delegated to draw)
    draw()
  } else {
    const hit = hitTest(ptr.x, ptr.y)
    hoveredKf.value = hit?.type === 'kf' ? props.keyframes[hit.idx] : null
    draw()
  }
}

function onPointerUp(event: PointerEvent) {
  const ptr = getCanvasPointer(event)

  // Complete rect selection
  if (rectSelectStart.value) {
    const rStart = rectSelectStart.value
    const xMin = Math.min(rStart.x, ptr.x)
    const xMax = Math.max(rStart.x, ptr.x)
    const yMin = Math.min(rStart.y, ptr.y)
    const yMax = Math.max(rStart.y, ptr.y)

    const selected = new Set<number>()
    for (let i = 0; i < props.keyframes.length; i++) {
      const kf = props.keyframes[i]
      const pt = toCanvas(kf.timeSeconds, kf.value)
      if (pt.x >= xMin && pt.x <= xMax && pt.y >= yMin && pt.y <= yMax) {
        selected.add(i)
      }
    }
    selectedIndices.value = selected
    rectSelectStart.value = null
  }

  dragState.value = null
  snapActive.value = null
  draw()
}

function onWheel(event: WheelEvent) {
  // Zoom Y axis by adjusting value range
  // Not implemented in this version — scroll to zoom is deferred
}

function onDoubleClick(event: MouseEvent) {
  const ptr = getCanvasPointer(event as unknown as PointerEvent)
  // Ignore if outside plot area
  if (ptr.x < PADDING.left || ptr.x > PADDING.left + PLOT_W) return
  if (ptr.y < PADDING.top || ptr.y > PADDING.top + PLOT_H) return
  // Ignore if too close to existing keyframe (KF_RADIUS*2 in canvas space)
  for (const kf of props.keyframes) {
    const pt = toCanvas(kf.timeSeconds, kf.value)
    if (dist(ptr, pt) < KF_RADIUS * 2) return
  }
  const data = toData(ptr.x, ptr.y)
  emit('addKeyframe', data.seconds, data.value)
}

function onContextMenu(event: MouseEvent) {
  const ptr = getCanvasPointer(event as unknown as PointerEvent)
  const hit = hitTest(ptr.x, ptr.y)
  if (hit?.type === 'kf') {
    // Delete all selected if the hit is among them, else just this one
    if (selectedIndices.value.has(hit.idx)) {
      for (const si of selectedIndices.value) {
        emit('deleteKeyframe', props.keyframes[si].patchOperationId)
      }
      selectedIndices.value = new Set()
    } else {
      emit('deleteKeyframe', props.keyframes[hit.idx].patchOperationId)
    }
  }
}

// ── Lifecycle ──
let redrawTimer: ReturnType<typeof setTimeout> | null = null
function scheduleRedraw() {
  if (redrawTimer) clearTimeout(redrawTimer)
  redrawTimer = setTimeout(() => { draw(); redrawTimer = null }, 16)
}

watch(() => props.keyframes, scheduleRedraw, { deep: true })
watch(() => props.playheadTime, scheduleRedraw)
onMounted(async () => {
  await nextTick()
  draw()
  window.addEventListener('keydown', onKeyDown)
})
onUnmounted(() => {
  window.removeEventListener('keydown', onKeyDown)
  if (redrawTimer) clearTimeout(redrawTimer)
})

function onKeyDown(event: KeyboardEvent) {
  if (event.key === 'Escape') {
    emit('close')
    return
  }

  const ctrlOrMeta = event.ctrlKey || event.metaKey

  // Copy selected keyframes (Ctrl+C)
  if (ctrlOrMeta && event.key === 'c') {
    const selected = Array.from(selectedIndices.value).map(i => props.keyframes[i]).filter(Boolean)
    if (selected.length > 0) {
      const originTime = Math.min(...selected.map(k => k.timeSeconds))
      clipboard.value = { keyframes: selected, originTime }
    }
    return
  }

  // Paste keyframes (Ctrl+V)
  if (ctrlOrMeta && event.key === 'v') {
    if (!clipboard.value || props.keyframes.length === 0) return
    const originTime = clipboard.value.originTime
    // Paste at the same relative time as first selected keyframe, or at playhead
    for (const kf of clipboard.value.keyframes) {
      const offset = kf.timeSeconds - originTime
      const newTime = offset // paste at t=0 relative to origin (can refine with playhead)
      // Snuggle the pasted keyframe near the middle of the visible range
      emit('addKeyframe', newTime, kf.value)
    }
    return
  }

  if (event.key === 'Delete' || event.key === 'Backspace') {
    if (selectedIndices.value.size > 0) {
      for (const si of selectedIndices.value) {
        const kf = props.keyframes[si]
        if (kf) emit('deleteKeyframe', kf.patchOperationId)
      }
      selectedIndices.value = new Set()
    }
    return
  }
}
</script>
