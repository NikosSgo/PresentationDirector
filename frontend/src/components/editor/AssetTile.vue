<script setup lang="ts">
/**
 * One asset in the media bin. Renders a poster thumbnail (lazy, cached) with
 * hover-scrub for video, plus drag-to-timeline, status/usage badges, and a
 * context-menu hook. Used in both list and grid layouts. See plan 06 #1/#3/#4.
 */
import { ref, computed } from 'vue'
import { parseAssetMetadata, type DirectorAsset } from '@/types/director-project'
import { useAssetThumbnail } from '@/composables/useAssetThumbnail'
import { useFilmstrip } from '@/composables/useFilmstrip'

const props = defineProps<{
  asset: DirectorAsset
  viewMode: 'list' | 'grid'
  usageCount: number
}>()

const emit = defineEmits<{
  add: [asset: DirectorAsset]
  loadSubtitle: [asset: DirectorAsset]
  download: [asset: DirectorAsset]
  contextmenu: [event: MouseEvent, asset: DirectorAsset]
}>()

const isVtt = computed(() => props.asset.contentType === 'text/vtt')
const isVideo = computed(() => props.asset.contentType?.startsWith('video/'))
const isAudio = computed(() => props.asset.contentType?.startsWith('audio/'))
const isReady = computed(() => props.asset.status === 'ready')
const draggable = computed(() => isReady.value && !isVtt.value)

const { poster } = useAssetThumbnail(() => props.asset)

// Human-readable technical summary for the tile tooltip (plan 06 #9).
const tags = computed(() => parseAssetMetadata(props.asset.metadataJson).tags ?? [])

const metaSummary = computed(() => {
  const m = parseAssetMetadata(props.asset.metadataJson)
  const parts: string[] = [props.asset.name]
  if (props.asset.width && props.asset.height) parts.push(`${props.asset.width}×${props.asset.height}`)
  const codec = m.videoCodec ?? m.audioCodec
  if (codec) parts.push(codec.toUpperCase())
  if (m.bitRate) parts.push(`${Math.round(m.bitRate / 1000)} kbps`)
  if (m.audioChannels) parts.push(m.audioChannels === 1 ? 'mono' : m.audioChannels === 2 ? 'stereo' : `${m.audioChannels}ch`)
  if (m.hasAudio === false && isVideo.value) parts.push('no audio')
  return parts.join(' · ')
})

// Hover-scrub: only sample the filmstrip once the user actually hovers a video.
const hovering = ref(false)
const scrubAssetId = ref<string | null>(null)
const { frames } = useFilmstrip(scrubAssetId, 16)
const scrubUrl = ref<string | null>(null)

function onEnter() {
  hovering.value = true
  if (isVideo.value && isReady.value) scrubAssetId.value = props.asset.assetId
}
function onLeave() {
  hovering.value = false
  scrubUrl.value = null
}
function onMove(e: MouseEvent) {
  if (!hovering.value || !frames.value.length) return
  const rect = (e.currentTarget as HTMLElement).getBoundingClientRect()
  const frac = Math.min(0.999, Math.max(0, (e.clientX - rect.left) / rect.width))
  scrubUrl.value = frames.value[Math.floor(frac * frames.value.length)]?.url ?? null
}

const shownImage = computed(() => scrubUrl.value ?? poster.value)

function onDragStart(event: DragEvent) {
  if (!draggable.value) return
  event.dataTransfer?.setData('application/director-asset', JSON.stringify({
    assetId: props.asset.assetId,
    name: props.asset.name,
    durationSeconds: props.asset.durationSeconds,
  }))
  event.dataTransfer!.effectAllowed = 'copy'
}

function onActivate() {
  if (isVtt.value) emit('loadSubtitle', props.asset)
  else if (isReady.value) emit('add', props.asset)
}

function formatDuration(seconds: number | null): string {
  if (seconds == null) return '--:--'
  const total = Math.round(seconds)
  const m = Math.floor(total / 60)
  const s = total % 60
  return `${m}:${s.toString().padStart(2, '0')}`
}

function statusColor(status: DirectorAsset['status']): string {
  switch (status) {
    case 'ready': return 'text-success'
    case 'failed': return 'text-danger'
    case 'probing': return 'text-accent'
    default: return 'text-text-muted'
  }
}
</script>

<template>
  <!-- GRID -->
  <div
    v-if="viewMode === 'grid'"
    class="group relative rounded-lg border border-surface-border bg-sink overflow-hidden select-none transition-all hover:border-accent/40"
    :class="{ 'opacity-50': !isReady, 'cursor-grab active:cursor-grabbing': draggable, 'cursor-pointer': isVtt }"
    :data-asset-id="asset.assetId"
    :title="metaSummary"
    :draggable="draggable"
    @dragstart="onDragStart"
    @dblclick="onActivate"
    @contextmenu.prevent="emit('contextmenu', $event, asset)"
    @mouseenter="onEnter"
    @mouseleave="onLeave"
    @mousemove="onMove"
  >
    <div class="aspect-video w-full bg-sink flex items-center justify-center overflow-hidden">
      <img v-if="shownImage" :src="shownImage" alt="" class="w-full h-full object-cover" draggable="false" />
      <svg v-else-if="isVtt" class="w-6 h-6 text-teal-400" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.2">
        <rect x="1.5" y="3.5" width="13" height="9" rx="1" /><path d="M4 9h2M7 9h5M4 11h3" />
      </svg>
      <svg v-else-if="isAudio" class="w-6 h-6 text-accent" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.2">
        <path d="M4 13V4l8-1.5v9" /><circle cx="3" cy="13" r="1.5" /><circle cx="11" cy="11.5" r="1.5" />
      </svg>
      <svg v-else class="w-6 h-6 text-accent" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.2">
        <rect x="1.5" y="2.5" width="13" height="11" rx="1.5" /><path d="M6 6l4 2.5-4 2.5V6z" />
      </svg>
      <span v-if="asset.durationSeconds != null" class="absolute bottom-1 right-1 px-1 rounded bg-black/70 text-[0.55rem] text-white">{{ formatDuration(asset.durationSeconds) }}</span>
      <span v-if="usageCount > 0" class="absolute top-1 left-1 px-1 rounded bg-accent/90 text-[0.55rem] font-bold text-white" :title="`${usageCount} on timeline`">{{ usageCount }}×</span>
      <span v-if="!isReady" class="absolute top-1 right-1 px-1 rounded bg-black/70 text-[0.5rem] uppercase" :class="statusColor(asset.status)">{{ asset.status }}</span>
      <button
        v-if="isReady"
        class="absolute top-1 right-1 w-6 h-6 rounded-md bg-black/60 hover:bg-black/80 flex items-center justify-center text-white/90 hover:text-white transition-all opacity-0 group-hover:opacity-100 focus:opacity-100"
        title="Download"
        @click.stop="emit('download', asset)"
      >
        <svg width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M8 2v8M4.5 7L8 10.5 11.5 7"/><path d="M3 13h10"/></svg>
      </button>
    </div>
    <p class="px-1.5 py-1 text-[0.65rem] text-text-strong truncate">{{ asset.name }}</p>
  </div>

  <!-- LIST -->
  <div
    v-else
    class="group px-3 py-2 flex items-center gap-3 hover:bg-raise transition-colors select-none"
    :class="{ 'opacity-50': !isReady, 'cursor-grab active:cursor-grabbing': draggable, 'cursor-pointer': isVtt }"
    :data-asset-id="asset.assetId"
    :title="metaSummary"
    :draggable="draggable"
    @dragstart="onDragStart"
    @dblclick="onActivate"
    @contextmenu.prevent="emit('contextmenu', $event, asset)"
    @mouseenter="onEnter"
    @mouseleave="onLeave"
    @mousemove="onMove"
  >
    <div class="w-14 h-8 shrink-0 rounded-md border border-surface-border bg-sink flex items-center justify-center overflow-hidden relative">
      <img v-if="shownImage" :src="shownImage" alt="" class="w-full h-full object-cover" draggable="false" />
      <svg v-else-if="isVtt" class="w-4 h-4 text-teal-400" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
        <rect x="1.5" y="3.5" width="13" height="9" rx="1" /><path d="M4 9h2M7 9h5M4 11h3" />
      </svg>
      <svg v-else-if="isAudio" class="w-4 h-4 text-accent" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
        <path d="M4 13V4l8-1.5v9" /><circle cx="3" cy="13" r="1.5" /><circle cx="11" cy="11.5" r="1.5" />
      </svg>
      <svg v-else class="w-4 h-4 text-accent" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
        <rect x="1.5" y="2.5" width="13" height="11" rx="1.5" /><path d="M6 6l4 2.5-4 2.5V6z" />
      </svg>
    </div>

    <div class="min-w-0 flex-1">
      <p class="text-xs text-text-strong truncate">{{ asset.name }}</p>
      <div class="flex items-center gap-2 mt-0.5">
        <span v-if="isVtt" class="text-[0.6rem] font-semibold text-teal-400">CC</span>
        <span class="text-[0.6rem]" :class="statusColor(asset.status)">{{ asset.status }}</span>
        <span class="text-[0.6rem] text-text-muted">{{ formatDuration(asset.durationSeconds) }}</span>
        <span v-if="asset.width && asset.height" class="text-[0.6rem] text-text-muted">{{ asset.width }}×{{ asset.height }}</span>
        <span v-if="usageCount > 0" class="text-[0.6rem] text-accent font-semibold" :title="`${usageCount} on timeline`">{{ usageCount }}×</span>
      </div>
      <div v-if="tags.length" class="flex items-center gap-1 mt-0.5 flex-wrap">
        <span v-for="tag in tags.slice(0, 3)" :key="tag" class="px-1 rounded-full bg-raise text-[0.5rem] text-text-muted">#{{ tag }}</span>
      </div>
    </div>

    <button
      v-if="isReady"
      class="shrink-0 w-6 h-6 rounded-md border border-surface-border hover:border-accent/40 hover:bg-accent/10 flex items-center justify-center text-text-soft hover:text-accent transition-all opacity-0 group-hover:opacity-100 focus:opacity-100"
      title="Download"
      @click.stop="emit('download', asset)"
    >
      <svg width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.8"><path d="M8 2v8M4.5 7L8 10.5 11.5 7"/><path d="M3 13h10"/></svg>
    </button>
    <button
      v-if="isReady && isVtt"
      class="shrink-0 w-6 h-6 rounded-md border border-teal-500/40 hover:bg-teal-500/10 flex items-center justify-center text-teal-400 transition-all text-[0.55rem] font-bold"
      title="Load CC subtitle track"
      @click.stop="emit('loadSubtitle', asset)"
    >CC</button>
    <button
      v-else-if="isReady"
      class="shrink-0 w-6 h-6 rounded-md border border-surface-border hover:border-accent/40 hover:bg-accent/10 flex items-center justify-center text-text-soft hover:text-accent transition-all"
      title="Add to timeline"
      @click.stop="emit('add', asset)"
    >
      <svg width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2"><path d="M8 3v10M3 8h10" /></svg>
    </button>
  </div>
</template>
