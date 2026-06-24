import { apiClient } from './apiClient'
import type { DirectorPatch, DirectorPatchOperation } from '@/types/director-patch'

export interface AddOperationPayload {
  operationType: string
  operationVersion: number
  pluginKey: string | null
  payloadJson: string
  outputs: string | null
}

// Patch operations are an ordered, append-only log: the server assigns each op a
// SortOrder from the patch's current size. Two in-flight mutations would both read
// the same size and collide on the unique (PatchId, SortOrder) index. We therefore
// serialize all patch-mutating calls through a single chain so they apply one at a
// time, in submission order. A failed call must not break the chain for the next one.
let patchMutationChain: Promise<unknown> = Promise.resolve()
function serializePatchMutation<T>(run: () => Promise<T>): Promise<T> {
  const result = patchMutationChain.then(run, run)
  patchMutationChain = result.then(() => undefined, () => undefined)
  return result
}

export const patchService = {
  list(projectId: string): Promise<DirectorPatch[]> {
    return apiClient.get<DirectorPatch[]>(`/api/director/projects/${projectId}/patches`)
  },

  create(projectId: string): Promise<DirectorPatch> {
    return serializePatchMutation(() =>
      apiClient.post<DirectorPatch>(`/api/director/projects/${projectId}/patches`, {}),
    )
  },

  addOperation(projectId: string, patchId: string, operation: AddOperationPayload): Promise<DirectorPatchOperation> {
    return serializePatchMutation(() =>
      apiClient.post<DirectorPatchOperation>(
        `/api/director/projects/${projectId}/patches/${patchId}/operations`,
        operation,
      ),
    )
  },

  removeOperation(projectId: string, patchId: string, patchOperationId: string): Promise<void> {
    return serializePatchMutation(() =>
      apiClient.del(`/api/director/projects/${projectId}/patches/${patchId}/operations/${patchOperationId}`),
    )
  },

  removeLastOperation(projectId: string, patchId: string): Promise<void> {
    return serializePatchMutation(() =>
      apiClient.del(`/api/director/projects/${projectId}/patches/${patchId}/operations/last`),
    )
  },

  submit(projectId: string, patchId: string): Promise<void> {
    return serializePatchMutation(() =>
      apiClient.post(`/api/director/projects/${projectId}/patches/${patchId}:submit`),
    )
  },
}
