<script setup lang="ts">
import { ref, watch, computed } from 'vue'
import { useSubtitleStore } from '@/stores/subtitle'

const subtitleStore = useSubtitleStore()

const cue = computed(() => subtitleStore.selectedCue)

/** Format milliseconds as MM:SS.mmm */
function formatMs(ms: number): string {
  const totalMs = Math.max(0, Math.round(ms))
  const mm = Math.floor(totalMs / 60_000)
  const ss = Math.floor((totalMs % 60_000) / 1000)
  const millis = totalMs % 1000
  return `${String(mm).padStart(2, '0')}:${String(ss).padStart(2, '0')}.${String(millis).padStart(3, '0')}`
}

/** Parse MM:SS.mmm or MM:SS or HH:MM:SS.mmm → milliseconds, null on failure */
function parseTimestamp(input: string): number | null {
  const trimmed = input.trim()
  if (!trimmed) return null

  // HH:MM:SS.mmm
  const hmsMatch = /^(\d+):(\d{2}):(\d{2})\.(\d{1,3})$/.exec(trimmed)
  if (hmsMatch) {
    return parseInt(hmsMatch[1]) * 3_600_000
      + parseInt(hmsMatch[2]) * 60_000
      + parseInt(hmsMatch[3]) * 1000
      + parseInt(hmsMatch[4].padEnd(3, '0'))
  }

  // MM:SS.mmm
  const msMatch = /^(\d+):(\d{2})\.(\d{1,3})$/.exec(trimmed)
  if (msMatch) {
    return parseInt(msMatch[1]) * 60_000
      + parseInt(msMatch[2]) * 1000
      + parseInt(msMatch[3].padEnd(3, '0'))
  }

  // MM:SS
  const mssMatch = /^(\d+):(\d{2})$/.exec(trimmed)
  if (mssMatch) {
    return parseInt(mssMatch[1]) * 60_000 + parseInt(mssMatch[2]) * 1000
  }

  return null
}

const localText = ref('')
const localStart = ref('')
const localEnd = ref('')

// Sync local state from store when selected cue changes
watch(cue, (c) => {
  if (c) {
    localText.value = c.text
    localStart.value = formatMs(c.startMs)
    localEnd.value = formatMs(c.endMs)
  }
}, { immediate: true })

function save() {
  const c = cue.value
  if (!c) return
  subtitleStore.updateCueText(c.id, localText.value)
}

function saveTiming() {
  const c = cue.value
  if (!c) return
  const startMs = parseTimestamp(localStart.value)
  const endMs = parseTimestamp(localEnd.value)
  if (startMs !== null && endMs !== null && endMs > startMs) {
    subtitleStore.updateCueTiming(c.id, startMs, endMs)
  } else {
    // Revert to current values on invalid input
    localStart.value = formatMs(c.startMs)
    localEnd.value = formatMs(c.endMs)
  }
}

function deleteCue() {
  const c = cue.value
  if (!c) return
  subtitleStore.deleteCue(c.id)
}

const duration = computed(() => {
  const c = cue.value
  if (!c) return ''
  const d = c.endMs - c.startMs
  return formatMs(d)
})
</script>

<template>
  <div v-if="cue" class="p-3 space-y-3">
    <p class="text-[0.6rem] font-bold tracking-wider uppercase text-teal-400">Subtitle Cue</p>

    <!-- Text editor -->
    <div>
      <label class="text-[0.55rem] text-text-muted block mb-1">Text</label>
      <textarea
        v-model="localText"
        rows="3"
        class="w-full bg-surface-border/30 rounded p-2 text-xs text-text-strong resize-none border border-surface-border/50 focus:border-teal-500/50 focus:outline-none transition-colors"
        @blur="save"
      />
    </div>

    <!-- Timing -->
    <div class="grid grid-cols-2 gap-2">
      <div>
        <label class="text-[0.55rem] text-text-muted block mb-0.5">Start</label>
        <input
          v-model="localStart"
          type="text"
          placeholder="00:00.000"
          class="w-full bg-surface-border/30 rounded px-2 py-1 text-xs font-mono text-text-strong border border-surface-border/50 focus:border-teal-500/50 focus:outline-none transition-colors"
          @blur="saveTiming"
          @keydown.enter.prevent="saveTiming"
        />
      </div>
      <div>
        <label class="text-[0.55rem] text-text-muted block mb-0.5">End</label>
        <input
          v-model="localEnd"
          type="text"
          placeholder="00:00.000"
          class="w-full bg-surface-border/30 rounded px-2 py-1 text-xs font-mono text-text-strong border border-surface-border/50 focus:border-teal-500/50 focus:outline-none transition-colors"
          @blur="saveTiming"
          @keydown.enter.prevent="saveTiming"
        />
      </div>
    </div>
    <p class="text-[0.5rem] text-text-muted/60">Duration: {{ duration }}</p>

    <!-- Actions -->
    <div class="flex gap-2">
      <button
        class="flex-1 text-[0.6rem] py-1 rounded border border-red-500/30 text-red-400 hover:bg-red-500/10 transition-colors"
        @click="deleteCue"
      >
        Delete cue
      </button>
    </div>
  </div>

  <div v-else class="p-3">
    <p class="text-[0.55rem] text-text-muted/50">No subtitle cue selected. Click a cue in the timeline subtitle track.</p>
  </div>
</template>
