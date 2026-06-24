import { ref, watch, toValue, type MaybeRefOrGetter } from 'vue'
import { projectService } from '@/services/projectService'
import { useProjectStore } from '@/stores/project'
import { parseAssetMetadata } from '@/types/director-project'

/** Slice a server sprite sheet (N tiles in a row) into individual frame data URLs. */
async function sliceSprite(spriteUrl: string, frameCount: number, duration: number): Promise<FilmstripFrame[]> {
  const img = new Image()
  img.src = spriteUrl
  await new Promise<void>((resolve, reject) => {
    img.onload = () => resolve()
    img.onerror = () => reject(new Error('sprite load failed'))
  })
  const tileW = Math.floor(img.width / frameCount)
  const tileH = img.height
  if (tileW <= 0 || tileH <= 0) return []
  const canvas = document.createElement('canvas')
  canvas.width = tileW
  canvas.height = tileH
  const ctx = canvas.getContext('2d')
  if (!ctx) return []
  const out: FilmstripFrame[] = []
  for (let i = 0; i < frameCount; i++) {
    ctx.clearRect(0, 0, tileW, tileH)
    ctx.drawImage(img, i * tileW, 0, tileW, tileH, 0, 0, tileW, tileH)
    out.push({ t: duration * ((i + 0.5) / frameCount), url: canvas.toDataURL('image/jpeg', 0.7) })
  }
  return out
}

export interface FilmstripFrame {
  /** Source timestamp of the frame, in seconds. */
  t: number
  /** data: URL of the thumbnail. */
  url: string
}

// Cache decoded frames per asset (sampling a video is expensive — do it once).
const frameCache = new Map<string, FilmstripFrame[]>()
const inflight = new Map<string, Promise<FilmstripFrame[]>>()

/**
 * Samples a grid of thumbnail frames from a video asset for the timeline filmstrip,
 * entirely client-side (offscreen <video> → canvas), mirroring useWaveform's
 * asset-blob + cache approach. Frames are cached per asset and reused across clips.
 * See docs/refactor/05-editor-ux-upgrade.md.
 */
export function useFilmstrip(assetId: MaybeRefOrGetter<string | null | undefined>, sampleCount = 16) {
  const frames = ref<FilmstripFrame[]>([])
  const loading = ref(false)

  async function sample(id: string): Promise<FilmstripFrame[]> {
    const cached = frameCache.get(id)
    if (cached) return cached
    const existing = inflight.get(id)
    if (existing) return existing

    const job = (async (): Promise<FilmstripFrame[]> => {
      const projectStore = useProjectStore()
      const projectId = projectStore.currentProjectId
      if (!projectId) return []

      // Prefer the server sprite sheet — slicing one small image beats decoding
      // the whole video into 16 seeked frames (plan 06 #7).
      const asset = projectStore.assets.find((a) => a.assetId === id)
      const meta = parseAssetMetadata(asset?.metadataJson)
      if (meta.spriteKey && meta.spriteFrames && asset?.durationSeconds) {
        const spriteUrl = await projectService.getDerivativeBlobUrl(projectId, id, 'sprite')
        if (spriteUrl) {
          try {
            const sliced = await sliceSprite(spriteUrl, meta.spriteFrames, asset.durationSeconds)
            if (sliced.length) { frameCache.set(id, sliced); return sliced }
          } catch { /* fall through to client sampling */ }
        }
      }

      const url = await projectService.getAssetBlobUrl(projectId, id)
      if (!url) return []

      const video = document.createElement('video')
      video.muted = true
      video.crossOrigin = 'anonymous'
      video.preload = 'auto'
      video.src = url

      await new Promise<void>((resolve, reject) => {
        video.onloadedmetadata = () => resolve()
        video.onerror = () => reject(new Error('filmstrip: video load failed'))
      })

      const duration = video.duration
      if (!isFinite(duration) || duration <= 0) return []

      // Small thumbnails — the strip is only ~40px tall on the track.
      const tw = 64
      const th = Math.max(1, Math.round(tw * (video.videoHeight / video.videoWidth || 0.5625)))
      const canvas = document.createElement('canvas')
      canvas.width = tw
      canvas.height = th
      const ctx = canvas.getContext('2d')
      if (!ctx) return []

      const out: FilmstripFrame[] = []
      for (let i = 0; i < sampleCount; i++) {
        // Sample at the midpoint of each slice to avoid black first/last frames.
        const t = duration * ((i + 0.5) / sampleCount)
        await new Promise<void>((resolve) => {
          const onSeeked = () => { video.removeEventListener('seeked', onSeeked); resolve() }
          video.addEventListener('seeked', onSeeked)
          video.currentTime = Math.min(t, Math.max(0, duration - 0.05))
        })
        try {
          ctx.drawImage(video, 0, 0, tw, th)
          out.push({ t, url: canvas.toDataURL('image/jpeg', 0.6) })
        } catch {
          // drawImage can throw if the frame isn't ready; skip it.
        }
      }
      video.src = ''
      frameCache.set(id, out)
      return out
    })()

    inflight.set(id, job)
    try {
      return await job
    } finally {
      inflight.delete(id)
    }
  }

  watch(
    () => toValue(assetId),
    async (id) => {
      frames.value = []
      if (!id) return
      loading.value = true
      try {
        frames.value = await sample(id)
      } catch {
        frames.value = []
      } finally {
        loading.value = false
      }
    },
    { immediate: true },
  )

  return { frames, loading }
}
