<script setup lang="ts">
/**
 * On/off toggle (reka-ui). Replaces hand-rolled checkbox/toggle markup
 * (ripple mode, snapping, etc.).
 */
import { SwitchRoot, SwitchThumb } from 'reka-ui'

defineProps<{
  modelValue: boolean
  label?: string
  disabled?: boolean
}>()

const emit = defineEmits<{
  'update:modelValue': [value: boolean]
}>()
</script>

<template>
  <SwitchRoot
    :model-value="modelValue"
    :disabled="disabled"
    :aria-label="label"
    class="relative inline-flex h-5 w-9 shrink-0 items-center rounded-full border border-surface-border transition-colors duration-150
           data-[state=checked]:bg-accent/30 data-[state=checked]:border-accent/40
           data-[state=unchecked]:bg-sink
           disabled:opacity-40 disabled:pointer-events-none
           focus-visible:outline-2 focus-visible:outline-accent/70 focus-visible:outline-offset-2"
    @update:model-value="emit('update:modelValue', $event)"
  >
    <SwitchThumb
      class="block h-3.5 w-3.5 rounded-full bg-text-strong shadow-sm transition-transform duration-150
             translate-x-0.5 data-[state=checked]:translate-x-[18px]"
    />
  </SwitchRoot>
</template>
