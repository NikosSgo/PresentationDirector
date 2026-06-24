<script setup lang="ts">
/**
 * PreviewTransport — scrubber + transport controls + timecode.
 * Pure presentational; the playback engine lives in usePreviewPlayback.
 */
import { ref, computed, nextTick } from 'vue'

const props = defineProps<{
  displayTime: number
  duration: number
  fps: number
  isPlaying: boolean
  playbackRate: number
  loop: boolean
  inPoint: number | null
  outPoint: number | null
}>()

const emit = defineEmits<{
  scrub: [time: number]
  togglePlay: []
  stepFrames: [delta: number]
  goToStart: []
  goToEnd: []
  toggleLoop: []
  setIn: []
  setOut: []
  clearInOut: []
  toggleFullscreen: []
}>()

function pct(t: number): number {
  return props.duration > 0 ? Math.max(0, Math.min(100, (t / props.duration) * 100)) : 0
}

const inPct = computed(() => (props.inPoint !== null ? pct(props.inPoint) : 0))
const outPct = computed(() => (props.outPoint !== null ? pct(props.outPoint) : 100))
const hasRegion = computed(() => props.inPoint !== null || props.outPoint !== null)

function toTimecode(sec: number): string {
  const fps = props.fps || 30
  if (!Number.isFinite(sec) || sec < 0) return '00:00:00:00'
  const totalFrames = Math.round(sec * fps)
  const hh = Math.floor(totalFrames / (3600 * fps))
  const mm = Math.floor((totalFrames % (3600 * fps)) / (60 * fps))
  const ss = Math.floor((totalFrames % (60 * fps)) / fps)
  const ff = totalFrames % fps
  return `${hh.toString().padStart(2, '0')}:${mm.toString().padStart(2, '0')}:${ss.toString().padStart(2, '0')}:${ff.toString().padStart(2, '0')}`
}

function onScrubClick(event: MouseEvent) {
  const el = event.currentTarget as HTMLElement
  const rect = el.getBoundingClientRect()
  const p = (event.clientX - rect.left) / rect.width
  emit('scrub', Math.max(0, Math.min(p * props.duration, props.duration)))
}

// ── Timecode editing ──
const isEditing = ref(false)
const input = ref('')
const inputRef = ref<HTMLInputElement | null>(null)

function startEdit() {
  isEditing.value = true
  input.value = toTimecode(props.displayTime)
  nextTick(() => inputRef.value?.select())
}

function parseTimecode(raw: string): number | null {
  const fps = props.fps || 30
  const trimmed = raw.trim()
  if (!trimmed) return null
  const asNum = Number(trimmed)
  if (!isNaN(asNum) && asNum >= 0) return asNum
  const parts = trimmed.split(/[:;]/).map(Number)
  if (parts.some(isNaN)) return null
  if (parts.length === 4) return parts[0] * 3600 + parts[1] * 60 + parts[2] + parts[3] / fps
  if (parts.length === 3) return parts[0] * 3600 + parts[1] * 60 + parts[2]
  if (parts.length === 2) return parts[0] * 60 + parts[1]
  return null
}

function commit() {
  isEditing.value = false
  const parsed = parseTimecode(input.value)
  if (parsed === null) return
  emit('scrub', Math.max(0, Math.min(parsed, props.duration)))
}
</script>

<template>
  <div class="shrink-0 flex flex-col gap-0 rounded-lg border border-surface-border bg-sink overflow-hidden">
    <!-- Scrubber -->
    <div class="h-3 relative bg-raise cursor-pointer group/scrub" @click="onScrubClick">
      <!-- In/out region band -->
      <div
        v-if="hasRegion"
        class="absolute top-0 bottom-0 bg-accent/15 border-x border-accent/40"
        :style="{ left: inPct + '%', width: (outPct - inPct) + '%' }"
      />
      <!-- Played fill -->
      <div class="h-full bg-accent/25 transition-none" :style="{ width: pct(displayTime) + '%' }" />
      <!-- Playhead -->
      <div
        class="absolute top-0 bottom-0 w-0.5 bg-accent -translate-x-px shadow-[0_0_5px_rgba(55,214,203,0.5)]"
        :style="{ left: pct(displayTime) + '%' }"
      />
      <!-- In/out markers -->
      <div v-if="inPoint !== null" class="absolute top-0 bottom-0 w-0.5 bg-amber-400" :style="{ left: inPct + '%' }" />
      <div v-if="outPoint !== null" class="absolute top-0 bottom-0 w-0.5 bg-amber-400" :style="{ left: outPct + '%' }" />
      <!-- Hover timecode -->
      <div
        class="absolute -top-5 left-0 -translate-x-1/2 hidden group-hover/scrub:block bg-black/90 text-accent text-[0.5rem] font-mono px-1 py-0.5 rounded pointer-events-none whitespace-nowrap z-20"
        :style="{ left: pct(displayTime) + '%' }"
      >{{ toTimecode(displayTime) }}</div>
    </div>

    <div class="flex items-center justify-between px-1.5 py-1">
      <!-- Transport buttons -->
      <div class="flex items-center gap-0.5">
        <button class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors" title="Go to start (Home)" @click="emit('goToStart')">
          <svg width="10" height="10" viewBox="0 0 16 16" fill="currentColor"><path d="M12 3L5 8l7 5V3zM4 3v10H3V3h1z" /></svg>
        </button>
        <button class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors" title="Step back (←)" @click="emit('stepFrames', -1)">
          <svg width="8" height="8" viewBox="0 0 16 16" fill="currentColor"><path d="M10 3L4 8l6 5V3z" /></svg>
        </button>
        <button class="w-6 h-5 flex items-center justify-center rounded text-text-strong bg-accent/20 hover:bg-accent/30 transition-colors" title="Play / Pause (Space)" @click="emit('togglePlay')">
          <svg v-if="isPlaying" width="10" height="10" viewBox="0 0 16 16" fill="currentColor"><rect x="3" y="2" width="4" height="12" rx="1" /><rect x="9" y="2" width="4" height="12" rx="1" /></svg>
          <svg v-else width="10" height="10" viewBox="0 0 16 16" fill="currentColor"><path d="M4 3l10 5-10 5V3z" /></svg>
        </button>
        <button class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors" title="Step forward (→)" @click="emit('stepFrames', 1)">
          <svg width="8" height="8" viewBox="0 0 16 16" fill="currentColor"><path d="M6 3l6 5-6 5V3z" /></svg>
        </button>
        <button class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors" title="Go to end (End)" @click="emit('goToEnd')">
          <svg width="10" height="10" viewBox="0 0 16 16" fill="currentColor"><path d="M4 3l7 5-7 5V3zM13 3v10h-1V3h1z" /></svg>
        </button>

        <span class="w-px h-3 bg-raise-strong mx-1" />

        <!-- In / Out -->
        <button class="w-5 h-5 flex items-center justify-center rounded text-[0.5rem] font-bold transition-colors"
          :class="inPoint !== null ? 'text-amber-400 bg-amber-400/10' : 'text-text-muted hover:text-text-strong hover:bg-raise'"
          title="Set in point (I)" @click="emit('setIn')">[</button>
        <button class="w-5 h-5 flex items-center justify-center rounded text-[0.5rem] font-bold transition-colors"
          :class="outPoint !== null ? 'text-amber-400 bg-amber-400/10' : 'text-text-muted hover:text-text-strong hover:bg-raise'"
          title="Set out point (O)" @click="emit('setOut')">]</button>
        <button v-if="hasRegion" class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors" title="Clear in/out" @click="emit('clearInOut')">
          <svg width="9" height="9" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round"><line x1="4" y1="4" x2="12" y2="12" /><line x1="12" y1="4" x2="4" y2="12" /></svg>
        </button>

        <span class="w-px h-3 bg-raise-strong mx-1" />

        <button class="w-5 h-5 flex items-center justify-center rounded transition-colors"
          :class="loop ? 'text-accent bg-accent/10' : 'text-text-muted hover:text-text-strong hover:bg-raise'"
          title="Loop playback" @click="emit('toggleLoop')">
          <svg width="10" height="10" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5">
            <path d="M2 8a6 6 0 0111.5-3.5M14 8a6 6 0 01-11.5 3.5" />
            <path d="M12 2.5l2.5 2-2.5 2M4 13.5l-2.5-2 2.5-2" />
          </svg>
        </button>
      </div>

      <!-- Timecode -->
      <div class="flex items-center gap-2 font-mono tabular-nums select-none">
        <input
          v-if="isEditing"
          ref="inputRef"
          v-model="input"
          class="w-24 h-5 px-1 rounded bg-black/60 border border-accent/50 text-xs text-accent font-semibold tracking-wider outline-none text-center"
          @blur="commit"
          @keydown.enter="commit"
          @keydown.escape="isEditing = false"
        />
        <span v-else
          class="text-xs text-text-strong tracking-wider font-semibold cursor-pointer hover:text-accent transition-colors"
          title="Click to edit timecode"
          @click="startEdit"
        >{{ toTimecode(displayTime) }}</span>
        <span class="text-[9px] text-text-muted/30">/</span>
        <span class="text-[9px] text-text-muted/70">{{ toTimecode(duration) }}</span>
        <span v-if="playbackRate !== 1"
          class="text-[0.45rem] font-bold px-1 py-0.5 rounded"
          :class="playbackRate < 0 ? 'bg-blue-500/20 text-blue-400' : 'bg-accent/20 text-accent'">
          {{ playbackRate < 0 ? `−${Math.abs(playbackRate)}×` : `${playbackRate}×` }}
        </span>
      </div>

      <!-- Fullscreen -->
      <div class="flex items-center gap-0.5">
        <button class="w-5 h-5 flex items-center justify-center rounded text-text-muted hover:text-text-strong hover:bg-raise transition-colors" title="Toggle fullscreen" @click="emit('toggleFullscreen')">
          <svg width="10" height="10" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="1.5"><path d="M3 9v4h4M13 7V3H9M3 7V3h4M13 9v4H9" /></svg>
        </button>
      </div>
    </div>
  </div>
</template>
