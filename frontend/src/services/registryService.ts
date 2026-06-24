import { apiClient } from './apiClient'
import type {
  DirectorPlugin,
  DirectorRegistryOperation,
  LiveWorkerRegistration,
} from '@/types/director-plugin'

export const registryService = {
  listPlugins(): Promise<DirectorPlugin[]> {
    return apiClient.get<DirectorPlugin[]>('/api/director/registry/plugins')
  },

  getPlugin(pluginKey: string): Promise<DirectorPlugin> {
    return apiClient.get<DirectorPlugin>(`/api/director/registry/plugins/${pluginKey}`)
  },

  listOperations(pluginKey?: string): Promise<DirectorRegistryOperation[]> {
    const params = pluginKey ? `?pluginKey=${encodeURIComponent(pluginKey)}` : ''
    return apiClient.get<DirectorRegistryOperation[]>(`/api/director/registry/operations${params}`)
  },

  unregisterPlugin(pluginKey: string): Promise<null> {
    return apiClient.del<null>(`/api/director/registry/plugins/${pluginKey}`)
  },

  reloadPlugin(pluginKey: string): Promise<DirectorPlugin> {
    return apiClient.post<DirectorPlugin>(`/api/director/registry/plugins/${pluginKey}/reload`)
  },

  getLiveWorkers(): Promise<LiveWorkerRegistration[]> {
    return apiClient.get<LiveWorkerRegistration[]>('/api/director/registry/capabilities/workers')
  },

  validatePayload(
    operationType: string,
    version: number,
    pluginKey: string | null,
    payloadJson: string,
  ): Promise<{ isValid: boolean; errors: string[] }> {
    return apiClient.post('/api/director/registry/operations/validate', {
      operationType,
      version,
      pluginKey,
      payloadJson,
    })
  },
}
