import { useQuery, useMutation, useQueryCache } from '@pinia/colada'
import { projectService } from '@/services/projectService'
import type { DirectorProject, DirectorAsset } from '@/types/director-project'

const PROJECTS_KEY = ['projects'] as const
const PROJECT_KEY = (id: string) => ['projects', id] as const
const ASSETS_KEY = (projectId: string) => ['projects', projectId, 'assets'] as const

export function useProjectsList() {
  return useQuery({
    key: PROJECTS_KEY,
    query: () => projectService.list(),
  })
}

export function useProject(projectId: string) {
  return useQuery({
    key: PROJECT_KEY(projectId),
    query: () => projectService.get(projectId),
  })
}

export function useProjectAssets(projectId: string) {
  return useQuery({
    key: ASSETS_KEY(projectId),
    query: () => projectService.listAssets(projectId),
  })
}

/**
 * Asset mutations (rename/archive/retry-probe/delete). Each invalidates the
 * project's asset list so the panel refreshes. Backend already exposes these
 * endpoints; this wires them for the media bin UI (plan 06 #1).
 */
export function useAssetMutations(projectId: string) {
  const cache = useQueryCache()
  const invalidate = () => cache.invalidateQueries({ key: ASSETS_KEY(projectId) })

  const rename = useMutation({
    mutation: (params: { assetId: string; name: string }) =>
      projectService.renameAsset(projectId, params.assetId, params.name),
    onSuccess: invalidate,
  })
  const archive = useMutation({
    mutation: (assetId: string) => projectService.archiveAsset(projectId, assetId),
    onSuccess: invalidate,
  })
  const retryProbe = useMutation({
    mutation: (assetId: string) => projectService.retryAssetProbe(projectId, assetId),
    onSuccess: invalidate,
  })
  const remove = useMutation({
    mutation: (assetId: string) => projectService.deleteAsset(projectId, assetId),
    onSuccess: invalidate,
  })
  const replace = useMutation({
    mutation: (params: { assetId: string; file: File }) =>
      projectService.replaceAsset(projectId, params.assetId, params.file),
    onSuccess: invalidate,
  })
  const setTags = useMutation({
    mutation: (params: { assetId: string; tags: string[] }) =>
      projectService.setAssetTags(projectId, params.assetId, params.tags),
    onSuccess: invalidate,
  })

  return { rename, archive, retryProbe, remove, replace, setTags, invalidate }
}

export function useCreateProject() {
  const cache = useQueryCache()
  return useMutation({
    mutation: (params: { name: string; description?: string; canvasWidth?: number; canvasHeight?: number; frameRate?: number }) =>
      projectService.create(params.name, params.description, params.canvasWidth ?? 1920, params.canvasHeight ?? 1080, params.frameRate ?? 30),
    onSuccess: () => {
      cache.invalidateQueries({ key: PROJECTS_KEY })
    },
  })
}
