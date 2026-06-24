<script setup lang="ts">
/**
 * Single-value slider (reka-ui). For inspector controls — volume, opacity,
 * scale, feather, intensity, etc. Emits the raw number via v-model.
 */
import { SliderRoot, SliderTrack, SliderRange, SliderThumb } from 'reka-ui'

withDefaults(defineProps<{
  modelValue: number
  min?: number
  max?: number
  step?: number
  label?: string
  disabled?: boolean
}>(), {
  min: 0,
  max: 100,
  step: 1,
  disabled: false,
})

const emit = defineEmits<{
  'update:modelValue': [value: number]
}>()

function onUpdate(val: number[] | undefined) {
  if (val && val.length) emit('update:modelValue', val[0])
}
</script>

<template>
  <SliderRoot
    :model-value="[modelValue]"
    :min="min"
    :max="max"
    :step="step"
    :disabled="disabled"
    :aria-label="label"
    class="relative flex h-5 w-full touch-none select-none items-center disabled:opacity-40 disabled:pointer-events-none"
    @update:model-value="onUpdate"
  >
    <SliderTrack class="relative h-1.5 grow rounded-full bg-sink">
      <SliderRange class="absolute h-full rounded-full bg-accent/60" />
    </SliderTrack>
    <SliderThumb
      class="block h-3.5 w-3.5 rounded-full border border-accent/50 bg-text-strong shadow-sm
             focus-visible:outline-2 focus-visible:outline-accent/70 focus-visible:outline-offset-2"
    />
  </SliderRoot>
</template>
