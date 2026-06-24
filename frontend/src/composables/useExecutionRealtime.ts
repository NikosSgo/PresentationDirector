import { getActivePinia } from 'pinia'
import { toValue, type MaybeRefOrGetter } from 'vue'
import { useSignalREvent } from '@/signalr'
import { useExecutionStore } from '@/stores/execution'
import type { DirectorExecution, DirectorExecutionNode } from '@/types/director-execution'

/**
 * Wires typed SignalR execution events into the execution store, and calls
 * `onActivity` (debounced) when DB-polled activities arrive as a heartbeat to
 * refetch authoritative state. Extracted from DirectorEditorPage.
 *
 * See docs/refactor/04-code-architecture.md.
 */
export function useExecutionRealtime(
  projectId: MaybeRefOrGetter<string>,
  onActivity: () => void,
) {
  const pinia = getActivePinia()!

  useSignalREvent('director.execution.status.changed', (data) => {
    const store = useExecutionStore(pinia)
    const execs = [...store.executions]
    const idx = execs.findIndex((e) => e.executionId === data.executionId)
    if (idx >= 0) {
      execs[idx] = {
        ...execs[idx],
        status: data.status.toLowerCase() as DirectorExecution['status'],
        progress: data.progress,
        errorSummary: data.errorSummary,
      }
      store.setExecutions(execs)
    } else {
      execs.push({
        executionId: data.executionId,
        projectId: toValue(projectId),
        patchId: '',
        retryOfExecutionId: null,
        attemptNumber: 1,
        status: data.status.toLowerCase() as DirectorExecution['status'],
        progress: data.progress,
        errorSummary: data.errorSummary ?? null,
        submittedByUserId: null,
        nodes: [],
        artifacts: [],
        createdAt: new Date().toISOString(),
        updatedAt: new Date().toISOString(),
      })
      store.setExecutions(execs)
    }
  })

  useSignalREvent('director.execution.node.status.changed', (data) => {
    const store = useExecutionStore(pinia)
    const execs = [...store.executions]
    const execIdx = execs.findIndex((e) => e.executionId === data.executionId)
    if (execIdx < 0) return

    const execution = { ...execs[execIdx] }
    execution.nodes = execution.nodes.map((n) =>
      n.nodeId === data.nodeId
        ? { ...n, status: data.status.toLowerCase() as DirectorExecutionNode['status'], progress: data.progress, errorMessage: data.errorMessage ?? n.errorMessage }
        : n,
    )
    if (execution.nodes.length > 0) {
      execution.progress = Math.round(execution.nodes.reduce((sum, n) => sum + n.progress, 0) / execution.nodes.length)
    }
    execs[execIdx] = execution
    store.setExecutions(execs)
  })

  useSignalREvent('director.execution.node.progress', (data) => {
    const store = useExecutionStore(pinia)
    const execs = [...store.executions]
    const execIdx = execs.findIndex((e) => e.executionId === data.executionId)
    if (execIdx < 0) return

    const execution = { ...execs[execIdx] }
    execution.nodes = execution.nodes.map((n) =>
      n.nodeId === data.nodeId ? { ...n, progress: data.progress } : n,
    )
    if (execution.nodes.length > 0) {
      execution.progress = Math.round(execution.nodes.reduce((sum, n) => sum + n.progress, 0) / execution.nodes.length)
    }
    execs[execIdx] = execution
    store.setExecutions(execs)
  })

  // Safety net: activity.appended arrives reliably (DB polling) — use as a
  // debounced heartbeat to refresh authoritative execution state.
  let activityDebounce: ReturnType<typeof setTimeout> | null = null
  useSignalREvent('director.execution.activity.appended', () => {
    if (activityDebounce) clearTimeout(activityDebounce)
    activityDebounce = setTimeout(() => onActivity(), 1500)
  })
}
