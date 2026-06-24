import { apiClient } from './apiClient'
import type { DirectorProject, DirectorAsset } from '@/types/director-project'

// Blob URL cache for auth-protected assets — video elements can't set Bearer headers,
// so we download via apiClient (which includes the token) and create object URLs.
const assetBlobUrlCache = new Map<string, string>()

export const projectService = {
  list(): Promise<DirectorProject[]> {
    return apiClient.get<DirectorProject[]>('/api/director/projects')
  },

  get(projectId: string): Promise<DirectorProject> {
    return apiClient.get<DirectorProject>(`/api/director/projects/${projectId}`)
  },

  create(name: string, description?: string, canvasWidth = 1920, canvasHeight = 1080, frameRate = 30): Promise<DirectorProject> {
    return apiClient.post<DirectorProject>('/api/director/projects', { name, description, canvasWidth, canvasHeight, frameRate })
  },

  updateCanvas(projectId: string, canvasWidth: number, canvasHeight: number, frameRate: number): Promise<void> {
    return apiClient.patch(`/api/director/projects/${projectId}/canvas`, {
      canvasWidth, canvasHeight, frameRate
    })
  },

  uploadAsset(
    projectId: string,
    file: File,
    opts?: { onProgress?: (fraction: number) => void; signal?: AbortSignal },
  ): Promise<DirectorAsset> {
    const formData = new FormData()
    formData.append('file', file)
    return apiClient.uploadProgress<DirectorAsset>(`/api/director/projects/${projectId}/assets`, formData, opts)
  },

  listAssets(projectId: string): Promise<DirectorAsset[]> {
    return apiClient.get<DirectorAsset[]>(`/api/director/projects/${projectId}/assets`)
  },

  renameAsset(projectId: string, assetId: string, name: string): Promise<void> {
    return apiClient.patch(`/api/director/projects/${projectId}/assets/${assetId}`, { name })
  },

  archiveAsset(projectId: string, assetId: string): Promise<void> {
    return apiClient.post(`/api/director/projects/${projectId}/assets/${assetId}:archive`)
  },

  replaceAsset(projectId: string, assetId: string, file: File): Promise<void> {
    this.revokeAssetBlobUrl(projectId, assetId)
    const formData = new FormData()
    formData.append('file', file)
    return apiClient.uploadProgress(`/api/director/projects/${projectId}/assets/${assetId}/file`, formData, undefined)
      .then(() => undefined)
  },

  setAssetTags(projectId: string, assetId: string, tags: string[]): Promise<void> {
    return apiClient.put(`/api/director/projects/${projectId}/assets/${assetId}/tags`, { tags })
  },

  importFromUrl(projectId: string, url: string, name?: string): Promise<{ assetId: string }> {
    return apiClient.post(`/api/director/projects/${projectId}/assets:import-from-url`, { url, name })
  },

  retryAssetProbe(projectId: string, assetId: string): Promise<void> {
    return apiClient.post(`/api/director/projects/${projectId}/assets/${assetId}:retry-probe`)
  },

  deleteAsset(projectId: string, assetId: string): Promise<void> {
    this.revokeAssetBlobUrl(projectId, assetId)
    return apiClient.del(`/api/director/projects/${projectId}/assets/${assetId}`)
  },

  getAssetUrl(_projectId: string, _assetId: string): string {
    throw new Error('Use downloadAsset() instead — direct URL bypasses auth')
  },

  async downloadAsset(projectId: string, assetId: string): Promise<Blob> {
    return apiClient.download(`/api/director/projects/${projectId}/assets/${assetId}`)
  },

  /** Sync lookup: returns cached blob URL or null. Used by the video pool's getOrCreate. */
  getAssetDownloadUrl(projectId: string, assetId: string): string | null {
    return assetBlobUrlCache.get(`${projectId}:${assetId}`) ?? null
  },

  /**
   * Async: download asset with auth headers, create a blob URL, cache it.
   * Call during pre-warming BEFORE composite rendering starts.
   */
  async getAssetBlobUrl(projectId: string, assetId: string): Promise<string | null> {
    const key = `${projectId}:${assetId}`
    const cached = assetBlobUrlCache.get(key)
    if (cached) return cached

    try {
      const blob = await this.downloadAsset(projectId, assetId)
      const url = URL.createObjectURL(blob)
      assetBlobUrlCache.set(key, url)
      return url
    } catch {
      return null
    }
  },

  /**
   * Download a server-generated derivative (poster/sprite/peaks) with auth and
   * cache a blob URL. Returns null when the derivative isn't available yet —
   * callers fall back to client-side generation (plan 06 #7).
   */
  async getDerivativeBlobUrl(projectId: string, assetId: string, kind: 'poster' | 'sprite' | 'peaks'): Promise<string | null> {
    const key = `${projectId}:${assetId}:${kind}`
    const cached = assetBlobUrlCache.get(key)
    if (cached) return cached
    try {
      const blob = await apiClient.download(`/api/director/projects/${projectId}/assets/${assetId}/derivative/${kind}`)
      const url = URL.createObjectURL(blob)
      assetBlobUrlCache.set(key, url)
      return url
    } catch {
      return null
    }
  },

  /** Fetch precomputed audio peaks (normalised 0..1). Null if not generated yet. */
  async getPeaks(projectId: string, assetId: string): Promise<number[] | null> {
    try {
      const blob = await apiClient.download(`/api/director/projects/${projectId}/assets/${assetId}/derivative/peaks`)
      const text = await blob.text()
      const arr = JSON.parse(text)
      return Array.isArray(arr) ? arr : null
    } catch {
      return null
    }
  },

  /** Revoke a single cached blob URL. Call when an asset is removed. */
  revokeAssetBlobUrl(projectId: string, assetId: string): void {
    // Revoke the asset itself plus any derivative variants (poster/sprite/peaks).
    const prefix = `${projectId}:${assetId}`
    for (const [key, url] of [...assetBlobUrlCache.entries()]) {
      if (key === prefix || key.startsWith(`${prefix}:`)) {
        URL.revokeObjectURL(url)
        assetBlobUrlCache.delete(key)
      }
    }
  },

  /** Revoke all cached blob URLs. Call on unmount. */
  clearAssetBlobUrlCache(): void {
    for (const url of assetBlobUrlCache.values()) {
      URL.revokeObjectURL(url)
    }
    assetBlobUrlCache.clear()
  },
}
