<template>
  <div
    class="fixed inset-0 z-50 flex items-start justify-center pt-[15vh]"
    @click.self="emit('close')"
  >
    <div
      class="relative min-w-[220px] rounded-xl border border-surface-border bg-surface-overlay shadow-2xl p-4 space-y-3"
      @click.stop
    >
      <!-- Header -->
      <div class="flex items-center justify-between">
        <h3 class="text-[0.6rem] font-bold tracking-wider uppercase text-text-strong">
          Keyframe — {{ propertyLabel }}
        </h3>
        <button
          class="w-4 h-4 flex items-center justify-center rounded text-text-muted/50 hover:text-text-strong hover:bg-raise transition-colors"
          @click="emit('close')"
        >
          <svg class="w-3 h-3" viewBox="0 0 12 12" fill="none" stroke="currentColor" stroke-width="1.5">
            <path d="M3 3l6 6M9 3l-6 6" />
          </svg>
        </button>
      </div>

      <!-- Property info -->
      <div class="flex items-center gap-2 text-[0.55rem] text-text-muted">
        <span>Time: <strong class="text-text-strong font-mono">{{ timeSeconds.toFixed(2) }}s</strong></span>
      </div>

      <!-- Value input -->
      <label class="flex flex-col gap-1">
        <span class="text-[0.5rem] uppercase tracking-wider text-text-muted/60">Value</span>
        <input
          ref="valueInput"
          type="number"
          class="w-full h-7 px-2 rounded-md bg-sink border border-surface-border text-[0.65rem] text-text-strong font-mono outline-none focus:border-accent/50 transition-colors"
          :value="localValue"
          step="any"
          @input="localValue = Number(($event.target as HTMLInputElement).value)"
        />
      </label>

      <!-- Easing select -->
      <label class="flex flex-col gap-1">
        <span class="text-[0.5rem] uppercase tracking-wider text-text-muted/60">Easing</span>
        <select
          class="w-full h-7 px-2 rounded-md bg-sink border border-surface-border text-[0.6rem] text-text-strong font-mono outline-none focus:border-accent/50 transition-colors appearance-none cursor-pointer"
          :value="localEasing"
          @change="localEasing = ($event.target as HTMLSelectElement).value as EasingType"
        >
          <option value="linear">Linear</option>
          <option value="ease-in">Ease In</option>
          <option value="ease-out">Ease Out</option>
          <option value="ease-in-out">Ease In-Out</option>
          <option value="bezier">Bezier</option>
        </select>
      </label>

      <!-- Actions -->
      <div class="flex items-center gap-2 pt-1">
        <button
          class="flex-1 h-7 rounded-md border border-accent/40 text-accent text-[0.55rem] uppercase tracking-wider font-medium bg-accent/[0.08] hover:bg-accent/[0.15] transition-colors"
          @click="applyUpdate"
        >
          Apply
        </button>
        <button
          class="flex-1 h-7 rounded-md border border-red/30 text-red text-[0.55rem] uppercase tracking-wider font-medium bg-red/[0.06] hover:bg-red/[0.12] transition-colors"
          @click="emit('delete')"
        >
          Delete
        </button>
      </div>
      <button
        class="w-full h-6 rounded-md border border-surface-border text-[0.5rem] uppercase tracking-wider text-text-muted hover:text-text-strong hover:border-accent/30 transition-colors"
        @click="emit('openCurveEditor')"
      >
        Open Curve Editor
      </button>
    </div>
  </div>
</template>

<script setup lang="ts">
import { ref, onMounted } from 'vue'
import type { AnimatedProperty, EasingType } from '@/types/director-keyframe'

const props = defineProps<{
  clipId: string
  property: AnimatedProperty
  timeSeconds: number
  value: number
  easing: EasingType
}>()

const emit = defineEmits<{
  update: [newValue: number, newEasing: EasingType]
  delete: []
  close: []
  openCurveEditor: []
}>()

const propertyLabels: Record<AnimatedProperty, string> = {
  posX: 'Position X',
  posY: 'Position Y',
  scale: 'Scale',
  rotation: 'Rotation',
  opacity: 'Opacity',
  volume: 'Volume',
  speed: 'Speed',
  zoom: 'Zoom',
  panX: 'Pan X',
  panY: 'Pan Y',
}

const propertyLabel = propertyLabels[props.property] ?? props.property

const localValue = ref(props.value)
const localEasing = ref<EasingType>(props.easing)
const valueInput = ref<HTMLInputElement | null>(null)

onMounted(() => {
  valueInput.value?.focus()
  valueInput.value?.select()
})

function applyUpdate() {
  emit('update', localValue.value, localEasing.value)
}
</script>
