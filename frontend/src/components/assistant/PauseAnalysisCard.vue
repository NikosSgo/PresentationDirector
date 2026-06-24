<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppCard from '@/components/ui/AppCard.vue'
import { patchService } from '@/services/assistantService'
import type { PauseAnalysis } from '@/services/assistantService'

const props = defineProps<{
  projectId: string
  plan: PauseAnalysis
}>()

const emit = defineEmits<{
  applied: []
  error: [message: string]
}>()

const threshold = ref(props.plan.defaultThreshold ?? 0.5)
const isApplying = ref(false)

// Recompute pauses from transcript data based on current threshold
const computedPauses = computed(() => {
  const words = props.plan.transcriptWords ?? []
  const segments = props.plan.transcriptSegments ?? []
  const thr = threshold.value

  let detected: Array<{ startSeconds: number; endSeconds: number; gapSeconds: number }> = []

  if (words.length > 0) {
    for (let i = 0; i < words.length - 1; i++) {
      const gap = words[i + 1].start - words[i].end
      if (gap > thr) {
        detected.push({
          startSeconds: Math.round(words[i].end * 1000) / 1000,
          endSeconds: Math.round(words[i + 1].start * 1000) / 1000,
          gapSeconds: Math.round(gap * 1000) / 1000,
        })
      }
    }
  } else if (segments.length > 0) {
    for (let i = 0; i < segments.length - 1; i++) {
      const gap = segments[i + 1].start - segments[i].end
      if (gap > thr) {
        detected.push({
          startSeconds: Math.round(segments[i].end * 1000) / 1000,
          endSeconds: Math.round(segments[i + 1].start * 1000) / 1000,
          gapSeconds: Math.round(gap * 1000) / 1000,
        })
      }
    }
  } else {
    // Fallback to pre-computed pauses from worker
    detected = (props.plan.pauses ?? []).filter(p => p.gapSeconds >= thr)
  }

  return detected.map((p, i) => ({ ...p, id: i, enabled: true }))
})

// Toggle state per pause (by index in computedPauses)
const disabledPauseIndices = ref(new Set<number>())

// Reset disabled set when threshold changes (pause list is fully recomputed)
watch(threshold, () => {
  disabledPauseIndices.value = new Set()
})

const pausesWithState = computed(() =>
  computedPauses.value.map((p, i) => ({
    ...p,
    enabled: !disabledPauseIndices.value.has(i),
  }))
)

function togglePause(index: number) {
  const s = new Set(disabledPauseIndices.value)
  if (s.has(index)) s.delete(index)
  else s.add(index)
  disabledPauseIndices.value = s
}

function selectAll() {
  disabledPauseIndices.value = new Set()
}

function deselectAll() {
  disabledPauseIndices.value = new Set(computedPauses.value.map((_, i) => i))
}

const enabledPauses = computed(() => pausesWithState.value.filter(p => p.enabled))
const removedSeconds = computed(() => enabledPauses.value.reduce((s, p) => s + p.gapSeconds, 0))
const totalDuration = computed(() => props.plan.totalDuration)

// Build timeline segments (speech + pause blocks as % of total duration)
const timelineBlocks = computed(() => {
  const total = totalDuration.value
  if (total <= 0) return []

  const blocks: Array<{ type: 'speech' | 'pause'; widthPct: number; pauseIndex?: number; enabled?: boolean }> = []
  let cursor = 0

  for (const pause of pausesWithState.value) {
    // Speech before this pause
    if (pause.startSeconds > cursor + 0.01) {
      blocks.push({
        type: 'speech',
        widthPct: ((pause.startSeconds - cursor) / total) * 100,
      })
    }
    // Pause block
    blocks.push({
      type: 'pause',
      widthPct: (pause.gapSeconds / total) * 100,
      pauseIndex: pause.id,
      enabled: pause.enabled,
    })
    cursor = pause.endSeconds
  }
  // Speech after last pause
  if (cursor < total - 0.01) {
    blocks.push({
      type: 'speech',
      widthPct: ((total - cursor) / total) * 100,
    })
  }

  return blocks.filter(b => b.widthPct > 0.05) // skip invisible slivers
})

function formatTime(sec: number) {
  const m = Math.floor(sec / 60)
  const s = (sec % 60).toFixed(1)
  return m > 0 ? `${m}:${String(Math.floor(sec % 60)).padStart(2, '0')}` : `${sec.toFixed(1)}s`
}

function formatSavedTime(sec: number) {
  if (sec < 60) return `${Math.round(sec)}s`
  return `${Math.floor(sec / 60)}m ${Math.round(sec % 60)}s`
}

function savingsPct() {
  if (!totalDuration.value) return 0
  return Math.round((removedSeconds.value / totalDuration.value) * 100)
}

async function apply() {
  const active = pausesWithState.value.filter(p => p.enabled)
  if (active.length === 0) return

  isApplying.value = true
  try {
    // Compute speech segments to keep
    const total = totalDuration.value
    const speechSegs: Array<{ start: number; end: number }> = []
    let cursor = 0

    for (const pause of active) {
      if (pause.startSeconds > cursor + 0.01) {
        speechSegs.push({ start: cursor, end: pause.startSeconds })
      }
      cursor = pause.endSeconds
    }
    if (cursor < total - 0.01) {
      speechSegs.push({ start: cursor, end: total })
    }
    if (speechSegs.length === 0) {
      speechSegs.push({ start: 0, end: total })
    }

    const { patchId } = await patchService.createPatch(props.projectId)

    await patchService.addOperation(props.projectId, patchId, {
      operationType: 'add-track',
      payloadJson: JSON.stringify({ trackId: 'track-0', kind: 'video', index: 0 }),
    })

    let timelineCursor = 0
    for (const seg of speechSegs) {
      const dur = Math.round((seg.end - seg.start) * 1000) / 1000
      if (dur <= 0) continue
      await patchService.addOperation(props.projectId, patchId, {
        operationType: 'add-asset-to-timeline',
        payloadJson: JSON.stringify({
          assetId: props.plan.assetId,
          trackId: 'track-0',
          trackIndex: 0,
          startSeconds: Math.round(timelineCursor * 1000) / 1000,
          sourceInSeconds: Math.round(seg.start * 1000) / 1000,
          durationSeconds: dur,
        }),
      })
      timelineCursor += dur
    }

    await patchService.submitPatch(props.projectId, patchId)
    emit('applied')
  } catch (e) {
    emit('error', String(e))
  } finally {
    isApplying.value = false
  }
}
</script>

<template>
  <AppCard padding="sm" variant="default" class="border-l-2 border-l-orange-500/60">
    <!-- Header -->
    <div class="flex items-start justify-between gap-2 mb-2">
      <div class="min-w-0">
        <p class="m-0 text-xs font-semibold text-text-strong">
          ✂ Pause Analysis — {{ plan.assetName }}
        </p>
        <p class="m-0 text-[11px] text-text-muted mt-0.5">
          {{ enabledPauses.length }} pauses selected · saves
          <span class="text-orange-400/90">{{ formatSavedTime(removedSeconds) }}</span>
          of {{ formatTime(totalDuration) }}
          <span v-if="savingsPct() > 0" class="text-text-muted/60">({{ savingsPct() }}%)</span>
        </p>
      </div>
    </div>

    <!-- Threshold slider -->
    <div class="flex items-center gap-2 mb-2">
      <span class="text-[10px] text-text-muted shrink-0">Threshold</span>
      <input
        v-model.number="threshold"
        type="range"
        min="0.1"
        max="3.0"
        step="0.05"
        class="flex-1 h-1 accent-orange-400 cursor-pointer"
      />
      <span class="text-[10px] font-mono text-orange-400/90 w-8 text-right shrink-0">
        {{ threshold.toFixed(1) }}s
      </span>
    </div>

    <!-- Mini timeline -->
    <div class="mb-1.5">
      <div class="flex items-stretch h-4 rounded overflow-hidden gap-px bg-surface-border/20">
        <template v-for="(block, i) in timelineBlocks" :key="i">
          <!-- Speech block -->
          <div
            v-if="block.type === 'speech'"
            class="shrink-0 bg-raise-strong"
            :style="{ width: block.widthPct + '%', minWidth: '1px' }"
          />
          <!-- Pause block (clickable) -->
          <div
            v-else
            class="shrink-0 cursor-pointer transition-colors relative group"
            :class="block.enabled
              ? 'bg-orange-500/70 hover:bg-orange-500/90'
              : 'bg-raise-strong hover:bg-raise-strong'"
            :style="{ width: Math.max(block.widthPct, 0.3) + '%', minWidth: '3px' }"
            :title="block.enabled ? 'Click to keep this pause' : 'Click to cut this pause'"
            @click="togglePause(block.pauseIndex!)"
          />
        </template>
      </div>
      <div class="flex justify-between mt-0.5">
        <span class="text-[9px] text-text-muted/50">0:00</span>
        <span class="text-[9px] text-text-muted/40 text-center">
          <span class="inline-block w-2 h-1.5 bg-orange-500/70 rounded-sm mr-0.5 translate-y-px" />cut
          <span class="inline-block w-2 h-1.5 bg-raise-strong rounded-sm mx-0.5 translate-y-px" />speech
          <span class="inline-block w-2 h-1.5 bg-raise-strong rounded-sm ml-0.5 translate-y-px" />kept
        </span>
        <span class="text-[9px] text-text-muted/50">{{ formatTime(totalDuration) }}</span>
      </div>
    </div>

    <!-- Actions -->
    <div class="flex items-center gap-1.5 mt-2">
      <button
        class="text-[10px] text-text-muted hover:text-text-strong transition-colors px-1.5 py-0.5 rounded hover:bg-raise"
        @click="selectAll"
      >Select all</button>
      <button
        class="text-[10px] text-text-muted hover:text-text-strong transition-colors px-1.5 py-0.5 rounded hover:bg-raise"
        @click="deselectAll"
      >Deselect all</button>
      <div class="flex-1" />
      <AppButton
        variant="primary"
        size="sm"
        :loading="isApplying"
        :disabled="isApplying || enabledPauses.length === 0"
        @click="apply"
      >
        Apply {{ enabledPauses.length }} cuts ▶
      </AppButton>
    </div>
  </AppCard>
</template>
