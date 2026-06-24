import { useQuery, useMutation, useQueryCache } from '@pinia/colada'
import { patchService } from '@/services/patchService'
import type { AddOperationPayload } from '@/services/patchService'

export const PATCHES_KEY = (projectId: string) => ['projects', projectId, 'patches'] as const

export function usePatchesList(projectId: string) {
  return useQuery({
    key: PATCHES_KEY(projectId),
    query: () => patchService.list(projectId),
  })
}

export function useCreatePatch() {
  const cache = useQueryCache()
  return useMutation({
    mutation: (projectId: string) => patchService.create(projectId),
    onSuccess: (_data, projectId) => {
      cache.invalidateQueries({ key: PATCHES_KEY(projectId) })
    },
  })
}

export function useAddPatchOperation(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (params: { patchId: string; operation: AddOperationPayload }) =>
      patchService.addOperation(projectId, params.patchId, params.operation),
    onSuccess: () => {
      cache.invalidateQueries({ key: PATCHES_KEY(projectId) })
    },
  })
}

export function useRemovePatchOperation(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (params: { patchId: string; patchOperationId: string }) =>
      patchService.removeOperation(projectId, params.patchId, params.patchOperationId),
    onSuccess: () => {
      cache.invalidateQueries({ key: PATCHES_KEY(projectId) })
    },
  })
}

export function useRemoveLastPatchOperation(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (patchId: string) =>
      patchService.removeLastOperation(projectId, patchId),
    onSuccess: () => {
      cache.invalidateQueries({ key: PATCHES_KEY(projectId) })
    },
  })
}

export function useSubmitPatch(projectId: string) {
  const cache = useQueryCache()
  return useMutation({
    mutation: (patchId: string) => patchService.submit(projectId, patchId),
    onSuccess: () => {
      cache.invalidateQueries({ key: PATCHES_KEY(projectId) })
    },
  })
}
