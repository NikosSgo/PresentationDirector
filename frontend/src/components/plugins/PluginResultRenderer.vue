<script setup lang="ts">
import { computed } from 'vue'
import type { DirectorArtifact } from '@/types/director-execution'

const props = defineProps<{ artifact: DirectorArtifact }>()

const meta = computed<Record<string, unknown>>(() => {
  if (!props.artifact.metadataJson) return {}
  try {
    return JSON.parse(props.artifact.metadataJson)
  } catch {
    return {}
  }
})

function formatDuration(seconds: number): string {
  const h = Math.floor(seconds / 3600)
  const m = Math.floor((seconds % 3600) / 60)
  const s = Math.floor(seconds % 60)
  if (h > 0) return `${h}h ${m}m ${s}s`
  if (m > 0) return `${m}m ${s}s`
  return `${s}s`
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`
}
</script>

<template>
  <!-- Scene detection -->
  <div v-if="artifact.kind === 'scene-detection' && Array.isArray(meta.scenes)" class="space-y-1">
    <div class="text-[0.6rem] font-semibold uppercase tracking-widest text-text-muted mb-1">
      Scenes ({{ meta.sceneCount ?? meta.scenes.length }})
    </div>
    <div
      v-for="(scene, i) in meta.scenes as Array<{ startTime: number; endTime: number; confidence?: number }>"
      :key="i"
      class="flex items-center gap-2 px-2 py-1 rounded-md bg-raise text-[0.65rem]"
    >
      <span class="text-accent font-mono">#{{ i + 1 }}</span>
      <span class="text-text-soft font-mono">{{ formatDuration(scene.startTime) }}</span>
      <span class="text-text-muted">→</span>
      <span class="text-text-soft font-mono">{{ formatDuration(scene.endTime) }}</span>
      <span v-if="scene.confidence != null" class="text-text-muted ml-auto">
        {{ (scene.confidence * 100).toFixed(0) }}%
      </span>
    </div>
  </div>

  <!-- Compress video -->
  <div v-else-if="artifact.kind === 'compress-video'" class="space-y-1">
    <div class="grid grid-cols-2 gap-x-3 gap-y-1 text-[0.65rem]">
      <span class="text-text-muted">Codec</span>
      <span class="text-text-soft font-mono">{{ meta.codec ?? '—' }}</span>
      <span class="text-text-muted">Resolution</span>
      <span class="text-text-soft font-mono">{{ meta.width ? `${meta.width}×${meta.height}` : '—' }}</span>
      <span class="text-text-muted">Original</span>
      <span class="text-text-soft font-mono">{{ meta.originalSize ? formatBytes(meta.originalSize as number) : '—' }}</span>
      <span class="text-text-muted">Compressed</span>
      <span class="text-text-soft font-mono">{{ meta.fileSize ? formatBytes(meta.fileSize as number) : '—' }}</span>
      <span class="text-text-muted">Ratio</span>
      <span class="text-text-soft font-mono">{{ meta.compressionRatio ? `${meta.compressionRatio}×` : '—' }}</span>
      <span class="text-text-muted">CRF</span>
      <span class="text-text-soft font-mono">{{ meta.crf ?? '—' }}</span>
    </div>
  </div>

  <!-- Extract audio -->
  <div v-else-if="artifact.kind === 'extract-audio'" class="space-y-1">
    <div class="grid grid-cols-2 gap-x-3 gap-y-1 text-[0.65rem]">
      <span class="text-text-muted">Format</span>
      <span class="text-text-soft font-mono">{{ meta.format ?? '—' }}</span>
      <span class="text-text-muted">Duration</span>
      <span class="text-text-soft font-mono">{{ meta.duration ? formatDuration(meta.duration as number) : '—' }}</span>
      <span class="text-text-muted">Sample rate</span>
      <span class="text-text-soft font-mono">{{ meta.sampleRate ? `${meta.sampleRate} Hz` : '—' }}</span>
      <span class="text-text-muted">File size</span>
      <span class="text-text-soft font-mono">{{ meta.fileSize ? formatBytes(meta.fileSize as number) : '—' }}</span>
    </div>
  </div>

  <!-- Fallback: raw JSON -->
  <div v-else class="space-y-1">
    <pre class="text-[0.6rem] text-text-soft font-mono bg-sink rounded-md p-2 overflow-x-auto max-w-full whitespace-pre-wrap break-all">{{ JSON.stringify(meta, null, 2) }}</pre>
  </div>
</template>
