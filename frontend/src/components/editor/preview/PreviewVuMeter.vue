<script setup lang="ts">
/** PreviewVuMeter — compact stereo peak meter overlaid on the program monitor. */
import { computed } from 'vue'

const props = defineProps<{ left: number; right: number }>()

/** Map linear peak (0..1) to a 0..100 height with a gentle curve. */
function toHeight(v: number): number {
  return Math.max(0, Math.min(100, Math.sqrt(Math.min(1, v)) * 100))
}

const lh = computed(() => toHeight(props.left))
const rh = computed(() => toHeight(props.right))

/** Color shifts toward red as the channel approaches clipping. */
function colorFor(v: number): string {
  if (v > 0.92) return 'rgb(239,68,68)'
  if (v > 0.7) return 'rgb(250,204,21)'
  return 'rgb(52,211,153)'
}
</script>

<template>
  <div class="flex items-end gap-[2px] h-full">
    <div class="relative w-1 h-full rounded-sm bg-black/40 overflow-hidden">
      <div class="absolute bottom-0 left-0 right-0 transition-[height] duration-75" :style="{ height: lh + '%', background: colorFor(left) }" />
    </div>
    <div class="relative w-1 h-full rounded-sm bg-black/40 overflow-hidden">
      <div class="absolute bottom-0 left-0 right-0 transition-[height] duration-75" :style="{ height: rh + '%', background: colorFor(right) }" />
    </div>
  </div>
</template>
