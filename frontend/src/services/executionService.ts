import { apiClient } from './apiClient'
import type { DirectorExecution } from '@/types/director-execution'

export const executionService = {
  list(projectId: string): Promise<DirectorExecution[]> {
    return apiClient.get<DirectorExecution[]>(`/api/director/projects/${projectId}/executions`)
  },

  get(projectId: string, executionId: string): Promise<DirectorExecution> {
    return apiClient.get<DirectorExecution>(`/api/director/projects/${projectId}/executions/${executionId}`)
  },

  create(projectId: string, body: { patchId: string }): Promise<DirectorExecution> {
    return apiClient.post<DirectorExecution>(`/api/director/projects/${projectId}/executions`, body)
  },

  runReadyNodes(projectId: string, executionId: string): Promise<void> {
    return apiClient.post(`/api/director/projects/${projectId}/executions/${executionId}:run-ready`)
  },

  retry(projectId: string, executionId: string): Promise<DirectorExecution> {
    return apiClient.post<DirectorExecution>(`/api/director/projects/${projectId}/executions/${executionId}:retry`)
  },

  downloadArtifact(projectId: string, executionId: string, artifactId: string): Promise<Blob> {
    return apiClient.download(`/api/director/projects/${projectId}/executions/${executionId}/artifacts/${artifactId}`)
  },

  promoteArtifact(projectId: string, executionId: string, artifactId: string): Promise<{ assetId: string }> {
    return apiClient.post<{ assetId: string }>(
      `/api/director/projects/${projectId}/executions/${executionId}/artifacts/${artifactId}:promote`,
    )
  },
}
