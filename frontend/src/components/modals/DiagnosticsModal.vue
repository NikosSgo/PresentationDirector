<script setup lang="ts">
import { ref, computed, watch } from 'vue'
import { usePatchStore } from '@/stores/patch'
import { useExecutionStore } from '@/stores/execution'
import { useSignalREvent } from '@/signalr'
import type { DirectorPatch, DirectorPatchOperation } from '@/types/director-patch'
import type { DirectorExecution } from '@/types/director-execution'
import type { ExecutionActivityAppendedPayload } from '@/signalr/types'
import AppModal from '@/components/ui/AppModal.vue'
import AppBadge from '@/components/ui/AppBadge.vue'

const props = defineProps<{
  open: boolean
  projectId: string
}>()

const emit = defineEmits<{
  close: []
}>()

const patchStore = usePatchStore()
const executionStore = useExecutionStore()

const sortedPatches = computed(() => {
  const list = patchStore.patches
  const priority: Record<string, number> = { draft: 4, validated: 3, submitted: 2 }
  return [...list].sort((a: DirectorPatch, b: DirectorPatch) => {
    const pDiff = (priority[b.status] ?? 0) - (priority[a.status] ?? 0)
    if (pDiff !== 0) return pDiff
    return new Date(b.updatedAt).getTime() - new Date(a.updatedAt).getTime()
  })
})

const activePatch = computed<DirectorPatch | null>(() => sortedPatches.value[0] ?? null)

const activePatchOperations = computed<DirectorPatchOperation[]>(() => {
  if (!activePatch.value) return []
  return [...activePatch.value.operations].sort((a, b) => a.sortOrder - b.sortOrder)
})

const selectedOperation = ref<DirectorPatchOperation | null>(null)

watch(activePatch, (patch) => {
  if (patch && patch.operations.length > 0) {
    const sorted = [...patch.operations].sort((a, b) => a.sortOrder - b.sortOrder)
    selectedOperation.value = sorted[0]
  } else {
    selectedOperation.value = null
  }
}, { immediate: true })

function patchStatusVariant(status: DirectorPatch['status']): 'default' | 'success' | 'warning' | 'info' {
  switch (status) {
    case 'draft': return 'warning'
    case 'submitted': return 'info'
    case 'validated': return 'success'
    default: return 'default'
  }
}

function formatDate(iso: string): string {
  return new Date(iso).toLocaleString()
}

/** Maps activity category → Tailwind badge colour pair (bg/text). */
function categoryBadge(category: string): string {
  switch (category) {
    case 'system': return 'bg-blue-500/10 text-blue-400'
    case 'worker': return 'bg-green-500/10 text-green-400'
    case 'error': return 'bg-red-500/10 text-red-400'
    default: return 'bg-surface-border text-text-muted'
  }
}

function safeParse(json: string): Record<string, unknown> {
  try {
    return JSON.parse(json)
  } catch {
    return { _raw: json }
  }
}

const sortedExecutions = computed(() => {
  const list = executionStore.executions
  return [...list].sort(
    (a: DirectorExecution, b: DirectorExecution) =>
      new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime(),
  )
})

// ── Activity log (live, via SignalR) ──

const activities = ref<ExecutionActivityAppendedPayload[]>([])
const activeTab = ref<'operations' | 'executions' | 'activity'>('operations')

useSignalREvent('director.execution.activity.appended', (data) => {
  activities.value.unshift(data)
  // cap to 500 entries to avoid unbounded memory
  if (activities.value.length > 500) {
    activities.value.length = 500
  }
})
</script>

<template>
  <AppModal :open="open" title="Inspector Panel" @close="emit('close')">
    <div class="flex flex-col gap-3 min-h-[300px]">
      <!-- Tab bar -->
      <div class="flex gap-2 border-b border-surface-border pb-2">
        <button
          class="text-xs font-medium px-3 py-1 rounded-md transition-colors"
          :class="activeTab === 'operations'
            ? 'bg-accent/10 text-accent'
            : 'text-text-muted hover:text-text-strong'"
          @click="activeTab = 'operations'"
        >
          Operations
        </button>
        <button
          class="text-xs font-medium px-3 py-1 rounded-md transition-colors"
          :class="activeTab === 'executions'
            ? 'bg-accent/10 text-accent'
            : 'text-text-muted hover:text-text-strong'"
          @click="activeTab = 'executions'"
        >
          Executions
        </button>
        <button
          class="text-xs font-medium px-3 py-1 rounded-md transition-colors"
          :class="activeTab === 'activity'
            ? 'bg-accent/10 text-accent'
            : 'text-text-muted hover:text-text-strong'"
          @click="activeTab = 'activity'"
        >
          Activity
        </button>
      </div>

      <!-- Operations tab -->
      <template v-if="activeTab === 'operations'">
        <div v-if="sortedPatches.length === 0" class="flex items-center justify-center flex-1">
          <p class="text-sm text-text-muted">No patches for this project</p>
        </div>

        <template v-else>
          <!-- Patch list -->
          <div class="flex flex-wrap gap-2">
            <button
              v-for="patch in sortedPatches"
              :key="patch.patchId"
              class="text-xs px-2.5 py-1.5 rounded-md border transition-colors"
              :class="activePatch?.patchId === patch.patchId
                ? 'border-accent bg-accent/10 text-accent'
                : 'border-surface-border text-text-muted hover:border-accent/30'"
              @click="/* view patch detail */ null"
            >
              {{ patch.status }}
              <span class="ml-1 opacity-60">#{{ patch.patchId.slice(0, 6) }}</span>
            </button>
          </div>

          <!-- Active patch info -->
          <div v-if="activePatch" class="text-xs text-text-muted space-y-0.5">
            <div>Patch ID: <code class="text-text-soft">{{ activePatch.patchId }}</code></div>
            <div>Status: <AppBadge :variant="patchStatusVariant(activePatch.status)" size="sm">{{ activePatch.status }}</AppBadge></div>
            <div>Updated: {{ formatDate(activePatch.updatedAt) }}</div>
            <div>Operations: {{ activePatch.operations.length }}</div>
          </div>

          <!-- Operations list -->
          <div v-if="activePatchOperations.length > 0" class="flex-1 min-h-0 overflow-y-auto space-y-1.5">
            <div
              v-for="op in activePatchOperations"
              :key="op.patchOperationId"
              class="text-xs px-2.5 py-2 rounded-lg border cursor-pointer transition-colors"
              :class="selectedOperation?.patchOperationId === op.patchOperationId
                ? 'border-accent/40 bg-accent/[0.04]'
                : 'border-surface-border hover:border-accent/20'"
              @click="selectedOperation = op"
            >
              <div class="flex items-center justify-between gap-2">
                <span class="font-medium text-text-strong font-mono">{{ op.operationType }}</span>
                <span class="text-text-muted">#{{ op.sortOrder }}</span>
              </div>
              <div class="text-text-muted mt-0.5 truncate">{{ op.payloadJson }}</div>
            </div>
          </div>

          <!-- Selected operation detail -->
          <div v-if="selectedOperation" class="border-t border-surface-border pt-2 mt-1">
            <div class="text-[0.6rem] font-semibold uppercase tracking-widest text-text-muted mb-1.5">Payload</div>
            <pre class="text-[0.6rem] text-text-soft font-mono bg-sink rounded-lg p-2 overflow-x-auto max-h-[200px]">{{ JSON.stringify(safeParse(selectedOperation.payloadJson), null, 2) }}</pre>
          </div>
        </template>
      </template>

      <!-- Executions tab -->
      <template v-if="activeTab === 'executions'">
        <div v-if="sortedExecutions.length === 0" class="flex items-center justify-center flex-1">
          <p class="text-sm text-text-muted">No executions yet</p>
        </div>

        <div v-else class="flex-1 min-h-0 overflow-y-auto space-y-2">
          <div
            v-for="exec in sortedExecutions"
            :key="exec.executionId"
            class="text-xs px-3 py-2 rounded-lg border border-surface-border space-y-1"
          >
            <div class="flex items-center justify-between gap-2">
              <span class="font-medium text-text-strong">Attempt #{{ exec.attemptNumber }}</span>
              <AppBadge size="sm" :variant="exec.status === 'succeeded' ? 'success' : exec.status === 'failed' ? 'danger' : exec.status === 'running' ? 'warning' : 'default'">
                {{ exec.status }}
              </AppBadge>
            </div>
            <div v-if="exec.errorSummary" class="text-danger mt-1">{{ exec.errorSummary }}</div>
            <div class="text-text-muted">{{ formatDate(exec.createdAt) }}</div>
          </div>
        </div>
      </template>

      <!-- Activity tab -->
      <template v-if="activeTab === 'activity'">
        <div v-if="activities.length === 0" class="flex items-center justify-center flex-1">
          <p class="text-sm text-text-muted">No activity yet</p>
        </div>

        <div v-else class="flex-1 min-h-0 overflow-y-auto space-y-1">
          <div
            v-for="act in activities"
            :key="act.activityId"
            class="text-xs px-2.5 py-2 rounded-lg border border-surface-border"
          >
            <div class="flex items-center justify-between gap-2">
              <span class="text-text-muted">{{ formatDate(act.createdAt) }}</span>
              <span class="px-1.5 py-0.5 rounded text-[0.55rem] font-semibold uppercase tracking-wider"
                :class="categoryBadge(act.category)"
              >{{ act.category }}</span>
            </div>
            <div class="mt-0.5 text-text-strong">{{ act.message }}</div>
            <div class="mt-0.5 text-text-muted font-mono text-[0.55rem]">
              exec: {{ act.executionId.slice(0, 8) }}
              <template v-if="act.executionNodeId">· node: {{ act.executionNodeId.slice(0, 8) }}</template>
            </div>
          </div>
        </div>
      </template>
    </div>
  </AppModal>
</template>
