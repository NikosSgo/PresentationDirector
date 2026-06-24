<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import type { TimelineClipData } from '@/types/director-timeline'
import type { KeyframeData, AnimatedProperty, EasingType } from '@/types/director-keyframe'
import { useWaveform } from '@/composables/useWaveform'
import { useFilmstrip } from '@/composables/useFilmstrip'
import { useEditorStore } from '@/stores/editor'

const props = defineProps<{
  clip: TimelineClipData
  pxPerSec: number
  isSelected: boolean
  isDragging: boolean
  workingStartSeconds: number
  workingDurationSeconds: number
  trackType?: 'video' | 'audio' | 'text'
  keyframesByClip?: Map<string, Map<AnimatedProperty, KeyframeData[]>>
}>()

const emit = defineEmits<{
  dragStart: [event: PointerEvent]
  trimLeftStart: [event: PointerEvent]
  trimRightStart: [event: PointerEvent]
  select: [event: PointerEvent]
  remove: []
  setClipFade: [fadeInSeconds: number, fadeOutSeconds: number]
  bladeSplit: [splitSeconds: number]
  keyframeClick: [keyframe: KeyframeData]
  openKeyframeEditor: [clipId: string, property: AnimatedProperty, timeSeconds: number, value: number, easing: EasingType]
  openCurveEditor: [clipId: string, property: AnimatedProperty]
}>()

const clipRef = ref<HTMLElement | null>(null)
const editorStore = useEditorStore()
const isCutTool = computed(() => editorStore.activeTool === 'cut')

const leftPx = computed(() => props.workingStartSeconds * props.pxPerSec)
const widthPx = computed(() => Math.max(props.workingDurationSeconds * props.pxPerSec, 24))

const isTrimmable = computed(() => props.workingDurationSeconds * props.pxPerSec >= 48)

function onPointerDown(event: PointerEvent) {
  if (event.button !== 0) return
  const target = event.target as HTMLElement
  if (target.closest('[data-trim-handle]')) return
  // Blade (cut) tool: clicking a clip splits it under the cursor instead of selecting.
  if (isCutTool.value) {
    event.stopPropagation()
    const rect = clipRef.value?.getBoundingClientRect()
    if (rect) {
      const splitSeconds = (event.clientX - rect.left) / props.pxPerSec
      if (splitSeconds > 0.05 && splitSeconds < props.workingDurationSeconds - 0.05) {
        emit('bladeSplit', splitSeconds)
      }
    }
    return
  }
  emit('select', event)
  emit('dragStart', event)
}

function onTrimLeftDown(event: PointerEvent) {
  if (event.button !== 0) return
  event.stopPropagation()
  emit('select', event)
  emit('trimLeftStart', event)
}

function onTrimRightDown(event: PointerEvent) {
  if (event.button !== 0) return
  event.stopPropagation()
  emit('select', event)
  emit('trimRightStart', event)
}

function onKeyDown(event: KeyboardEvent) {
  if ((event.key === 'Delete' || event.key === 'Backspace') && props.isSelected) {
    emit('remove')
  }
}

function formatTime(seconds: number): string {
  const total = Math.max(0, Math.round(seconds * 10) / 10)
  const m = Math.floor(total / 60)
  const s = (total % 60).toFixed(1)
  return `${m}:${s.padStart(4, '0')}`
}

// ── Waveform for audio clips ──
const isAudio = computed(() => props.trackType === 'audio')

const barCount = computed(() => {
  if (!isAudio.value) return 0
  const w = widthPx.value
  if (w < 30) return 0      // too narrow for bars
  if (w < 80) return Math.floor(w / 3)
  if (w > 400) return 200
  return Math.floor(w / 2)
})

const { peaks, loading } = useWaveform(
  isAudio.value ? props.clip.assetId : null,
  barCount.value || 128,
)

const waveformBars = computed(() => {
  if (peaks.value.length === 0 || barCount.value === 0) return []
  const count = barCount.value
  const data = peaks.value

  // Downsample loaded peaks to exact barCount if needed
  const bars: number[] = []
  if (data.length === count) {
    for (let i = 0; i < count; i++) {
      bars.push(data[i])
    }
  } else {
    const step = data.length / count
    for (let i = 0; i < count; i++) {
      const idx = Math.floor(i * step)
      bars.push(data[Math.min(idx, data.length - 1)])
    }
  }
  return bars
})

// ── Filmstrip for video clips ──
const isVideo = computed(() => props.trackType !== 'audio' && props.trackType !== 'text')
const { frames: filmstripFrames } = useFilmstrip(isVideo.value ? props.clip.assetId : null)

/** Sampled frames that fall inside this clip's (possibly trimmed/sped) source window,
 *  laid out as left/width tiles across the clip in timeline pixels. */
const filmstripTiles = computed(() => {
  if (!isVideo.value || widthPx.value < 40 || filmstripFrames.value.length === 0) return []
  const sourceIn = props.clip.sourceInSeconds
  const sourceLen = props.clip.durationSeconds * (props.clip.speed ?? 1)
  if (sourceLen <= 0) return []

  const inWindow = filmstripFrames.value
    .map(f => ({ url: f.url, frac: (f.t - sourceIn) / sourceLen }))
    .filter(f => f.frac >= -0.001 && f.frac <= 1.001)
    .map(f => ({ url: f.url, x: Math.max(0, Math.min(1, f.frac)) * widthPx.value }))
    .sort((a, b) => a.x - b.x)

  return inWindow.map((f, i) => {
    const left = i === 0 ? 0 : f.x
    const right = inWindow[i + 1]?.x ?? widthPx.value
    return { url: f.url, left, width: Math.max(1, right - left) }
  })
})

// ── Fade in/out handles ──
const localFadeIn = ref(props.clip.fadeInSeconds ?? 0)
const localFadeOut = ref(props.clip.fadeOutSeconds ?? 0)
watch(() => [props.clip.fadeInSeconds, props.clip.fadeOutSeconds] as const, ([i, o]) => {
  if (!fadeDrag.value) { localFadeIn.value = i ?? 0; localFadeOut.value = o ?? 0 }
})
const fadeInPx = computed(() => localFadeIn.value * props.pxPerSec)
const fadeOutPx = computed(() => localFadeOut.value * props.pxPerSec)
const showFadeHandles = computed(() => props.isSelected && widthPx.value >= 44 && props.trackType !== 'text')

const fadeDrag = ref<{ side: 'in' | 'out'; startClientX: number; startVal: number } | null>(null)
function onFadeDown(side: 'in' | 'out', e: PointerEvent) {
  if (e.button !== 0) return
  e.stopPropagation()
  e.preventDefault()
  ;(e.target as HTMLElement).setPointerCapture(e.pointerId)
  fadeDrag.value = { side, startClientX: e.clientX, startVal: side === 'in' ? localFadeIn.value : localFadeOut.value }
}
function onFadeMove(e: PointerEvent) {
  if (!fadeDrag.value) return
  const dxSec = (e.clientX - fadeDrag.value.startClientX) / props.pxPerSec
  const maxTotal = props.workingDurationSeconds
  if (fadeDrag.value.side === 'in') {
    localFadeIn.value = Math.max(0, Math.min(maxTotal - localFadeOut.value, fadeDrag.value.startVal + dxSec))
  } else {
    localFadeOut.value = Math.max(0, Math.min(maxTotal - localFadeIn.value, fadeDrag.value.startVal - dxSec))
  }
}
function onFadeUp() {
  if (!fadeDrag.value) return
  fadeDrag.value = null
  emit('setClipFade', Math.round(localFadeIn.value * 100) / 100, Math.round(localFadeOut.value * 100) / 100)
}

// ── Keyframe diamonds ──
const clipKeyframes = computed<KeyframeData[]>(() => {
  if (!props.keyframesByClip) return []
  const propMap = props.keyframesByClip.get(props.clip.patchOperationId)
  if (!propMap) return []
  const all: KeyframeData[] = []
  for (const [, kfs] of propMap) {
    all.push(...kfs)
  }
  return all.sort((a, b) => a.timeSeconds - b.timeSeconds)
})

const EASING_LABELS: Record<EasingType, string> = {
  linear: 'L', 'ease-in': 'E', 'ease-out': 'O', 'ease-in-out': 'IO', bezier: 'B',
}

function onKeyframeDiamondClick(kf: KeyframeData, event: MouseEvent) {
  event.stopPropagation()
  if (event.altKey) {
    emit('openCurveEditor', kf.clipId, kf.property)
  } else {
    emit('openKeyframeEditor', kf.clipId, kf.property, kf.timeSeconds, kf.value, kf.easing)
  }
}
</script>

<template>
  <div
    ref="clipRef"
    data-clip
    :data-clip-id="clip.patchOperationId"
    tabindex="0"
    class="absolute top-1.5 rounded-md select-none outline-none transition-shadow shadow-[var(--shadow-1)]"
    :class="{
      'ring-2 ring-accent ring-offset-1 ring-offset-[color:var(--t-track-bg)] z-10': isSelected,
      'opacity-80': isDragging,
      'hover:brightness-110': !isDragging,
      'cursor-pointer': !isCutTool,
      'cursor-[col-resize]': isCutTool,
    }"
    :style="{
      left: leftPx + 'px',
      width: widthPx + 'px',
      height: 'calc(100% - 12px)',
      border: isSelected ? '1px solid var(--t-clip-border-selected)' : '1px solid var(--t-clip-border)',
    }"
    @pointerdown="onPointerDown"
    @keydown="onKeyDown"
  >
    <!-- Inner content wrapper (clipped to border-radius) -->
    <div
      class="absolute inset-0 overflow-hidden rounded-md flex flex-col justify-center"
      :style="{
        background: isSelected
          ? 'var(--t-clip-bg-selected)'
          : 'linear-gradient(90deg, var(--t-clip-accent-bar) 0 3px, transparent 3px), var(--t-clip-bg)',
      }"
    >
      <!-- Left trim handle -->
      <div
        v-if="isTrimmable"
        data-trim-handle
        class="absolute left-0 top-0 bottom-0 w-[5px] cursor-col-resize hover:bg-accent/40 active:bg-accent/60 transition-colors rounded-l-md"
        @pointerdown="onTrimLeftDown"
      />

      <!-- Filmstrip (sampled video frames) behind the label -->
      <div v-if="filmstripTiles.length > 0" class="absolute inset-0 pointer-events-none opacity-70">
        <img
          v-for="(tile, i) in filmstripTiles"
          :key="i"
          :src="tile.url"
          class="absolute top-0 bottom-0 h-full object-cover"
          :style="{ left: tile.left + 'px', width: tile.width + 'px' }"
          draggable="false"
          alt=""
        />
        <!-- Scrim so the label stays readable over frames -->
        <div class="absolute inset-0 bg-gradient-to-t from-black/55 via-black/20 to-black/10" />
      </div>

      <!-- Waveform overlay for audio clips -->
      <svg
        v-if="isAudio && !loading && waveformBars.length > 0"
        class="absolute inset-0 w-full h-full pointer-events-none"
        :viewBox="`0 0 ${waveformBars.length} 100`"
        preserveAspectRatio="none"
        style="shape-rendering: crispEdges"
      >
        <rect
          v-for="(peak, i) in waveformBars"
          :key="i"
          :x="i"
          :y="50 - peak * 50"
          :width="1"
          :height="Math.max(peak * 100, 2)"
          fill="currentColor"
          class="text-accent/20 dark:text-accent/25"
        />
      </svg>

      <!-- Label area -->
      <div class="px-2.5 truncate pointer-events-none" :style="{ marginLeft: isTrimmable ? '2px' : '0' }">
        <span class="text-[0.65rem] text-text-strong font-medium leading-tight block truncate">{{ clip.assetName }}</span>
        <span class="text-[0.55rem] text-text-muted leading-tight block truncate">
          {{ formatTime(clip.sourceInSeconds) }} → {{ formatTime(clip.sourceInSeconds + clip.durationSeconds) }}
          · {{ clip.durationSeconds.toFixed(1) }}s
        </span>
      </div>

      <!-- Right trim handle -->
      <div
        v-if="isTrimmable"
        data-trim-handle
        class="absolute right-0 top-0 bottom-0 w-[5px] cursor-col-resize hover:bg-accent/40 active:bg-accent/60 transition-colors rounded-r-md"
        @pointerdown="onTrimRightDown"
      />

      <!-- Speed badge -->
      <div
        v-if="clip.speed !== undefined && clip.speed !== 1"
        class="absolute top-0.5 right-1.5 px-1 py-[1px] rounded-[3px] bg-yellow-400/15 border border-yellow-400/30 text-yellow-400 text-[0.45rem] font-bold leading-tight pointer-events-none tabular-nums"
      >
        {{ clip.speed.toFixed(2) }}x
      </div>

      <!-- Volume badge -->
      <div
        v-if="clip.volume !== undefined && clip.volume !== 1"
        class="absolute bottom-0.5 right-1.5 px-1 py-[1px] rounded-[3px] bg-blue-400/15 border border-blue-400/30 text-blue-400 text-[0.45rem] font-bold leading-tight pointer-events-none tabular-nums"
      >
        {{ (clip.volume * 100).toFixed(0) }}%
      </div>

      <!-- Fade in/out ramps + drag handles (when selected) -->
      <template v-if="showFadeHandles">
        <div
          v-if="fadeInPx > 1"
          class="absolute inset-y-0 left-0 pointer-events-none rounded-l-md"
          :style="{ width: fadeInPx + 'px', background: 'linear-gradient(to right, rgba(0,0,0,0.6), transparent)' }"
        />
        <div
          v-if="fadeOutPx > 1"
          class="absolute inset-y-0 right-0 pointer-events-none rounded-r-md"
          :style="{ width: fadeOutPx + 'px', background: 'linear-gradient(to left, rgba(0,0,0,0.6), transparent)' }"
        />
        <div
          class="absolute top-0.5 w-3 h-3 -translate-x-1/2 rounded-full bg-white/90 border border-black/40 cursor-ew-resize shadow z-20"
          :style="{ left: Math.max(2, fadeInPx) + 'px' }"
          title="Fade in"
          @pointerdown="onFadeDown('in', $event)"
          @pointermove="onFadeMove"
          @pointerup="onFadeUp"
        />
        <div
          class="absolute top-0.5 w-3 h-3 -translate-x-1/2 rounded-full bg-white/90 border border-black/40 cursor-ew-resize shadow z-20"
          :style="{ left: Math.min(widthPx - 2, widthPx - fadeOutPx) + 'px' }"
          title="Fade out"
          @pointerdown="onFadeDown('out', $event)"
          @pointermove="onFadeMove"
          @pointerup="onFadeUp"
        />
      </template>
    </div>

    <!-- Keyframe diamonds (outside overflow-hidden to allow tooltip overflow) -->
    <div
      v-if="clipKeyframes.length > 0"
      class="absolute inset-0 pointer-events-none"
    >
      <div
        v-for="kf in clipKeyframes"
        :key="kf.patchOperationId"
        class="absolute top-0.5 pointer-events-auto cursor-pointer group"
        :style="{ left: `calc(${(kf.timeSeconds / (workingDurationSeconds || 1)) * 100}% - 4px)` }"
        @click.stop="onKeyframeDiamondClick(kf, $event)"
      >
        <!-- Diamond shape (rotated square) -->
        <div
          class="w-2 h-2 rotate-45 rounded-[1px] transition-transform group-hover:scale-125"
          :style="{
            background: 'rgba(55,214,203,0.9)',
            border: '1px solid rgba(55,214,203,0.6)',
            boxShadow: '0 0 4px rgba(55,214,203,0.4)',
          }"
        />
        <!-- Easing label (shown on hover) -->
        <div
          class="absolute -top-3 left-1/2 -translate-x-1/2 opacity-0 group-hover:opacity-100 transition-opacity
            text-[5px] font-bold tracking-wider leading-none text-accent pointer-events-none whitespace-nowrap"
        >
          {{ EASING_LABELS[kf.easing] }}
        </div>
        <!-- Tooltip -->
        <div
          class="absolute -top-6 left-1/2 -translate-x-1/2 opacity-0 group-hover:opacity-100 transition-opacity
            px-1 py-0.5 rounded bg-black/90 border border-surface-border text-[0.45rem] text-text-soft
            pointer-events-none whitespace-nowrap z-20
            [transition-delay:400ms]"
        >
          {{ kf.value.toFixed(1) }} · {{ kf.easing }}
          <span class="text-text-muted/50">(alt+click for graph)</span>
        </div>
      </div>
    </div>
  </div>
</template>
