<script setup lang="ts">
import { ref, computed, watch, onMounted, onUnmounted, onUpdated, nextTick, toRef } from 'vue'
import { useAssistantStore } from '@/stores/assistant'
import { useEditorStore } from '@/stores/editor'
import { usePatchStore } from '@/stores/patch'
import { useStorage } from '@vueuse/core'
import { useQueryCache } from '@pinia/colada'
import { streamAssistantResponse } from '@/composables/useAssistantStream'
import { useAssistantQuickActions } from '@/composables/assistant/useAssistantQuickActions'
import { PATCHES_KEY } from '@/composables/usePatchData'
import { useModal } from '@/composables/useModal'
import AppSegmentedControl from '@/components/ui/AppSegmentedControl.vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppCard from '@/components/ui/AppCard.vue'
import ApprovalCard from '@/components/assistant/ApprovalCard.vue'
import AiToolCallCard from '@/components/assistant/AiToolCallCard.vue'
import ActivityFeed from '@/components/assistant/ActivityFeed.vue'
import ChatMessageRenderer from '@/components/assistant/ChatMessageRenderer.vue'
import MotionGraphicModal from '@/components/assistant/MotionGraphicModal.vue'
import { assistantService } from '@/services/assistantService'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'
import type { ApprovalRequestPayload, DirectorAssistantSuggestion, DirectorAssistantResponse, DirectorAiAction, DirectorToolResult, AiActivityDto, ProactiveSuggestionDto } from '@/types/director-assistant'

const props = defineProps<{
  projectId: string
}>()

const emit = defineEmits<{
  'suggestion-applied': [{
    operationType: string
    operationVersion: number
    pluginKey: string | null
    payloadJson: string
  }]
}>()

const assistantStore = useAssistantStore()
const editorStore = useEditorStore()
const patchStore = usePatchStore()
const modal = useModal()

const isAsking = ref(false)
const prompt = ref('')
const chatAreaRef = ref<HTMLElement | null>(null)
const queryCache = useQueryCache()

// Composition mode (see docs/orchestrator/MIGRATION.md):
//  stepwise — agent builds the timeline patch; rendering is gated for review.
//  oneshot  — agent builds AND renders automatically.
const composeMode = useStorage<'stepwise' | 'oneshot'>('director-compose-mode', 'stepwise')
const composeModeOptions = [
  { value: 'stepwise', label: 'Stepwise', title: 'Agent builds the timeline; you review, then render' },
  { value: 'oneshot', label: 'One-shot', title: 'Agent builds and renders automatically' },
]

// The agent mutates the working patch server-side; refresh the patches query so
// the accumulated operations show up on the timeline (it derives from the patch).
function refreshTimelineFromPatch() {
  queryCache.invalidateQueries({ key: PATCHES_KEY(props.projectId) })
}

// AI actions are driven through the chat; the motion-graphic modal is the one
// surface still wired here (its loading indicator + generate handler).
const {
  isGeneratingMotionGraphic, motionGraphicModalOpen, triggerMotionGraphic,
} = useAssistantQuickActions(toRef(props, 'projectId'), prompt)

const emptyResponse = (): DirectorAssistantResponse => ({
  summary: '',
  answer: '',
  suggestedOperations: [],
  nextActions: [],
})

// ── Activity feed state ──
const activities = ref<AiActivityDto[]>([])
const suggestions = ref<ProactiveSuggestionDto[]>([])
const activityLogOpen = ref(false)
let activitiesPollTimer: ReturnType<typeof setInterval> | null = null
let suggestionsPollTimer: ReturnType<typeof setInterval> | null = null

async function fetchActivities() {
  try {
    activities.value = await assistantService.getActivities(props.projectId, 50)
  } catch {
    // silently ignore polling errors
  }
}

async function fetchSuggestions() {
  try {
    suggestions.value = await assistantService.getSuggestions(props.projectId)
  } catch {
    // silently ignore polling errors
  }
}

const autonomyLevel = computed(() => {
  // Simple heuristic: if there are any executing/thinking activities, consider autonomous
  return activities.value.some(
    (a) => a.activityType === 'thinking' || a.activityType === 'executing',
  )
    ? 'Autonomous'
    : 'Manual'
})

// The assistant store is a singleton shared across projects, so its chat
// entries must be reset and reloaded whenever the active project changes —
// otherwise messages from a previously opened project leak into the new one
// and history is never refreshed (it was only loaded on first mount).
watch(
  () => props.projectId,
  async (projectId, prevProjectId) => {
    if (prevProjectId && prevProjectId !== projectId) {
      assistantService.unregisterAutonomous(prevProjectId).catch(() => {})
    }
    assistantStore.clear()
    await assistantStore.loadHistory(projectId)
    await fetchActivities()
    await fetchSuggestions()
    assistantService.registerAutonomous(projectId).catch(() => {})
  },
  { immediate: true },
)

onMounted(() => {
  // Poll activities every 15s
  activitiesPollTimer = setInterval(fetchActivities, 15_000)
  // Poll suggestions every 30s
  suggestionsPollTimer = setInterval(fetchSuggestions, 30_000)
})

onUnmounted(() => {
  assistantService.unregisterAutonomous(props.projectId).catch(() => {})
  if (activitiesPollTimer) clearInterval(activitiesPollTimer)
  if (suggestionsPollTimer) clearInterval(suggestionsPollTimer)
})

// Auto-expand activity log when new activities arrive
watch(activities, (newActs, oldActs) => {
  if (newActs.length > (oldActs?.length ?? 0)) {
    activityLogOpen.value = true
  }
}, { deep: false })

async function handleSubmit() {
  if (!prompt.value.trim() || isAsking.value) return
  let text = prompt.value.trim()
  prompt.value = ''

  // Attach selected clip context if any clips are selected
  const selected = editorStore.selectedClipIds
  if (selected.length > 0) {
    const ctx = selected.length === 1
      ? `[Selected clip ID: ${selected[0]}]`
      : `[Selected clip IDs: ${selected.join(', ')}]`
    text = `${ctx} ${text}`
  }

  const userEntryId = crypto.randomUUID()
  const assistantEntryId = crypto.randomUUID()
  const now = new Date().toISOString()

  assistantStore.addEntry({
    id: userEntryId,
    projectId: props.projectId,
    role: 'user',
    prompt: text,
    response: null,
    error: null,
    createdAt: now,
  })

  assistantStore.addEntry({
    id: assistantEntryId,
    projectId: props.projectId,
    role: 'assistant',
    prompt: text,
    response: emptyResponse(),
    error: null,
    createdAt: now,
  })

  isAsking.value = true

  try {
    await streamAssistantResponse(props.projectId, text, {
      onToken(delta: string) {
        assistantStore.updateEntryResponse(assistantEntryId, {
          answer: (assistantStore.entries.find(e => e.id === assistantEntryId)?.response?.answer ?? '') + delta,
        })
      },
      onStatus(phase: string, tool?: string, _actionId?: string, status?: string) {
        if (phase === 'tool_call' && tool) {
          assistantStore.updateEntryResponse(assistantEntryId, {
            summary: `Using ${tool}...`,
          })
        }
        if (phase === 'tool_result' && tool && status) {
          assistantStore.updateEntryResponse(assistantEntryId, {
            summary: `${tool} ${status}`,
          })
          // Surface the agent's operations on the timeline as they land.
          refreshTimelineFromPatch()
        }
      },
      onApprovalRequested(approval: ApprovalRequestPayload) {
        assistantStore.addPendingApproval(approval)
        assistantStore.updateEntryResponse(assistantEntryId, {
          summary: `Waiting for approval: ${approval.tool}...`,
        })
        toast.info(`Approval needed: ${approval.tool}`)
      },
      onDone(summary: string, _usedTools: string[], toolResults?: DirectorToolResult[], actions?: DirectorAiAction[]) {
        assistantStore.updateEntryResponse(assistantEntryId, {
          summary,
          toolResults,
          actions,
        })
        // Final sync so the full accumulated patch is reflected on the timeline.
        refreshTimelineFromPatch()
      },
      onError(errorMsg: string) {
        assistantStore.updateEntryError(assistantEntryId, errorMsg)
        toast.error(errorMsg)
      },
    }, undefined, composeMode.value, patchStore.activeEditPatch?.patchId ?? null)
  } catch (e: unknown) {
    const msg = toError(e).message || 'Assistant query failed'
    assistantStore.updateEntryError(assistantEntryId, msg)
    toast.error(msg)
  } finally {
    isAsking.value = false
  }
}

function onInputKeydown(e: KeyboardEvent) {
  if (e.ctrlKey && e.key === 'Enter') {
    handleSubmit()
  }
}

function handleSuggestionApply(suggestion: DirectorAssistantSuggestion) {
  emit('suggestion-applied', {
    operationType: suggestion.operationType,
    operationVersion: suggestion.operationVersion,
    pluginKey: suggestion.pluginKey,
    payloadJson: suggestion.payloadJson,
  })
}

function handleNextAction(actionKey: string, previousPrompt: string) {
  switch (actionKey) {
    case 'retry':
    case 'ask_follow_up':
      prompt.value = previousPrompt
      handleSubmit()
      break
    case 'canvas_settings':
    case 'open_canvas_settings':
      modal.open('canvas-settings')
      break
    case 'open_execution':
    case 'show_execution':
      modal.open('execution-detail')
      break
    default:
      prompt.value = previousPrompt
      handleSubmit()
      break
  }
}

function handleRetry(promptText: string) {
  prompt.value = promptText
  handleSubmit()
}

onUpdated(() => {
  nextTick(() => {
    if (chatAreaRef.value) {
      chatAreaRef.value.scrollTop = chatAreaRef.value.scrollHeight
    }
  })
})
</script>

<template>
  <div class="flex flex-col h-full">
    <div class="flex items-center gap-2 px-3 py-2.5 border-b border-surface-border">
      <!-- Animated AI status indicator -->
      <span class="relative flex items-center justify-center w-[18px] h-[18px]">
        <!-- Idle dot -->
        <span
          v-if="!isAsking && autonomyLevel === 'Manual'"
          class="absolute w-2 h-2 rounded-full bg-accent/60 transition-all duration-300"
        />
        <!-- Sparkle animation when AI is working or autonomous -->
        <svg
          v-else
          class="absolute w-[18px] h-[18px] animate-sparkle-pulse"
          :class="isAsking ? 'text-accent' : 'text-purple-400'"
          viewBox="0 0 24 24"
          fill="currentColor"
        >
          <path d="M12 2l1.5 6.5L20 10l-6.5 1.5L12 18l-1.5-6.5L4 10l6.5-1.5z"/>
        </svg>
        <!-- Glow ring -->
        <span
          v-if="isAsking || autonomyLevel === 'Autonomous'"
          class="absolute inset-0 rounded-full animate-ping opacity-30"
          :class="isAsking ? 'bg-accent' : 'bg-purple-400'"
        />
      </span>
      <h2 class="m-0 text-xs font-bold tracking-[0.12em] uppercase font-display text-text-strong">
        Assistant
      </h2>
      <!-- Autonomy level badge -->
      <span
        v-if="autonomyLevel === 'Autonomous'"
        class="ml-1 text-[10px] font-medium text-purple-400 bg-purple-400/10 px-1.5 py-0.5 rounded"
      >
        Autonomous
      </span>
      <span
        v-if="assistantStore.hasPendingApprovals"
        class="ml-auto text-[10px] font-medium text-warning bg-warning/10 px-1.5 py-0.5 rounded"
      >
        {{ assistantStore.pendingApprovals.length }} pending
      </span>
    </div>

    <div ref="chatAreaRef" class="flex-1 overflow-y-auto px-3 py-3 scroll-smooth">
      <div v-if="assistantStore.chatHistory.length === 0" class="flex flex-col items-center justify-center h-full text-center px-6">
        <span class="w-10 h-10 text-surface-border/50 mb-4">
          <svg width="40" height="40" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.2">
            <path stroke-linecap="round" stroke-linejoin="round" d="M9.813 15.904L9 18.75l-.813-2.846a4.5 4.5 0 00-3.09-3.09L2.25 12l2.846-.813a4.5 4.5 0 003.09-3.09L9 5.25l.813 2.846a4.5 4.5 0 003.09 3.09L15.75 12l-2.846.813a4.5 4.5 0 00-3.09 3.09zM18.259 8.715L18 9.75l-.259-1.035a3.375 3.375 0 00-2.455-2.456L14.25 6l1.036-.259a3.375 3.375 0 002.455-2.456L18 2.25l.259 1.035a3.375 3.375 0 002.455 2.456L21.75 6l-1.036.259a3.375 3.375 0 00-2.455 2.456zM16.894 20.567L16.5 21.75l-.394-1.183a2.25 2.25 0 00-1.423-1.423L13.5 18.75l1.183-.394a2.25 2.25 0 001.423-1.423l.394-1.183.394 1.183a2.25 2.25 0 001.423 1.423l1.183.394-1.183.394a2.25 2.25 0 00-1.423 1.423z" />
          </svg>
        </span>
        <p class="m-0 text-text-muted text-sm leading-relaxed">
          Ask the AI for context-aware editing suggestions, render review, or next steps.
        </p>
      </div>

      <div v-else class="space-y-3">
        <div v-for="entry in assistantStore.chatHistory" :key="entry.id">
          <div v-if="entry.role === 'user'" class="flex flex-col items-end">
            <span class="text-[10px] text-text-muted mb-0.5 px-1">You</span>
            <div class="max-w-[80%] bg-accent/10 border border-accent/20 rounded-2xl rounded-br-md p-3">
              <p class="m-0 text-sm text-text-strong">{{ entry.prompt }}</p>
            </div>
          </div>

          <div v-else class="flex flex-col items-start w-full">
            <span class="text-[10px] text-text-muted mb-0.5 px-1">Assistant</span>

            <!-- Card message (montage plan, subtitles, etc.) -->
            <div v-if="entry.kind === 'card'" class="w-full">
              <ChatMessageRenderer
                :project-id="projectId"
                :payload-json="entry.payloadJson"
              />
            </div>

            <!-- Error -->
            <div v-else-if="entry.error" class="max-w-[85%] bg-danger/5 border border-danger/20 rounded-2xl rounded-bl-md p-3">
              <p class="m-0 text-sm text-danger">{{ entry.error }}</p>
              <AppButton variant="ghost" size="sm" class="mt-2" @click="handleRetry(entry.prompt)">
                Retry
              </AppButton>
            </div>

            <!-- Text response -->
            <div v-else-if="entry.response" class="max-w-[85%] bg-raise border border-surface-border rounded-2xl rounded-bl-md p-3 space-y-3">
              <p class="m-0 text-sm text-text-soft leading-relaxed">{{ entry.response.summary }}</p>
              <p v-if="entry.response.answer" class="m-0 text-sm text-text-strong leading-relaxed whitespace-pre-wrap">
                {{ entry.response.answer }}<span v-if="isAsking" class="inline-block w-[2px] h-[1.1em] bg-accent ml-0.5 align-text-bottom animate-pulse" />
              </p>
              <p v-else-if="isAsking" class="m-0 text-sm text-text-muted italic leading-relaxed">Thinking<span class="animate-pulse">...</span></p>

              <div v-if="entry.response.suggestedOperations.length > 0" class="space-y-2">
                <AppCard
                  v-for="(suggestion, idx) in entry.response.suggestedOperations"
                  :key="idx"
                  padding="sm"
                  variant="default"
                >
                  <div class="flex items-start justify-between gap-3">
                    <div class="min-w-0">
                      <p class="m-0 text-sm font-medium text-text-strong truncate">{{ suggestion.title }}</p>
                      <p class="m-0 text-xs text-text-muted mt-0.5 line-clamp-2">{{ suggestion.description }}</p>
                      <span class="inline-block mt-1.5 text-[10px] font-mono text-accent bg-accent/10 px-1.5 py-0.5 rounded">
                        {{ suggestion.operationType }}
                      </span>
                    </div>
                    <AppButton variant="primary" size="sm" class="shrink-0" @click="handleSuggestionApply(suggestion)">
                      Apply
                    </AppButton>
                  </div>
                </AppCard>
              </div>

              <div v-if="assistantStore.pendingApprovals.length > 0" class="space-y-2">
                <ApprovalCard
                  v-for="apr in assistantStore.pendingApprovals"
                  :key="apr.actionId"
                  :approval="apr"
                  @resolved="(actionId: string, _decision: string) => assistantStore.removePendingApproval(actionId)"
                />
              </div>

              <div v-if="entry.response.actions && entry.response.actions.length > 0" class="space-y-1.5">
                <AiToolCallCard
                  v-for="act in entry.response.actions"
                  :key="act.id"
                  :action="act"
                />
              </div>

              <div v-if="entry.response.nextActions.length > 0" class="flex flex-wrap gap-1.5">
                <AppButton
                  v-for="(action, idx) in entry.response.nextActions"
                  :key="idx"
                  variant="ghost"
                  size="sm"
                  @click="handleNextAction(action.actionKey, entry.prompt)"
                >
                  {{ action.title }}
                </AppButton>
              </div>
            </div>
          </div>
        </div>

      </div>
    </div>

    <!-- Activity feed (collapsible) -->
    <div v-if="activities.length > 0" class="border-t border-surface-border">
      <button
        class="flex items-center gap-1.5 w-full px-3 py-1.5 text-[10px] font-medium text-text-muted hover:text-text-strong transition-colors"
        @click="activityLogOpen = !activityLogOpen"
      >
        <svg
          width="10"
          height="10"
          viewBox="0 0 24 24"
          fill="none"
          stroke="currentColor"
          stroke-width="2.5"
          stroke-linecap="round"
          stroke-linejoin="round"
          class="transition-transform duration-200"
          :class="{ 'rotate-90': activityLogOpen }"
        >
          <polyline points="9 18 15 12 9 6"/>
        </svg>
        Activity Log
        <span class="text-[10px] font-mono text-text-muted/60 ml-auto">{{ activities.length }}</span>
      </button>
      <div v-show="activityLogOpen" class="border-t border-surface-border/50">
        <ActivityFeed
          :activities="activities"
          @review="(id: string) => toast.info(`Review requested: ${id}`)"
        />
      </div>
    </div>

    <div class="border-t border-surface-border pt-3 mt-3 px-3 pb-1">
      <!-- Motion graphic loading toast indicator -->
      <div v-if="isGeneratingMotionGraphic" class="mb-3 flex items-center gap-2.5 px-3 py-2.5 rounded-lg bg-violet-500/5 border border-violet-500/20">
        <span class="w-4 h-4 shrink-0">
          <svg class="animate-spin text-violet-400" viewBox="0 0 24 24" fill="none">
            <circle cx="12" cy="12" r="10" stroke="currentColor" stroke-width="2.5" stroke-dasharray="31.4" stroke-dashoffset="10"/>
          </svg>
        </span>
        <span class="text-xs text-violet-300">Generating motion graphic — writing Remotion code, rendering…</span>
      </div>

      <!-- Composition mode: stepwise (review before render) vs one-shot -->
      <div class="flex items-center justify-between gap-2 mb-2">
        <span class="text-[0.6rem] uppercase tracking-wider text-text-muted">Mode</span>
        <AppSegmentedControl
          :model-value="composeMode"
          :options="composeModeOptions"
          label="Composition mode"
          @update:model-value="(v: string) => composeMode = v as 'stepwise' | 'oneshot'"
        />
      </div>

      <!-- Input + send -->
      <div class="flex items-center gap-2">
        <input
          v-model="prompt"
          type="text"
          placeholder="Ask anything…"
          class="flex-1 rounded-lg bg-raise border border-surface-border px-3 py-2 text-sm text-text-strong placeholder:text-text-muted focus-visible:outline-accent/70 outline-none transition-colors duration-150"
          @keydown="onInputKeydown"
        />
        <AppButton
          variant="primary"
          size="sm"
          :disabled="!prompt.trim() || isAsking"
          :loading="isAsking"
          @click="handleSubmit"
        >
          Ask
        </AppButton>
      </div>

    </div>

    <!-- Motion Graphic Modal -->
    <MotionGraphicModal
      :open="motionGraphicModalOpen"
      :default-start-seconds="editorStore.playheadTime"
      @close="motionGraphicModalOpen = false"
      @generate="triggerMotionGraphic"
    />

    <!-- Proactive suggestions -->
    <div v-if="suggestions.length > 0 && autonomyLevel === 'Autonomous'" class="border-t border-surface-border/50 px-3 py-2 space-y-1.5">
      <p class="m-0 text-[10px] font-medium text-text-muted uppercase tracking-wider">Suggestions</p>
      <div
        v-for="sug in suggestions"
        :key="sug.id"
        class="flex items-start gap-2 rounded-lg bg-accent/5 border border-accent/15 p-2"
      >
        <span class="shrink-0 w-5 h-5 flex items-center justify-center text-accent">
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.8" stroke-linecap="round" stroke-linejoin="round">
            <path d="M9.663 17h4.673M12 3v1m6.364 1.636l-.707.707M21 12h-1M4 12H3m3.343-5.657l-.707-.707m2.828 9.9a5 5 0 117.072 0l-.548.547A3.374 3.374 0 0014 18.469V19a2 2 0 11-4 0v-.531c0-.895-.356-1.754-.988-2.386l-.548-.547z"/>
          </svg>
        </span>
        <div class="flex-1 min-w-0">
          <p class="m-0 text-xs font-medium text-text-strong truncate">{{ sug.title }}</p>
          <p class="m-0 text-[11px] text-text-muted line-clamp-2 mt-0.5">{{ sug.description }}</p>
          <!-- Confidence bar -->
          <div class="flex items-center gap-1.5 mt-1">
            <div class="flex-1 h-1 rounded-full bg-raise overflow-hidden">
              <div
                class="h-full rounded-full transition-all duration-500"
                :class="sug.confidence > 0.7 ? 'bg-success' : sug.confidence > 0.4 ? 'bg-warning' : 'bg-text-muted'"
                :style="{ width: `${Math.round(sug.confidence * 100)}%` }"
              />
            </div>
            <span class="text-[10px] font-mono text-text-muted tabular-nums">{{ Math.round(sug.confidence * 100) }}%</span>
          </div>
        </div>
        <AppButton variant="primary" size="sm" class="shrink-0">Execute</AppButton>
      </div>
    </div>
  </div>
</template>

<style scoped>
@keyframes shimmer {
  0% { background-position: -200% 0; }
  100% { background-position: 200% 0; }
}

@keyframes sparkle-pulse {
  0%, 100% {
    opacity: 0.6;
    transform: scale(0.85) rotate(0deg);
    filter: brightness(0.8);
  }
  50% {
    opacity: 1;
    transform: scale(1.15) rotate(180deg);
    filter: brightness(1.3) drop-shadow(0 0 4px currentColor);
  }
}

.animate-sparkle-pulse {
  animation: sparkle-pulse 1.8s ease-in-out infinite;
}

.shimmer {
  background: linear-gradient(
    90deg,
    rgba(255, 255, 255, 0.02) 25%,
    rgba(255, 255, 255, 0.08) 50%,
    rgba(255, 255, 255, 0.02) 75%
  );
  background-size: 200% 100%;
  animation: shimmer 1.6s ease-in-out infinite;
}
</style>
