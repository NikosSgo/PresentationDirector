<script setup lang="ts">
import { ref, computed } from 'vue'
import { useExecutionStore } from '@/stores/execution'
import { useCreateExecution, useRunReadyNodes, useRetryExecution } from '@/composables/useExecutionData'
import { injectSignalR } from '@/signalr'
import { useSubmitPatch } from '@/composables/usePatchData'
import type { DirectorExecution, DirectorExecutionNode, DirectorArtifact } from '@/types/director-execution'
import type { DirectorPatch } from '@/types/director-patch'
import AppBadge from '@/components/ui/AppBadge.vue'
import AppButton from '@/components/ui/AppButton.vue'
import AppIconButton from '@/components/ui/AppIconButton.vue'
import PluginResultRenderer from '@/components/plugins/PluginResultRenderer.vue'
import { toast } from 'vue-sonner'
import { toError } from '@/utils/toError'

const props = defineProps<{
  projectId: string
  activePatch: DirectorPatch | null
}>()

const executionStore = useExecutionStore()
const signalR = injectSignalR()

// The render action + executions list used to live in a tall always-on panel at
// the bottom of the editor. It's now a compact trigger (Render button + a toggle
// that opens a slide-up drawer with the same list), so the timeline keeps the room.
const drawerOpen = ref(false)
const expandedExecutionId = ref<string | null>(null)

const { mutateAsync: createExecution, asyncStatus: createStatus } = useCreateExecution(props.projectId)
const { mutateAsync: runReadyNodes, asyncStatus: runStatus } = useRunReadyNodes(props.projectId)
const { mutateAsync: retryExecution, asyncStatus: retryStatus } = useRetryExecution(props.projectId)
const { mutateAsync: submitPatch, asyncStatus: submitStatus } = useSubmitPatch(props.projectId)

const isBusy = computed(() =>
  submitStatus.value === 'loading' || createStatus.value === 'loading' ||
  runStatus.value === 'loading' || retryStatus.value === 'loading',
)

const sortedExecutions = computed(() => {
  const list = executionStore.executions
  return [...list].sort(
    (a: DirectorExecution, b: DirectorExecution) =>
      new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime(),
  )
})

function execStatusVariant(status: DirectorExecution['status']): 'default' | 'success' | 'warning' | 'danger' | 'info' {
  switch (status) {
    case 'planned': return 'default'
    case 'running': return 'warning'
    case 'succeeded': return 'success'
    case 'failed': return 'danger'
    case 'canceled': return 'default'
  }
}

function nodeStatusVariant(status: DirectorExecutionNode['status']): 'default' | 'success' | 'warning' | 'danger' | 'info' {
  switch (status) {
    case 'pending': return 'default'
    case 'running': return 'warning'
    case 'succeeded': return 'success'
    case 'failed': return 'danger'
    case 'skipped': return 'info'
  }
}

function formatDate(iso: string): string {
  return new Date(iso).toLocaleString()
}

async function handleRenderPreview() {
  if (!props.activePatch) {
    toast.error('No active edit patch to render')
    return
  }
  try {
    if (props.activePatch.status === 'draft') {
      await submitPatch(props.activePatch.patchId)
    }
    const exec = await createExecution({ patchId: props.activePatch.patchId })
    signalR.joinExecution(exec.executionId)
    await runReadyNodes(exec.executionId)
    toast.success('Render started')
  } catch (e: unknown) {
    const body = (e as { body?: string }).body
    const detail = body ? ` (${body})` : (toError(e).message || 'Render failed')
    toast.error(detail.substring(0, 200))
  }
}

async function handleRunReady(executionId: string) {
  try {
    signalR.joinExecution(executionId)
    await runReadyNodes(executionId)
    toast.success('Nodes started')
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Failed to run nodes')
  }
}

async function handleRetry(executionId: string) {
  try {
    await retryExecution(executionId)
    toast.success('Retry initiated')
  } catch (e: unknown) {
    toast.error(toError(e).message || 'Retry failed')
  }
}

function toggleExpand(executionId: string) {
  expandedExecutionId.value =
    expandedExecutionId.value === executionId ? null : executionId
}
</script>

<template>
  <!-- Compact trigger (lives in the topbar): Render + drawer toggle -->
  <div class="flex items-center gap-1.5">
    <AppButton
      variant="primary"
      size="sm"
      :loading="isBusy"
      :disabled="!activePatch"
      @click="handleRenderPreview"
    >
      Render Preview
    </AppButton>

    <div class="relative">
      <AppIconButton
        label="Executions"
        :active="drawerOpen"
        @click="drawerOpen = !drawerOpen"
      >
        <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <rect x="3" y="3" width="18" height="18" rx="2" />
          <path d="M3 15h18" />
        </svg>
      </AppIconButton>
      <!-- Count / activity badge -->
      <span
        v-if="executionStore.runningCount > 0"
        class="absolute -top-1 -right-1 w-2.5 h-2.5 rounded-full bg-accent ring-2 ring-surface-2 animate-pulse"
        title="Running"
      />
      <span
        v-else-if="executionStore.failedCount > 0"
        class="absolute -top-1 -right-1 w-2.5 h-2.5 rounded-full bg-danger ring-2 ring-surface-2"
        title="Failed"
      />
      <span
        v-else-if="sortedExecutions.length > 0"
        class="absolute -top-1.5 -right-1.5 min-w-[1rem] h-4 px-1 rounded-full bg-raise border border-surface-border text-[0.55rem] font-bold leading-none flex items-center justify-center text-text-muted"
      >
        {{ sortedExecutions.length }}
      </span>
    </div>
  </div>

  <!-- Slide-up drawer with the executions list -->
  <Teleport to="body">
    <Transition name="drawer-fade">
      <div
        v-if="drawerOpen"
        class="fixed inset-0 z-50 bg-black/40"
        @click="drawerOpen = false"
      />
    </Transition>
    <Transition name="drawer-slide">
      <div
        v-if="drawerOpen"
        class="fixed inset-x-0 bottom-0 z-50 max-h-[55vh] flex flex-col rounded-t-xl border-t border-x border-surface-border bg-surface-overlay shadow-2xl"
      >
        <!-- Drawer header -->
        <div class="flex items-center justify-between px-4 py-2.5 border-b border-surface-border shrink-0">
          <div class="flex items-center gap-2">
            <span class="text-[0.65rem] font-bold tracking-[0.18em] uppercase text-accent">Executions</span>
            <span class="text-xs text-text-muted">({{ sortedExecutions.length }})</span>
            <span v-if="executionStore.runningCount > 0" class="flex items-center gap-1 text-xs text-accent">
              <span class="w-1.5 h-1.5 rounded-full bg-accent animate-pulse" />
              {{ executionStore.runningCount }} running
            </span>
            <span v-if="executionStore.failedCount > 0" class="text-xs text-danger">· {{ executionStore.failedCount }} failed</span>
          </div>
          <div class="flex items-center gap-1.5">
            <AppButton
              variant="primary"
              size="sm"
              :loading="isBusy"
              :disabled="!activePatch"
              @click="handleRenderPreview"
            >
              Render Preview
            </AppButton>
            <AppIconButton label="Close executions" variant="subtle" size="sm" @click="drawerOpen = false">
              <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
                <line x1="18" y1="6" x2="6" y2="18" />
                <line x1="6" y1="6" x2="18" y2="18" />
              </svg>
            </AppIconButton>
          </div>
        </div>

        <!-- Drawer body -->
        <div class="min-h-0 overflow-y-auto">
          <div v-if="sortedExecutions.length === 0" class="flex items-center justify-center py-8">
            <div class="text-center">
              <p class="text-sm text-text-muted">No executions yet</p>
              <p class="text-xs text-text-muted mt-1">Create a patch and click "Render Preview" to start.</p>
            </div>
          </div>

          <div v-else class="divide-y divide-surface-border">
          <div
            v-for="exec in sortedExecutions"
            :key="exec.executionId"
            class="px-4 py-3 space-y-2"
            :class="{ 'bg-accent/[0.03]': exec.status === 'running' }"
          >
            <!-- Execution header -->
            <div class="flex items-center justify-between gap-3">
              <div class="flex items-center gap-2 min-w-0">
                <span class="text-xs font-medium text-text-strong shrink-0">
                  Attempt #{{ exec.attemptNumber }}
                </span>
                <AppBadge :variant="execStatusVariant(exec.status)" size="sm">
                  {{ exec.status }}
                </AppBadge>
                <span v-if="exec.status === 'running'" class="w-1.5 h-1.5 rounded-full bg-accent animate-pulse shrink-0" />
              </div>
              <div class="flex items-center gap-1 shrink-0">
                <AppButton
                  v-if="exec.status === 'planned'"
                  variant="ghost"
                  size="sm"
                  :loading="runStatus === 'loading'"
                  @click="handleRunReady(exec.executionId)"
                >
                  Run
                </AppButton>
                <AppButton
                  v-if="exec.status === 'failed'"
                  variant="ghost"
                  size="sm"
                  :loading="retryStatus === 'loading'"
                  @click="handleRetry(exec.executionId)"
                >
                  Retry
                </AppButton>
                <button
                  class="w-4 h-4 text-text-muted transition-transform duration-150"
                  :class="{ 'rotate-90': expandedExecutionId === exec.executionId }"
                  @click="toggleExpand(exec.executionId)"
                >
                  <svg width="16" height="16" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2">
                    <path d="M6 4l4 4-4 4" />
                  </svg>
                </button>
              </div>
            </div>

            <!-- Progress bar -->
            <div class="w-full h-1.5 bg-accent/20 rounded-full overflow-hidden">
              <div
                class="h-full rounded-full transition-all duration-700"
                :class="exec.status === 'failed' ? 'bg-danger' : exec.status === 'succeeded' ? 'bg-success' : 'bg-accent'"
                :style="{ width: exec.progress + '%' }"
              />
            </div>

            <!-- Error summary -->
            <div v-if="exec.errorSummary" class="text-xs text-danger bg-danger/10 px-2.5 py-1.5 rounded-md">
              {{ exec.errorSummary }}
            </div>

            <!-- Expanded details -->
            <Transition name="collapse">
              <div v-if="expandedExecutionId === exec.executionId" class="space-y-3 pt-1">
                <div v-if="exec.nodes.length > 0">
                  <div class="text-[0.6rem] font-semibold uppercase tracking-widest text-text-muted mb-1.5">
                    Nodes ({{ exec.nodes.length }})
                  </div>
                  <div class="space-y-1">
                    <div
                      v-for="node in exec.nodes"
                      :key="node.nodeId"
                      class="flex items-center gap-2 px-2.5 py-1.5 rounded-lg bg-sink"
                    >
                      <span class="text-[0.65rem] text-text-soft font-mono truncate min-w-0 flex-1">
                        {{ node.operationType }}
                      </span>
                      <AppBadge :variant="nodeStatusVariant(node.status)" size="sm">
                        {{ node.status }}
                      </AppBadge>
                      <span v-if="node.phase" class="text-[0.55rem] text-text-muted uppercase tracking-wider shrink-0">
                        {{ node.phase }}
                      </span>
                      <span class="text-[0.6rem] text-text-muted w-8 text-right shrink-0">
                        {{ node.progress }}%
                      </span>
                      <div class="w-12 h-1 bg-accent/20 rounded-full overflow-hidden shrink-0">
                        <div
                          class="h-full rounded-full transition-all"
                          :class="node.status === 'failed' ? 'bg-danger' : node.status === 'succeeded' ? 'bg-success' : 'bg-accent'"
                          :style="{ width: node.progress + '%' }"
                        />
                      </div>
                    </div>
                  </div>
                </div>

                <!-- Artifacts -->
                <div v-if="exec.artifacts.length > 0">
                  <div class="text-[0.6rem] font-semibold uppercase tracking-widest text-text-muted mb-1.5">
                    Artifacts ({{ exec.artifacts.length }})
                  </div>
                  <div class="flex flex-wrap gap-1.5">
                    <div
                      v-for="art in exec.artifacts"
                      :key="art.artifactId"
                      class="flex flex-col gap-1.5 px-2.5 py-2 rounded-md bg-raise border border-surface-border min-w-[160px]"
                    >
                      <div class="flex items-center gap-1.5">
                        <span class="w-3 h-3 text-success shrink-0">
                          <svg width="12" height="12" viewBox="0 0 16 16" fill="none" stroke="currentColor" stroke-width="2">
                            <path d="M13 2H3a1 1 0 00-1 1v10a1 1 0 001 1h10a1 1 0 001-1V3a1 1 0 00-1-1z" />
                            <path d="M4 8l2.5 2.5L12 5" />
                          </svg>
                        </span>
                        <span class="text-[0.65rem] text-text-soft truncate">{{ art.name || art.kind }}</span>
                        <span class="text-[0.55rem] text-text-muted ml-auto uppercase tracking-wider">{{ art.kind }}</span>
                      </div>
                      <PluginResultRenderer :artifact="art" />
                    </div>
                  </div>
                </div>

                <div class="text-[0.6rem] text-text-muted">
                  Created: {{ formatDate(exec.createdAt) }}
                </div>
              </div>
            </Transition>
          </div>
          </div>
        </div>
      </div>
    </Transition>
  </Teleport>
</template>

<style scoped>
/* Backdrop fade */
.drawer-fade-enter-active,
.drawer-fade-leave-active {
  transition: opacity 0.2s ease;
}
.drawer-fade-enter-from,
.drawer-fade-leave-to {
  opacity: 0;
}

/* Panel slide-up */
.drawer-slide-enter-active,
.drawer-slide-leave-active {
  transition: transform 0.22s cubic-bezier(0.32, 0.72, 0, 1), opacity 0.22s ease;
}
.drawer-slide-enter-from,
.drawer-slide-leave-to {
  transform: translateY(100%);
  opacity: 0.6;
}

.collapse-enter-active,
.collapse-leave-active {
  transition: opacity 0.15s ease;
}
.collapse-enter-from,
.collapse-leave-to {
  opacity: 0;
}
</style>
