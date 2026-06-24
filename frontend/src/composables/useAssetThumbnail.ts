import { ref, watch } from 'vue'
import { projectService } from '@/services/projectService'
import { useProjectStore } from '@/stores/project'
import { parseAssetMetadata, type DirectorAsset } from '@/types/director-project'

// One poster frame per asset (cheaper than the full filmstrip). Cached so the
// media bin doesn't re-decode on every scroll/re-render. See plan 06 #3.
const posterCache = new Map<string, string>()
const inflight = new Map<string, Promise<string | null>>()

function isVideo(a: DirectorAsset) { return a.contentType?.startsWith('video/') }
function isImage(a: DirectorAsset) { return a.contentType?.startsWith('image/') }

async function makePoster(asset: DirectorAsset): Promise<string | null> {
  const id = asset.assetId
  const cached = posterCache.get(id)
  if (cached) return cached
  const existing = inflight.get(id)
  if (existing) return existing

  const job = (async (): Promise<string | null> => {
    const projectStore = useProjectStore()
    const projectId = projectStore.currentProjectId
    if (!projectId) return null

    // Prefer the server-generated poster — avoids downloading the whole video
    // just to grab one frame (plan 06 #7).
    const meta = parseAssetMetadata(asset.metadataJson)
    if (meta.posterKey) {
      const posterUrl = await projectService.getDerivativeBlobUrl(projectId, id, 'poster')
      if (posterUrl) {
        posterCache.set(id, posterUrl)
        return posterUrl
      }
    }

    const url = await projectService.getAssetBlobUrl(projectId, id)
    if (!url) return null

    // Images: the blob URL is itself the thumbnail.
    if (isImage(asset)) {
      posterCache.set(id, url)
      return url
    }
    if (!isVideo(asset)) return null

    const video = document.createElement('video')
    video.muted = true
    video.crossOrigin = 'anonymous'
    video.preload = 'auto'
    video.src = url
    try {
      await new Promise<void>((resolve, reject) => {
        video.onloadedmetadata = () => resolve()
        video.onerror = () => reject(new Error('thumbnail: load failed'))
      })
      const duration = video.duration
      if (!isFinite(duration) || duration <= 0) return null
      const tw = 160
      const th = Math.max(1, Math.round(tw * (video.videoHeight / video.videoWidth || 0.5625)))
      const canvas = document.createElement('canvas')
      canvas.width = tw
      canvas.height = th
      const ctx = canvas.getContext('2d')
      if (!ctx) return null
      await new Promise<void>((resolve) => {
        const onSeeked = () => { video.removeEventListener('seeked', onSeeked); resolve() }
        video.addEventListener('seeked', onSeeked)
        video.currentTime = Math.min(duration * 0.25, Math.max(0, duration - 0.05))
      })
      ctx.drawImage(video, 0, 0, tw, th)
      const poster = canvas.toDataURL('image/jpeg', 0.7)
      video.src = ''
      posterCache.set(id, poster)
      return poster
    } catch {
      return null
    }
  })()

  inflight.set(id, job)
  try { return await job } finally { inflight.delete(id) }
}

/**
 * Reactive poster thumbnail for a media asset. Only attempts a frame once the
 * asset is `ready` and is a video/image; audio/subtitle assets fall back to the
 * caller's icon. Generation is lazy — call with the asset whose tile is visible.
 */
export function useAssetThumbnail(getAsset: () => DirectorAsset | null | undefined) {
  const poster = ref<string | null>(null)
  const loading = ref(false)

  watch(
    getAsset,
    async (asset) => {
      poster.value = null
      if (!asset || asset.status !== 'ready') return
      if (!isVideo(asset) && !isImage(asset)) return
      poster.value = posterCache.get(asset.assetId) ?? null
      if (poster.value) return
      loading.value = true
      try {
        poster.value = await makePoster(asset)
      } finally {
        loading.value = false
      }
    },
    { immediate: true },
  )

  return { poster, loading }
}
