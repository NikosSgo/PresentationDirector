import { useQuery, useMutation, useQueryCache } from '@pinia/colada'
import { executionService } from '@/services/executionService'

const EXECUTIONS_KEY = (projectId: string) => ['projects', projectId, 'executions'] as const

export function useExecutionsList(projectId: string) {
  return useQuery({
    key: EXECUTIONS_KEY(projectId),
    query: () => executionService.list(projectId),
  })
}

export function useCreateExecution(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (params: { patchId: string }) =>
      executionService.create(projectId, params),
    onSuccess: () => {
      cache.invalidateQueries({ key: EXECUTIONS_KEY(projectId) })
    },
  })
}

export function useRunReadyNodes(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (executionId: string) =>
      executionService.runReadyNodes(projectId, executionId),
    onSuccess: () => {
      cache.invalidateQueries({ key: EXECUTIONS_KEY(projectId) })
    },
  })
}

export function useRetryExecution(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (executionId: string) =>
      executionService.retry(projectId, executionId),
    onSuccess: () => {
      cache.invalidateQueries({ key: EXECUTIONS_KEY(projectId) })
    },
  })
}
