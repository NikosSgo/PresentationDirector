<script setup lang="ts">
import { ref, computed } from 'vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppCard from '@/components/ui/AppCard.vue'
import { assistantService } from '@/services/assistantService'
import type { SubtitlePlan } from '@/services/assistantService'
import { useEditorStore } from '@/stores/editor'

const props = defineProps<{
  projectId: string
  plan: SubtitlePlan
}>()

const emit = defineEmits<{
  applied: [executionId: string]
  error: [message: string]
}>()

const isApplying = ref(false)
const editorStore = useEditorStore()

const previewLines = computed(() => {
  const cues = props.plan.srtContent.split(/\n\n+/).filter(Boolean).slice(0, 4)
  return cues.map(cue => {
    const lines = cue.trim().split('\n')
    const text = lines.slice(2).join(' ')
    const time = lines[1] ?? ''
    return { time, text }
  })
})

async function apply() {
  isApplying.value = true
  try {
    const res = await assistantService.applySubtitles(props.projectId, props.plan.patchId)
    if (props.plan.vttContent) {
      // Normalize any SRT-style comma timestamps (HH:MM:SS,mmm) that may have survived
      // into the stored VTT (old plans generated before the Python worker fix).
      const normalized = props.plan.vttContent.replace(/(\d{2}:\d{2}:\d{2}),(\d{3})/g, '$1.$2')
      editorStore.setActiveSubtitleVtt(normalized)
    }
    emit('applied', res.executionId)
  } catch (e) {
    emit('error', String(e))
  } finally {
    isApplying.value = false
  }
}
</script>

<template>
  <AppCard padding="sm" variant="default" class="border-l-2 border-l-purple-500/60">
    <div class="flex items-start justify-between gap-2 mb-2">
      <div class="min-w-0">
        <p class="m-0 text-xs font-semibold text-text-strong">
          CC Subtitles — {{ plan.assetName }}
        </p>
        <p class="m-0 text-[11px] text-text-muted mt-0.5">
          {{ plan.segmentCount }} segments · {{ Math.round(plan.durationSeconds) }}s
        </p>
      </div>
      <AppButton
        variant="primary"
        size="sm"
        class="shrink-0"
        :loading="isApplying"
        :disabled="isApplying"
        @click="apply"
      >
        Add subtitle track
      </AppButton>
    </div>

    <div class="space-y-0.5 max-h-28 overflow-y-auto">
      <div
        v-for="(line, i) in previewLines"
        :key="i"
        class="flex gap-2 items-baseline text-[11px]"
      >
        <span class="font-mono text-text-muted/60 shrink-0 text-[10px] tabular-nums">{{ line.time.split(' --> ')[0] }}</span>
        <span class="text-text-soft truncate">{{ line.text }}</span>
      </div>
      <p v-if="plan.segmentCount > 4" class="m-0 text-[10px] text-text-muted/50 pl-1">
        + {{ plan.segmentCount - 4 }} more…
      </p>
    </div>
  </AppCard>
</template>
