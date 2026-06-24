<script setup lang="ts">
import { computed } from 'vue'
import { useSubtitleStore } from '@/stores/subtitle'

const props = defineProps<{
  pxPerSec: number
  durationSeconds: number
  currentTime: number
}>()

const emit = defineEmits<{
  selectCue: [cueId: string]
  updateCueTiming: [cueId: string, startMs: number, endMs: number]
}>()

const subtitleStore = useSubtitleStore()

const trackWidth = computed(() => Math.max(props.durationSeconds, 10) * props.pxPerSec + 200)

function cueLeft(startMs: number): string {
  return (startMs / 1000) * props.pxPerSec + 'px'
}

function cueWidth(startMs: number, endMs: number): string {
  return Math.max(4, ((endMs - startMs) / 1000) * props.pxPerSec) + 'px'
}

function selectCue(cueId: string) {
  subtitleStore.selectedCueId = cueId
  emit('selectCue', cueId)
}
</script>

<template>
  <div class="flex items-stretch border-b border-surface-border/50 h-7">
    <!-- Track header (56px + 8px gap offset = ~64px) -->
    <div class="w-14 shrink-0 flex items-center justify-between gap-1 px-1.5 bg-sink border-r border-surface-border/60">
      <div class="flex items-center gap-1 min-w-0">
        <!-- CC icon -->
        <svg width="10" height="10" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5" class="text-teal-400 shrink-0">
          <rect x="1" y="4" width="14" height="8" rx="1.5"/>
          <path d="M5.5 8.5a1.5 1.5 0 1 1 0-1M10.5 8.5a1.5 1.5 0 1 1 0-1" stroke-linecap="round"/>
        </svg>
        <span class="text-[0.5rem] font-bold text-teal-400 uppercase tracking-wider leading-none">S</span>
      </div>
      <!-- Visibility toggle -->
      <button
        class="text-[0.45rem] transition-colors shrink-0"
        :class="subtitleStore.visible ? 'text-teal-400' : 'text-text-muted/30'"
        :title="subtitleStore.visible ? 'Hide subtitles' : 'Show subtitles'"
        @click.stop="subtitleStore.visible = !subtitleStore.visible"
      >
        <svg v-if="subtitleStore.visible" width="8" height="8" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
          <path d="M1 8s3-5 7-5 7 5 7 5-3 5-7 5-7-5-7-5z"/>
          <circle cx="8" cy="8" r="2"/>
        </svg>
        <svg v-else width="8" height="8" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
          <path d="M2 2l12 12M6.5 6.5A2 2 0 0 0 9.5 9.5"/>
          <path d="M9.5 3.5C12 4.9 14 7 14 7s-2 3.1-5 4.5"/>
          <path d="M2.5 9.5C2 9 1 8 1 8s2-3.1 5-4.5"/>
        </svg>
      </button>
    </div>

    <!-- Track body: clip area -->
    <div class="relative flex-1 overflow-hidden bg-sink" :style="{ minWidth: trackWidth + 'px' }">
      <!-- Cue blocks -->
      <div
        v-for="cue in subtitleStore.cues"
        :key="cue.id"
        class="absolute top-0.5 bottom-0.5 rounded cursor-pointer select-none overflow-hidden"
        :class="subtitleStore.selectedCueId === cue.id
          ? 'bg-teal-400/90 border border-teal-300 z-10'
          : 'bg-teal-600/70 hover:bg-teal-500/80 border border-teal-400/40'"
        :style="{ left: cueLeft(cue.startMs), width: cueWidth(cue.startMs, cue.endMs) }"
        :title="cue.text"
        @click.stop="selectCue(cue.id)"
      >
        <span class="text-[0.5rem] text-white truncate block px-1 leading-5">{{ cue.text }}</span>
      </div>
    </div>
  </div>
</template>
