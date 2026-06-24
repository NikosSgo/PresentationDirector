<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useEditorStore } from '@/stores/editor'
import { useTimelineStore } from '@/stores/timeline'
import { useClipTransform } from '@/composables/useClipTransform'
import { useKeyframes } from '@/composables/useKeyframes'
import { OP } from '@/constants/operation-types'
import InspectorSection from '@/components/editor/InspectorSection.vue'
import type { AnimatedProperty, EasingType } from '@/types/director-keyframe'

const editorStore = useEditorStore()
const timelineStore = useTimelineStore()
const { getTransform, setTransform, resetTransform, syncFromClip } = useClipTransform()
const { keyframesByClip, getAnimatedVolume, getAnimatedSpeed, evaluate } = useKeyframes()

const emit = defineEmits<{
  setClipTransform: [clipId: string, transform: {
    posX: number; posY: number; scale: number; rotation: number; opacity: number
  }]
  setClipSpeed: [clipId: string, speed: number]
  setClipVolume: [clipId: string, volume: number]
  splitClip: [clipId: string, splitTime: number]
  mergeClips: [clipIds: string[]]
  addTransition: [fromOpId: string, toOpId: string, type: string, duration: number]
  updateTransition: [transitionId: string, type: string, duration: number]
  removeTransition: [transitionId: string]
  addKeyframe: [clipId: string, property: AnimatedProperty, timeSeconds: number, value: number]
  removeKeyframe: [clipId: string, property: AnimatedProperty]
  openKeyframeEditor: [clipId: string, property: AnimatedProperty, timeSeconds: number, value: number, easing: EasingType]
  openCurveEditor: [clipId: string, property: AnimatedProperty]
  applyAnimationPreset: [clipId: string, keyframes: { property: AnimatedProperty; time: number; value: number; easing: EasingType }[]]
  addSpotlight: [clipId: string, params: {
    x: number; y: number; w: number; h: number; feather: number; intensity: number
    startSeconds: number | null; durationSeconds: number | null
  }]
  setClipMotionBlur: [clipId: string, amount: number]
}>()

const TRANSITION_TYPES = [
  { value: 'cross-dissolve', label: 'Cross Dissolve' },
  { value: 'dip-to-black', label: 'Dip to Black' },
  { value: 'fade-to-raise-strong', label: 'Fade to White' },
  { value: 'slide-left', label: 'Slide Left' },
  { value: 'slide-right', label: 'Slide Right' },
  { value: 'wipe-left', label: 'Wipe Left' },
  { value: 'wipe-right', label: 'Wipe Right' },
]

const selectedClipIds = computed(() => editorStore.selectedClipIds)

const selectedClipId = computed(() =>
  selectedClipIds.value.length === 1 ? selectedClipIds.value[0] : null
)

const selectedClip = computed(() => {
  const id = selectedClipId.value
  if (!id) return null
  return timelineStore.clips.find((c) => c.patchOperationId === id) ?? null
})

// ── Focus-blur spotlight (A.2): blur everything outside a feathered region ──
const spot = ref({ x: 0.3, y: 0.3, w: 0.4, h: 0.4, feather: 0.1, intensity: 0.7, limitToWindow: false })
function addSpotlight() {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return
  let startSeconds: number | null = null
  let durationSeconds: number | null = null
  if (spot.value.limitToWindow) {
    // Clip-local window: a 3s span starting at the playhead (clamped to the clip).
    const local = Math.max(0, editorStore.playheadTime - clip.startSeconds)
    startSeconds = Math.min(local, Math.max(0, clip.durationSeconds - 0.5))
    durationSeconds = Math.min(3, clip.durationSeconds - startSeconds)
  }
  emit('addSpotlight', id, {
    x: spot.value.x, y: spot.value.y, w: spot.value.w, h: spot.value.h,
    feather: spot.value.feather, intensity: spot.value.intensity,
    startSeconds, durationSeconds,
  })
}

// ── Motion blur: frame-averaging smear for fast camera/clip movement ──
const motionBlur = ref(0)
watch(selectedClipId, (id) => {
  const clip = id ? timelineStore.clips.find((c) => c.patchOperationId === id) : null
  motionBlur.value = clip?.motionBlur ?? 0
}, { immediate: true })
function applyMotionBlur() {
  const id = selectedClipId.value
  if (!id) return
  emit('setClipMotionBlur', id, motionBlur.value)
}

const canSplit = computed(() => {
  const clip = selectedClip.value
  if (!clip) return false
  const splitTime = editorStore.playheadTime - clip.startSeconds
  return splitTime > 0 && splitTime < clip.durationSeconds
})

function onSplit() {
  const clip = selectedClip.value
  if (!clip || !canSplit.value) return
  const splitTime = editorStore.playheadTime - clip.startSeconds
  emit('splitClip', clip.patchOperationId, splitTime)
}

const transform = computed(() => {
  const id = selectedClipId.value
  return id ? getTransform(id) : null
})

/** Non-null alias for template use, guarded by v-else-if="transform" */
const tf = computed(() => transform.value!)

// Sync local transform from timeline store when clip selection changes
watch(selectedClipId, (id) => {
  if (!id) return
  const clip = timelineStore.clips.find((c) => c.patchOperationId === id)
  if (clip?.transform) {
    syncFromClip(id, clip.transform)
  }
})

function set<K extends keyof ReturnType<typeof getTransform>>(key: K, value: number) {
  if (!selectedClipId.value) return
  setTransform(selectedClipId.value, { [key]: value })
}

function applyTransform() {
  if (!selectedClipId.value || !transform.value) return
  const t = transform.value
  emit('setClipTransform', selectedClipId.value, {
    posX: t.posX, posY: t.posY, scale: t.scale, rotation: t.rotation, opacity: t.opacity,
  })
}

// ── Keyframe helpers ──

const ANIMATABLE_TRANSFORM_PROPS: AnimatedProperty[] = ['posX', 'posY', 'scale', 'rotation', 'opacity']

function hasKeyframeAtPlayhead(property: AnimatedProperty): boolean {
  const id = selectedClipId.value
  if (!id) return false
  const clip = selectedClip.value
  if (!clip) return false
  const clipKfs = keyframesByClip.value.get(id)?.get(property)
  if (!clipKfs || clipKfs.length === 0) return false
  const clipLocalTime = editorStore.playheadTime - clip.startSeconds
  return clipKfs.some((kf) => Math.abs(kf.timeSeconds - clipLocalTime) < 0.05)
}

function keyframeCount(property: AnimatedProperty): number {
  const id = selectedClipId.value
  if (!id) return 0
  return keyframesByClip.value.get(id)?.get(property)?.length ?? 0
}

function toggleKeyframe(property: AnimatedProperty) {
  const id = selectedClipId.value
  if (!id) return
  const clip = selectedClip.value
  if (!clip) return
  const clipLocalTime = editorStore.playheadTime - clip.startSeconds

  if (hasKeyframeAtPlayhead(property)) {
    emit('removeKeyframe', id, property)
  } else {
    let value = 0
    if (property === 'speed') {
      value = animatedSpeed.value
    } else if (property === 'volume') {
      value = animatedVolume.value
    } else if (property === 'zoom') {
      value = animatedZoom.value
    } else if (property === 'panX') {
      value = animatedPanX.value
    } else if (property === 'panY') {
      value = animatedPanY.value
    } else if (transform.value) {
      value = transform.value[property as keyof typeof transform.value]
    }
    emit('addKeyframe', id, property, Math.max(0, clipLocalTime), value)
  }
}

const animatedVolume = computed(() => {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return clip?.volume ?? 1
  const clipLocalTime = editorStore.playheadTime - clip.startSeconds
  const animated = getAnimatedVolume(id, clipLocalTime)
  return animated ?? clip.volume ?? 1
})

function onVolumeInput(value: number) {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return
  const clipLocalTime = editorStore.playheadTime - clip.startSeconds

  if (hasKeyframeAtPlayhead('volume')) {
    // Update keyframe at playhead: remove old, add new
    emit('removeKeyframe', id, 'volume')
    emit('addKeyframe', id, 'volume', Math.max(0, clipLocalTime), value)
  } else {
    // Create keyframe
    emit('addKeyframe', id, 'volume', Math.max(0, clipLocalTime), value)
  }
}

const animatedSpeed = computed(() => {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return clip?.speed ?? 1
  const clipLocalTime = editorStore.playheadTime - clip.startSeconds
  const animated = getAnimatedSpeed(id, clipLocalTime)
  return animated ?? clip.speed ?? 1
})

function onSpeedInput(value: number) {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return
  const clipLocalTime = editorStore.playheadTime - clip.startSeconds

  if (hasKeyframeAtPlayhead('speed')) {
    emit('removeKeyframe', id, 'speed')
    emit('addKeyframe', id, 'speed', Math.max(0, clipLocalTime), value)
  } else {
    emit('addKeyframe', id, 'speed', Math.max(0, clipLocalTime), value)
  }
}

// ── Zoom & Pan ──

const animatedZoom = computed(() => {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return 1.0
  const t = editorStore.playheadTime - clip.startSeconds
  return evaluate(id, 'zoom', t) ?? 1.0
})

const animatedPanX = computed(() => {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return 0.5
  const t = editorStore.playheadTime - clip.startSeconds
  return evaluate(id, 'panX', t) ?? 0.5
})

const animatedPanY = computed(() => {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return 0.5
  const t = editorStore.playheadTime - clip.startSeconds
  return evaluate(id, 'panY', t) ?? 0.5
})

function onZoomPanInput(property: 'zoom' | 'panX' | 'panY', value: number) {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return
  const clipLocalTime = Math.max(0, editorStore.playheadTime - clip.startSeconds)
  if (hasKeyframeAtPlayhead(property)) {
    emit('removeKeyframe', id, property)
  }
  emit('addKeyframe', id, property, clipLocalTime, value)
}

// ── Animation presets ──

const ANIMATION_PRESETS = [
  {
    id: 'fade-in',
    label: 'Fade In',
    icon: '◑',
    build: (dur: number) => [
      { property: 'opacity' as const, time: 0, value: 0, easing: 'ease-out' as const },
      { property: 'opacity' as const, time: Math.min(dur * 0.4, 1.5), value: 1, easing: 'linear' as const },
    ],
  },
  {
    id: 'fade-out',
    label: 'Fade Out',
    icon: '◐',
    build: (dur: number) => [
      { property: 'opacity' as const, time: Math.max(0, dur - Math.min(dur * 0.4, 1.5)), value: 1, easing: 'ease-in' as const },
      { property: 'opacity' as const, time: dur, value: 0, easing: 'linear' as const },
    ],
  },
  {
    id: 'zoom-in',
    label: 'Zoom In',
    icon: '⊕',
    build: (dur: number) => [
      { property: 'zoom' as const, time: 0, value: 1.0, easing: 'ease-out' as const },
      { property: 'zoom' as const, time: dur, value: 2.0, easing: 'linear' as const },
      { property: 'panX' as const, time: 0, value: 0.5, easing: 'linear' as const },
      { property: 'panX' as const, time: dur, value: 0.5, easing: 'linear' as const },
      { property: 'panY' as const, time: 0, value: 0.5, easing: 'linear' as const },
      { property: 'panY' as const, time: dur, value: 0.5, easing: 'linear' as const },
    ],
  },
  {
    id: 'zoom-out',
    label: 'Zoom Out',
    icon: '⊖',
    build: (dur: number) => [
      { property: 'zoom' as const, time: 0, value: 2.0, easing: 'ease-in' as const },
      { property: 'zoom' as const, time: dur, value: 1.0, easing: 'linear' as const },
      { property: 'panX' as const, time: 0, value: 0.5, easing: 'linear' as const },
      { property: 'panX' as const, time: dur, value: 0.5, easing: 'linear' as const },
      { property: 'panY' as const, time: 0, value: 0.5, easing: 'linear' as const },
      { property: 'panY' as const, time: dur, value: 0.5, easing: 'linear' as const },
    ],
  },
  {
    id: 'ken-burns-lr',
    label: 'Pan →',
    icon: '⇢',
    build: (dur: number) => [
      { property: 'zoom' as const, time: 0, value: 1.4, easing: 'linear' as const },
      { property: 'zoom' as const, time: dur, value: 1.4, easing: 'linear' as const },
      { property: 'panX' as const, time: 0, value: 0.15, easing: 'ease-in-out' as const },
      { property: 'panX' as const, time: dur, value: 0.85, easing: 'linear' as const },
      { property: 'panY' as const, time: 0, value: 0.5, easing: 'linear' as const },
      { property: 'panY' as const, time: dur, value: 0.5, easing: 'linear' as const },
    ],
  },
  {
    id: 'ken-burns-rl',
    label: 'Pan ←',
    icon: '⇠',
    build: (dur: number) => [
      { property: 'zoom' as const, time: 0, value: 1.4, easing: 'linear' as const },
      { property: 'zoom' as const, time: dur, value: 1.4, easing: 'linear' as const },
      { property: 'panX' as const, time: 0, value: 0.85, easing: 'ease-in-out' as const },
      { property: 'panX' as const, time: dur, value: 0.15, easing: 'linear' as const },
      { property: 'panY' as const, time: 0, value: 0.5, easing: 'linear' as const },
      { property: 'panY' as const, time: dur, value: 0.5, easing: 'linear' as const },
    ],
  },
  {
    id: 'zoom-in-top-right',
    label: 'Zoom → TR',
    icon: '↗',
    build: (dur: number) => [
      { property: 'zoom' as const, time: 0, value: 1.0, easing: 'ease-in-out' as const },
      { property: 'zoom' as const, time: dur, value: 2.5, easing: 'linear' as const },
      { property: 'panX' as const, time: 0, value: 0.5, easing: 'ease-in-out' as const },
      { property: 'panX' as const, time: dur, value: 0.85, easing: 'linear' as const },
      { property: 'panY' as const, time: 0, value: 0.5, easing: 'ease-in-out' as const },
      { property: 'panY' as const, time: dur, value: 0.15, easing: 'linear' as const },
    ],
  },
]

function applyPreset(presetId: string) {
  const id = selectedClipId.value
  const clip = selectedClip.value
  if (!id || !clip) return
  const preset = ANIMATION_PRESETS.find((p) => p.id === presetId)
  if (!preset) return
  const kfs = preset.build(clip.durationSeconds)
  emit('applyAnimationPreset', id, kfs)
}

// ── Transition state ──
const selectedTransition = computed(() => {
  const id = editorStore.selectedTransitionId
  if (!id) return null
  return timelineStore.transitions.find((t) => t.transitionId === id) ?? null
})

const transitionType = ref('cross-dissolve')
const transitionDuration = ref(0.5)

// Guard so syncing local state from the selected transition doesn't echo back
// as an update (which would create a redundant patch op / feedback loop).
let syncingTransition = false

function syncTransitionFromSelection(id: string | null) {
  const tr = id ? timelineStore.transitions.find((t) => t.transitionId === id) : null
  if (!tr) return
  syncingTransition = true
  transitionType.value = tr.type
  transitionDuration.value = tr.duration
  syncingTransition = false
}

watch(() => editorStore.selectedTransitionId, (id) => syncTransitionFromSelection(id))

// Live-apply: type changes apply instantly; duration is debounced so dragging
// the slider doesn't spam ops (the action group still coalesces them for undo).
function emitTransitionUpdate() {
  const tr = selectedTransition.value
  if (!tr) return
  emit('updateTransition', tr.transitionId, transitionType.value, transitionDuration.value)
}

watch(transitionType, () => {
  if (syncingTransition) return
  emitTransitionUpdate()
})

let durationTimer: ReturnType<typeof setTimeout> | null = null
watch(transitionDuration, () => {
  if (syncingTransition) return
  if (durationTimer) clearTimeout(durationTimer)
  durationTimer = setTimeout(emitTransitionUpdate, 200)
})

function removeTransition() {
  const tr = selectedTransition.value
  if (!tr) return
  emit('removeTransition', tr.transitionId)
  editorStore.deselectAll()
}
</script>

<template>
  <div class="flex flex-col gap-3 overflow-hidden h-full">
    <div class="shrink-0 px-1">
      <span class="text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">Inspector</span>
    </div>

    <!-- ── Transition controls (when a transition is selected) ── -->
    <div v-if="selectedTransition" class="flex-1 min-h-0 overflow-y-auto space-y-3 px-1">
      <div class="space-y-2">
        <p class="text-[0.55rem] font-bold tracking-wider uppercase text-text-muted">Transition</p>

        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider">Type</span>
          <select
            v-model="transitionType"
            class="w-full h-7 px-2 rounded-md bg-sink border border-surface-border text-[0.65rem] text-text-strong font-mono outline-none focus:border-accent/50 transition-colors cursor-pointer"
          >
            <option v-for="t in TRANSITION_TYPES" :key="t.value" :value="t.value">
              {{ t.label }}
            </option>
          </select>
        </label>

        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider">Duration: {{ transitionDuration.toFixed(1) }}s</span>
          <input
            type="range"
            class="w-full h-1 accent-accent cursor-pointer"
            :min="0.1"
            :max="2.0"
            step="0.1"
            v-model.number="transitionDuration"
          />
        </label>

        <button
          class="w-full h-7 rounded-md border border-red/30 text-red text-[0.55rem] uppercase tracking-wider font-medium bg-red/[0.08] hover:bg-red/[0.15] transition-colors"
          @click="removeTransition"
        >
          Remove transition
        </button>
      </div>
    </div>

    <!-- ── Merge controls (when 2+ clips selected) ── -->
    <div v-else-if="selectedClipIds.length >= 2" class="flex-1 flex items-center justify-center">
      <div class="w-full h-full overflow-y-auto space-y-3 px-1 py-3">
        <div class="space-y-2">
          <p class="text-[0.55rem] font-bold tracking-wider uppercase text-text-muted">
            Merge ({{ selectedClipIds.length }} clips selected)
          </p>
          <p class="text-[0.5rem] text-text-muted/60">Combine selected clips into a single operation group.</p>
          <button
            class="w-full h-7 rounded-md border border-accent/40 text-accent text-[0.55rem] uppercase tracking-wider font-medium bg-accent/[0.08] hover:bg-accent/[0.15] transition-colors"
            @click="emit('mergeClips', [...selectedClipIds])"
          >
            Merge {{ selectedClipIds.length }} clips
          </button>
        </div>
      </div>
    </div>

    <!-- ── Empty state ── -->
    <div v-else-if="!selectedClipId" class="flex-1 flex items-center justify-center">
      <p class="text-[0.6rem] text-text-muted/50 text-center px-2">
        Select a clip or transition on the timeline to edit its properties
      </p>
    </div>

    <!-- ── Clip properties (exactly 1 clip selected) ── -->
    <div v-else-if="transform" class="flex-1 min-h-0 overflow-y-auto space-y-3 px-1">

      <!-- Split section -->
      <InspectorSection title="Split">
        <button
          class="w-full h-7 rounded-md border text-[0.55rem] uppercase tracking-wider font-medium transition-colors"
          :class="canSplit
            ? 'border-accent/40 text-accent bg-accent/[0.08] hover:bg-accent/[0.15] hover:border-accent/60'
            : 'border-surface-border text-text-muted/40 cursor-not-allowed'"
          :disabled="!canSplit"
          @click="onSplit"
        >
          Split at playhead
        </button>
      </InspectorSection>

      <!-- Speed section -->
      <InspectorSection title="Speed">
        <template #actions>
          <button
            v-if="keyframeCount('speed') > 0"
            class="px-1 py-0.5 rounded bg-accent/10 text-accent text-[0.45rem] font-bold leading-none
              hover:bg-accent/20 transition-colors cursor-pointer"
            title="Open curve editor for speed"
            @click.stop="emit('openCurveEditor', selectedClipId!, 'speed')"
          >
            {{ keyframeCount('speed') }}
          </button>
          <button
            class="w-3.5 h-3.5 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
            :class="hasKeyframeAtPlayhead('speed') ? 'text-accent' : 'text-text-muted/40'"
            title="Toggle keyframe for speed"
            @click.stop="toggleKeyframe('speed')"
          >
            <svg class="w-2.5 h-2.5" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('speed') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
              <polygon points="5,1 9,5 5,9 1,5" />
            </svg>
          </button>
        </template>
        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider">
            Speed: {{ animatedSpeed.toFixed(2) }}x
          </span>
          <input
            type="range"
            class="w-full h-1 accent-accent cursor-pointer"
            min="0.1" max="4" step="0.01"
            :value="animatedSpeed"
            @input="onSpeedInput(Number(($event.target as HTMLInputElement).value))"
          />
        </label>
      </InspectorSection>

      <!-- Volume section -->
      <InspectorSection title="Volume">
        <template #actions>
          <button
            v-if="keyframeCount('volume') > 0"
            class="px-1 py-0.5 rounded bg-accent/10 text-accent text-[0.45rem] font-bold leading-none
              hover:bg-accent/20 transition-colors cursor-pointer"
            title="Open curve editor for volume"
            @click.stop="emit('openCurveEditor', selectedClipId!, 'volume')"
          >
            {{ keyframeCount('volume') }}
          </button>
          <button
            class="w-3.5 h-3.5 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
            :class="hasKeyframeAtPlayhead('volume') ? 'text-accent' : 'text-text-muted/40'"
            title="Toggle keyframe for volume"
            @click.stop="toggleKeyframe('volume')"
          >
            <svg class="w-2.5 h-2.5" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('volume') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
              <polygon points="5,1 9,5 5,9 1,5" />
            </svg>
          </button>
        </template>
        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider">
            Volume: {{ (animatedVolume * 100).toFixed(0) }}%
          </span>
          <div class="flex items-center gap-2">
            <input
              type="range"
              class="flex-1 h-1 accent-accent cursor-pointer"
              min="0" max="2" step="0.01"
              :value="animatedVolume"
              @input="onVolumeInput(Number(($event.target as HTMLInputElement).value))"
            />
            <input
              type="number"
              class="w-12 h-6 px-1 rounded bg-sink border border-surface-border text-[0.6rem] text-text-strong font-mono tabular-nums text-right outline-none focus:border-accent/50 transition-colors [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
              :value="(animatedVolume * 100).toFixed(0)"
              min="0" max="200" step="1"
              @input="onVolumeInput(Number(($event.target as HTMLInputElement).value) / 100)"
            />
            <span class="text-[0.5rem] text-text-muted w-3">%</span>
          </div>
        </label>
      </InspectorSection>

      <!-- Transform section -->
      <InspectorSection title="Transform">
        <div class="grid grid-cols-2 gap-1.5">
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
              <button
                class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
                :class="hasKeyframeAtPlayhead('posX') ? 'text-accent' : 'text-text-muted/40'"
                @click.stop="toggleKeyframe('posX')"
              >
                <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('posX') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                  <polygon points="5,1 9,5 5,9 1,5" />
                </svg>
              </button>
              Position X
              <button
                v-if="keyframeCount('posX') > 0"
                class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
                title="Open curve editor for Position X"
                @click.stop="emit('openCurveEditor', selectedClipId!, 'posX')"
              >
                {{ keyframeCount('posX') }}
              </button>
            </span>
            <input
              type="number"
              class="w-full h-7 px-2 rounded-md bg-sink border border-surface-border text-[0.65rem] text-text-strong font-mono outline-none focus:border-accent/50 transition-colors"
              :value="tf.posX"
              step="1"
              @input="set('posX', Number(($event.target as HTMLInputElement).value))"
            />
          </label>
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
              <button
                class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
                :class="hasKeyframeAtPlayhead('posY') ? 'text-accent' : 'text-text-muted/40'"
                @click.stop="toggleKeyframe('posY')"
              >
                <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('posY') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                  <polygon points="5,1 9,5 5,9 1,5" />
                </svg>
              </button>
              Position Y
              <button
                v-if="keyframeCount('posY') > 0"
                class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
                title="Open curve editor for Position Y"
                @click.stop="emit('openCurveEditor', selectedClipId!, 'posY')"
              >
                {{ keyframeCount('posY') }}
              </button>
            </span>
            <input
              type="number"
              class="w-full h-7 px-2 rounded-md bg-sink border border-surface-border text-[0.65rem] text-text-strong font-mono outline-none focus:border-accent/50 transition-colors"
              :value="tf.posY"
              step="1"
              @input="set('posY', Number(($event.target as HTMLInputElement).value))"
            />
          </label>
        </div>

        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
            <button
              class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
              :class="hasKeyframeAtPlayhead('scale') ? 'text-accent' : 'text-text-muted/40'"
                @click.stop="toggleKeyframe('scale')"
              >
                <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('scale') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                  <polygon points="5,1 9,5 5,9 1,5" />
                </svg>
              </button>
              Scale
              <button
                v-if="keyframeCount('scale') > 0"
                class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
                title="Open curve editor for Scale"
                @click.stop="emit('openCurveEditor', selectedClipId!, 'scale')"
              >
                {{ keyframeCount('scale') }}
              </button>
          </span>
          <div class="flex items-center gap-2">
            <input
              type="range"
              class="flex-1 h-1 accent-accent cursor-pointer"
              min="0.1"
              max="3"
              step="0.01"
              :value="tf.scale"
              @input="set('scale', Number(($event.target as HTMLInputElement).value))"
            />
            <div class="flex items-center gap-px">
              <input
                type="number"
                class="w-12 h-6 px-1 rounded bg-sink border border-surface-border text-[0.6rem] text-text-strong font-mono tabular-nums text-right outline-none focus:border-accent/50 transition-colors [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
                :value="(tf.scale * 100).toFixed(0)"
                min="10"
                max="300"
                step="1"
                @input="set('scale', Number(($event.target as HTMLInputElement).value) / 100)"
              />
              <span class="text-[0.5rem] text-text-muted w-3">%</span>
            </div>
          </div>
        </label>

        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
            <button
              class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
              :class="hasKeyframeAtPlayhead('rotation') ? 'text-accent' : 'text-text-muted/40'"
              @click.stop="toggleKeyframe('rotation')"
            >
              <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('rotation') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                <polygon points="5,1 9,5 5,9 1,5" />
              </svg>
            </button>
            Rotation
            <button
              v-if="keyframeCount('rotation') > 0"
              class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
              title="Open curve editor for Rotation"
              @click.stop="emit('openCurveEditor', selectedClipId!, 'rotation')"
            >
              {{ keyframeCount('rotation') }}
            </button>
          </span>
          <div class="flex items-center gap-2">
            <input
              type="range"
              class="flex-1 h-1 accent-accent cursor-pointer"
              min="-180"
              max="180"
              step="1"
              :value="tf.rotation"
              @input="set('rotation', Number(($event.target as HTMLInputElement).value))"
            />
            <div class="flex items-center gap-px">
              <input
                type="number"
                class="w-12 h-6 px-1 rounded bg-sink border border-surface-border text-[0.6rem] text-text-strong font-mono tabular-nums text-right outline-none focus:border-accent/50 transition-colors [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
                :value="tf.rotation.toFixed(0)"
                min="-180"
                max="180"
                step="1"
                @input="set('rotation', Number(($event.target as HTMLInputElement).value))"
              />
              <span class="text-[0.5rem] text-text-muted w-3">°</span>
            </div>
          </div>
        </label>

        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
            <button
              class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
              :class="hasKeyframeAtPlayhead('opacity') ? 'text-accent' : 'text-text-muted/40'"
              @click.stop="toggleKeyframe('opacity')"
            >
              <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('opacity') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                <polygon points="5,1 9,5 5,9 1,5" />
              </svg>
            </button>
            Opacity
            <button
              v-if="keyframeCount('opacity') > 0"
              class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
              title="Open curve editor for Opacity"
              @click.stop="emit('openCurveEditor', selectedClipId!, 'opacity')"
            >
              {{ keyframeCount('opacity') }}
            </button>
          </span>
          <div class="flex items-center gap-2">
            <input
              type="range"
              class="flex-1 h-1 accent-accent cursor-pointer"
              min="0"
              max="1"
              step="0.01"
              :value="tf.opacity"
              @input="set('opacity', Number(($event.target as HTMLInputElement).value))"
            />
            <div class="flex items-center gap-px">
              <input
                type="number"
                class="w-12 h-6 px-1 rounded bg-sink border border-surface-border text-[0.6rem] text-text-strong font-mono tabular-nums text-right outline-none focus:border-accent/50 transition-colors [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
                :value="(tf.opacity * 100).toFixed(0)"
                min="0"
                max="100"
                step="1"
                @input="set('opacity', Number(($event.target as HTMLInputElement).value) / 100)"
              />
              <span class="text-[0.5rem] text-text-muted w-3">%</span>
            </div>
          </div>
        </label>

        <!-- Apply / Reset live inside the section so they stay with the fields
             they control (and collapse together with them). -->
        <div class="flex gap-1.5 pt-1">
          <button
            class="flex-1 h-7 rounded-md border border-accent/40 text-accent text-[0.55rem] uppercase tracking-wider font-medium bg-accent/[0.08] hover:bg-accent/[0.15] transition-colors"
            @click="applyTransform"
          >
            Apply
          </button>
          <button
            class="flex-1 h-7 rounded-md border border-surface-border text-[0.55rem] uppercase tracking-wider text-text-muted hover:border-red/30 hover:text-red transition-colors"
            @click="selectedClipId && (resetTransform(selectedClipId), applyTransform())"
          >
            Reset
          </button>
        </div>
      </InspectorSection>

      <!-- Zoom & Pan (crop-zoom into the video content) -->
      <InspectorSection title="Zoom & Pan" storage-key="zoom-pan">
        <p class="text-[0.45rem] text-text-muted/50 leading-relaxed">
          Zoom = how much to magnify (1× = full frame, 2× = half frame). Pan = which area to show (center by default). Set keyframes at different playhead positions to animate.
        </p>

        <!-- Zoom -->
        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
            <button
              class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
              :class="hasKeyframeAtPlayhead('zoom') ? 'text-accent' : 'text-text-muted/40'"
              title="Toggle zoom keyframe at playhead"
              @click.stop="toggleKeyframe('zoom')"
            >
              <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('zoom') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                <polygon points="5,1 9,5 5,9 1,5" />
              </svg>
            </button>
            Zoom
            <span class="text-accent text-[0.45rem] font-mono ml-0.5">{{ animatedZoom.toFixed(2) }}×</span>
            <button
              v-if="keyframeCount('zoom') > 0"
              class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
              @click.stop="emit('openCurveEditor', selectedClipId!, 'zoom')"
            >{{ keyframeCount('zoom') }}</button>
          </span>
          <div class="flex items-center gap-2">
            <input
              type="range" class="flex-1 h-1 accent-accent cursor-pointer"
              min="1" max="5" step="0.05"
              :value="animatedZoom"
              @input="onZoomPanInput('zoom', Number(($event.target as HTMLInputElement).value))"
            />
            <input
              type="number"
              class="w-12 h-6 px-1 rounded bg-sink border border-surface-border text-[0.6rem] text-text-strong font-mono tabular-nums text-right outline-none focus:border-accent/50 transition-colors [appearance:textfield] [&::-webkit-inner-spin-button]:appearance-none"
              :value="animatedZoom.toFixed(2)"
              min="1" max="10" step="0.05"
              @input="onZoomPanInput('zoom', Number(($event.target as HTMLInputElement).value))"
            />
            <span class="text-[0.5rem] text-text-muted w-3">×</span>
          </div>
        </label>

        <!-- Pan H -->
        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
            <button
              class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
              :class="hasKeyframeAtPlayhead('panX') ? 'text-accent' : 'text-text-muted/40'"
              title="Toggle pan H keyframe"
              @click.stop="toggleKeyframe('panX')"
            >
              <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('panX') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                <polygon points="5,1 9,5 5,9 1,5" />
              </svg>
            </button>
            Pan H ← →
            <span class="text-accent text-[0.45rem] font-mono ml-0.5">{{ (animatedPanX * 100).toFixed(0) }}%</span>
            <button
              v-if="keyframeCount('panX') > 0"
              class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
              @click.stop="emit('openCurveEditor', selectedClipId!, 'panX')"
            >{{ keyframeCount('panX') }}</button>
          </span>
          <input
            type="range" class="w-full h-1 accent-accent cursor-pointer"
            min="0" max="1" step="0.01"
            :value="animatedPanX"
            @input="onZoomPanInput('panX', Number(($event.target as HTMLInputElement).value))"
          />
        </label>

        <!-- Pan V -->
        <label class="flex flex-col gap-0.5">
          <span class="text-[0.5rem] text-text-muted/60 uppercase tracking-wider flex items-center gap-1">
            <button
              class="w-3 h-3 flex items-center justify-center rounded hover:bg-accent/10 transition-colors"
              :class="hasKeyframeAtPlayhead('panY') ? 'text-accent' : 'text-text-muted/40'"
              title="Toggle pan V keyframe"
              @click.stop="toggleKeyframe('panY')"
            >
              <svg class="w-2 h-2" viewBox="0 0 10 10" :fill="hasKeyframeAtPlayhead('panY') ? 'currentColor' : 'none'" stroke="currentColor" stroke-width="1.2">
                <polygon points="5,1 9,5 5,9 1,5" />
              </svg>
            </button>
            Pan V ↑ ↓
            <span class="text-accent text-[0.45rem] font-mono ml-0.5">{{ (animatedPanY * 100).toFixed(0) }}%</span>
            <button
              v-if="keyframeCount('panY') > 0"
              class="ml-auto px-1 rounded bg-accent/10 text-accent text-[0.4rem] font-bold leading-none hover:bg-accent/20 transition-colors cursor-pointer"
              @click.stop="emit('openCurveEditor', selectedClipId!, 'panY')"
            >{{ keyframeCount('panY') }}</button>
          </span>
          <input
            type="range" class="w-full h-1 accent-accent cursor-pointer"
            min="0" max="1" step="0.01"
            :value="animatedPanY"
            @input="onZoomPanInput('panY', Number(($event.target as HTMLInputElement).value))"
          />
        </label>
      </InspectorSection>

      <!-- Focus-blur spotlight (A.2) -->
      <InspectorSection title="Focus blur (spotlight)" storage-key="focus-blur">
        <p class="text-[0.45rem] text-text-muted/50 leading-relaxed">
          Keeps a feathered box sharp and blurs/darkens everything else — guides the eye without an aggressive zoom.
        </p>
        <div class="grid grid-cols-2 gap-x-2 gap-y-1">
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">X {{ (spot.x * 100).toFixed(0) }}%</span>
            <input type="range" class="h-1 accent-accent cursor-pointer" min="0" max="1" step="0.01" v-model.number="spot.x" />
          </label>
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">Y {{ (spot.y * 100).toFixed(0) }}%</span>
            <input type="range" class="h-1 accent-accent cursor-pointer" min="0" max="1" step="0.01" v-model.number="spot.y" />
          </label>
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">W {{ (spot.w * 100).toFixed(0) }}%</span>
            <input type="range" class="h-1 accent-accent cursor-pointer" min="0.05" max="1" step="0.01" v-model.number="spot.w" />
          </label>
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">H {{ (spot.h * 100).toFixed(0) }}%</span>
            <input type="range" class="h-1 accent-accent cursor-pointer" min="0.05" max="1" step="0.01" v-model.number="spot.h" />
          </label>
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">Feather {{ (spot.feather * 100).toFixed(0) }}%</span>
            <input type="range" class="h-1 accent-accent cursor-pointer" min="0" max="0.5" step="0.01" v-model.number="spot.feather" />
          </label>
          <label class="flex flex-col gap-0.5">
            <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">Blur {{ (spot.intensity * 100).toFixed(0) }}%</span>
            <input type="range" class="h-1 accent-accent cursor-pointer" min="0" max="1" step="0.01" v-model.number="spot.intensity" />
          </label>
        </div>
        <label class="flex items-center gap-1.5 text-[0.5rem] text-text-muted/70 cursor-pointer">
          <input type="checkbox" class="accent-accent" v-model="spot.limitToWindow" />
          Limit to a 3s window at the playhead
        </label>
        <button
          class="w-full h-7 rounded-md border border-accent/40 text-accent text-[0.55rem] uppercase tracking-wider font-medium bg-accent/[0.08] hover:bg-accent/[0.15] transition-colors"
          @click="addSpotlight"
        >
          Add focus blur
        </button>
      </InspectorSection>

      <!-- Motion blur (frame-averaging) -->
      <InspectorSection title="Motion blur" storage-key="motion-blur">
        <p class="text-[0.45rem] text-text-muted/50 leading-relaxed">
          Averages neighbouring frames so fast camera punch-ins, pans and sped-up clips smear instead of stuttering.
        </p>
        <label class="flex flex-col gap-0.5">
          <span class="text-[0.45rem] text-text-muted/60 uppercase tracking-wider">Amount {{ (motionBlur * 100).toFixed(0) }}%</span>
          <input
            type="range" class="h-1 accent-accent cursor-pointer"
            min="0" max="1" step="0.05"
            v-model.number="motionBlur"
            @change="applyMotionBlur"
          />
        </label>
      </InspectorSection>

      <!-- Animation presets -->
      <InspectorSection title="Animation presets" storage-key="anim-presets">
        <div class="grid grid-cols-3 gap-1">
          <button
            v-for="preset in ANIMATION_PRESETS"
            :key="preset.id"
            class="h-7 rounded border border-surface-border text-[0.5rem] text-text-muted hover:text-accent hover:border-accent/40 hover:bg-accent/[0.06] transition-colors flex flex-col items-center justify-center gap-0.5 leading-none cursor-pointer"
            :title="preset.label"
            @click="applyPreset(preset.id)"
          >
            <span class="text-[0.65rem]">{{ preset.icon }}</span>
            <span>{{ preset.label }}</span>
          </button>
        </div>
      </InspectorSection>
    </div>

    <div v-else class="flex-1 flex items-center justify-center">
      <p class="text-[0.6rem] text-text-muted/50 text-center px-2">Select a clip on the timeline to edit its properties</p>
    </div>
  </div>
</template>
