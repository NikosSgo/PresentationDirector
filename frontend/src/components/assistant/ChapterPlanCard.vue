<script setup lang="ts">
import { ref, computed } from 'vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppCard from '@/components/ui/AppCard.vue'
import { patchService } from '@/services/patchService'
import type { ChapterPlan } from '@/services/assistantService'
import { useEditorStore } from '@/stores/editor'

const editorStore = useEditorStore()

const props = defineProps<{
  projectId: string
  plan: ChapterPlan
}>()

const emit = defineEmits<{
  applied: []
  error: [message: string]
}>()

const isApplying = ref(false)

const previewChapters = computed(() => props.plan.chapters.slice(0, 6))

function formatTime(seconds: number) {
  const m = Math.floor(seconds / 60)
  const s = Math.floor(seconds % 60)
  return m > 0 ? `${m}:${String(s).padStart(2, '0')}` : `0:${String(s).padStart(2, '0')}`
}

async function apply() {
  isApplying.value = true
  try {
    // Build the marker patch here — the plugin only produced the chapter plan.
    const { patchId } = await patchService.create(props.projectId)
    for (const chapter of props.plan.chapters) {
      await patchService.addOperation(props.projectId, patchId, {
        operationType: 'add-marker',
        operationVersion: 1,
        pluginKey: null,
        payloadJson: JSON.stringify({
          markerId: crypto.randomUUID(),
          time: Math.round(chapter.startSeconds * 1000) / 1000,
          label: chapter.title,
          color: '#a78bfa',
        }),
        outputs: null,
      })
    }
    await patchService.submit(props.projectId, patchId)
    emit('applied')
  } catch (e) {
    emit('error', String(e))
  } finally {
    isApplying.value = false
  }
}
</script>

<template>
  <AppCard padding="sm" variant="default" class="border-l-2 border-l-violet-500/60">
    <div class="flex items-start justify-between gap-2 mb-2">
      <div class="min-w-0">
        <p class="m-0 text-xs font-semibold text-text-strong">
          Chapter Markers — {{ plan.assetName }}
        </p>
        <p class="m-0 text-[11px] text-text-muted mt-0.5">
          {{ plan.chapterCount }} chapters · {{ Math.round(plan.totalDuration) }}s total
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
        Add markers
      </AppButton>
    </div>

    <div class="space-y-0.5 max-h-32 overflow-y-auto">
      <div
        v-for="(chapter, i) in previewChapters"
        :key="i"
        class="flex gap-2 items-baseline text-[11px] cursor-pointer rounded px-1 -mx-1
               hover:bg-raise transition-colors"
        :title="`Jump to ${formatTime(chapter.startSeconds)}`"
        @click="editorStore.setPlayhead(chapter.startSeconds)"
      >
        <span class="font-mono text-violet-400/70 shrink-0 tabular-nums text-[10px] min-w-[32px]">
          {{ formatTime(chapter.startSeconds) }}
        </span>
        <span class="text-text-strong truncate">{{ chapter.title }}</span>
      </div>
      <p v-if="plan.chapterCount > 6" class="m-0 text-[10px] text-text-muted/50 pl-1">
        + {{ plan.chapterCount - 6 }} more…
      </p>
    </div>
  </AppCard>
</template>
