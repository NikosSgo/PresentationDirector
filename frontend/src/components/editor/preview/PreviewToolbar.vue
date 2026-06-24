<script setup lang="ts">
/**
 * PreviewToolbar — top control strip of the preview monitor.
 * Pure presentational: state lives in PreviewPanel, changes flow via events.
 */
import type { ZoomMode } from '@/composables/preview/usePreviewViewport'

defineProps<{
  artifactAvailable: boolean
  displayMode: 'composite' | 'result'
  zoomLabel: string
  resolution: 'full' | 'half' | 'quarter'
  safeMargins: boolean
  selectedClipName: string | null
}>()

const emit = defineEmits<{
  'update:displayMode': [mode: 'composite' | 'result']
  'update:resolution': [res: 'full' | 'half' | 'quarter']
  'update:safeMargins': [v: boolean]
  setZoom: [z: ZoomMode]
  zoomIn: []
  zoomOut: []
}>()

const RESOLUTIONS = [
  { id: 'full', label: 'Full' },
  { id: 'half', label: '½' },
  { id: 'quarter', label: '¼' },
] as const
</script>

<template>
  <div class="flex items-center justify-between shrink-0 px-1 gap-2">
    <div class="flex items-center gap-2 min-w-0">
      <!-- Live / Result -->
      <div v-if="artifactAvailable" class="flex items-center gap-0.5 p-0.5 rounded-md border border-surface-border bg-sink shrink-0">
        <button
          class="text-[0.55rem] uppercase tracking-wider px-2 py-0.5 rounded transition-colors"
          :class="displayMode === 'composite' ? 'bg-accent/20 text-accent' : 'text-text-muted hover:text-text-strong'"
          @click="emit('update:displayMode', 'composite')"
        >Live</button>
        <button
          class="text-[0.55rem] uppercase tracking-wider px-2 py-0.5 rounded transition-colors"
          :class="displayMode === 'result' ? 'bg-accent/20 text-accent' : 'text-text-muted hover:text-text-strong'"
          @click="emit('update:displayMode', 'result')"
        >Result</button>
      </div>
      <span
        v-if="selectedClipName"
        class="text-[0.6rem] text-text-strong truncate font-medium max-w-[160px]"
        :title="selectedClipName"
      >{{ selectedClipName }}</span>
    </div>

    <div class="flex items-center gap-1.5">
      <!-- Zoom -->
      <div class="flex items-center gap-0.5">
        <button
          class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors"
          title="Zoom out (Ctrl+wheel)"
          @click="emit('zoomOut')"
        >
          <svg width="10" height="10" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"><line x1="3" y1="8" x2="13" y2="8" /></svg>
        </button>
        <button
          class="min-w-[2.4rem] text-[0.55rem] uppercase tracking-wider px-1 py-0.5 rounded text-text-soft hover:text-text-strong hover:bg-raise transition-colors tabular-nums"
          title="Reset to Fit"
          @click="emit('setZoom', 'fit')"
        >{{ zoomLabel }}</button>
        <button
          class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors"
          title="Zoom in (Ctrl+wheel)"
          @click="emit('zoomIn')"
        >
          <svg width="10" height="10" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"><line x1="3" y1="8" x2="13" y2="8" /><line x1="8" y1="3" x2="8" y2="13" /></svg>
        </button>
      </div>

      <span class="w-px h-3 bg-surface-border" />

      <!-- Playback resolution (render quality, not display size) -->
      <button
        v-for="r in RESOLUTIONS"
        :key="r.id"
        class="text-[0.55rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors"
        :class="resolution === r.id ? 'bg-accent/20 text-accent' : 'text-text-muted hover:text-text-strong'"
        :title="`Playback resolution: ${r.label}`"
        @click="emit('update:resolution', r.id)"
      >{{ r.label }}</button>

      <span class="w-px h-3 bg-surface-border" />

      <!-- Safe margins -->
      <button
        class="text-[0.55rem] uppercase tracking-wider px-1.5 py-0.5 rounded transition-colors"
        :class="safeMargins ? 'bg-accent/20 text-accent' : 'text-text-muted hover:text-text-strong'"
        title="Safe margins"
        @click="emit('update:safeMargins', !safeMargins)"
      >
        <svg width="10" height="10" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
          <rect x="2" y="2" width="12" height="12" rx="1" />
          <rect x="4" y="4" width="8" height="8" rx="0.5" stroke-dasharray="2 1" opacity="0.5" />
        </svg>
      </button>
    </div>
  </div>
</template>
