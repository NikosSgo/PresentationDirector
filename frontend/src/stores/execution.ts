import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import type { DirectorExecution } from '@/types/director-execution'

export const useExecutionStore = defineStore('execution', () => {
  const selectedExecutionId = ref<string | null>(null)
  const executions = ref<DirectorExecution[]>([])

  function setExecutions(list: DirectorExecution[]) {
    executions.value = list
  }

  function selectExecution(id: string | null) {
    selectedExecutionId.value = id
  }

  const latestExecution = computed<DirectorExecution | null>(() => {
    const list = executions.value
    if (list.length === 0) return null
    return [...list].sort((a, b) =>
      b.attemptNumber - a.attemptNumber || b.updatedAt.localeCompare(a.updatedAt),
    )[0] ?? null
  })

  const latestSucceeded = computed<DirectorExecution | null>(() => {
    const list = executions.value
    return [...list]
      .filter((e) => e.status === 'succeeded' && e.artifacts.length > 0)
      .sort((a, b) => new Date(b.updatedAt).getTime() - new Date(a.updatedAt).getTime())[0] ?? null
  })

  const runningCount = computed(() =>
    executions.value.filter((e) => e.status === 'running').length,
  )

  const failedCount = computed(() =>
    executions.value.filter((e) => e.status === 'failed').length,
  )

  return {
    selectedExecutionId, executions,
    latestExecution, latestSucceeded,
    runningCount, failedCount,
    selectExecution, setExecutions,
  }
})
