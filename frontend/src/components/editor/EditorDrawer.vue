<script setup lang="ts">
/**
 * Sliding overlay drawer for a side dock on narrow viewports. Floats over the
 * center (preview/timeline) instead of consuming layout width, with a backdrop
 * that closes on click. On wide screens the dock renders inline instead (the
 * page chooses based on a media query). See docs/refactor/02-editor-ia.md.
 */
defineProps<{ side: 'left' | 'right' }>()
const emit = defineEmits<{ close: [] }>()
</script>

<template>
  <div class="fixed inset-0 z-40 flex" :class="side === 'right' ? 'justify-end' : 'justify-start'">
    <div class="absolute inset-0 bg-black/50 backdrop-blur-sm" @click="emit('close')" />
    <Transition
      appear
      enter-active-class="transition-transform duration-200 ease-out"
      :enter-from-class="side === 'right' ? 'translate-x-full' : '-translate-x-full'"
      enter-to-class="translate-x-0"
    >
      <div class="relative z-10 w-[min(86vw,360px)] h-full p-2">
        <slot />
      </div>
    </Transition>
  </div>
</template>
