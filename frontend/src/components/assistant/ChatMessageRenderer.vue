<script setup lang="ts">
import { computed } from 'vue'
import { toast } from 'vue-sonner'
import SubtitlePlanCard from './SubtitlePlanCard.vue'
import PauseAnalysisCard from './PauseAnalysisCard.vue'
import ChapterPlanCard from './ChapterPlanCard.vue'
import EditCommandCard from './EditCommandCard.vue'
import MotionGraphicPlanCard from './MotionGraphicPlanCard.vue'

const props = defineProps<{
  projectId: string
  payloadJson: string | null | undefined
}>()

const payload = computed(() => {
  if (!props.payloadJson) return null
  try {
    return JSON.parse(props.payloadJson)
  } catch {
    return null
  }
})

const cardType = computed(() => payload.value?.cardType ?? null)

// Strip cardType before passing to components — they don't expect it
const planData = computed(() => {
  if (!payload.value) return null
  const { cardType: _ct, ...rest } = payload.value
  return rest
})

function onApplied(label: string) {
  toast.success(label)
}
function onError(msg: string) {
  toast.error(msg)
}
function onDismiss() {}
</script>

<template>
  <div v-if="payload" class="w-full">
    <SubtitlePlanCard
      v-if="cardType === 'subtitle_plan'"
      :project-id="projectId"
      :plan="planData"
      @applied="onApplied('Subtitle export started')"
      @error="onError"
    />

    <PauseAnalysisCard
      v-else-if="cardType === 'pause_analysis'"
      :project-id="projectId"
      :plan="planData"
      @applied="onApplied('Cuts applied to timeline — render to export')"
      @error="onError"
    />

    <ChapterPlanCard
      v-else-if="cardType === 'chapter_plan'"
      :project-id="projectId"
      :plan="planData"
      @applied="onApplied('Chapter markers added — click flags in ruler to jump')"
      @error="onError"
    />

    <EditCommandCard
      v-else-if="cardType === 'edit_command'"
      :project-id="projectId"
      :plan="planData"
      @applied="onApplied('Patch submitted')"
      @dismiss="onDismiss"
    />

    <MotionGraphicPlanCard
      v-else-if="cardType === 'motion_graphic'"
      :project-id="projectId"
      :result="planData"
      @dismiss="onDismiss"
    />

    <!-- Fallback for unknown card types -->
    <div
      v-else
      class="rounded-lg border border-surface-border bg-surface-elevated px-3 py-2 text-xs text-text-muted font-mono"
    >
      {{ cardType ?? 'card' }}
    </div>
  </div>
</template>
