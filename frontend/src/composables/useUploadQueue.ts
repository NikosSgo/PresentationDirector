import { ref, computed } from 'vue'
import { useQueryCache } from '@pinia/colada'
import { projectService } from '@/services/projectService'
import { toError } from '@/utils/toError'

export type UploadStatus = 'pending' | 'uploading' | 'done' | 'error' | 'canceled'

export interface UploadItem {
  id: string
  file: File
  status: UploadStatus
  progress: number // 0..1
  error: string | null
  controller: AbortController | null
}

const ACCEPTED = /^(video|audio|image)\//
const MAX_BYTES = 5 * 1024 * 1024 * 1024 // 5 GB client guard

/**
 * Sequential multi-file upload queue with per-file progress, cancel and retry
 * (plan 06 #5). Invalidates the project's asset list after each success so the
 * media bin reflects new assets immediately.
 */
export function useUploadQueue(projectId: string) {
  const cache = useQueryCache()
  const items = ref<UploadItem[]>([])
  const processing = ref(false)

  const activeCount = computed(() => items.value.filter((i) => i.status === 'pending' || i.status === 'uploading').length)
  const anyActive = computed(() => activeCount.value > 0)

  function validate(file: File): string | null {
    if (!ACCEPTED.test(file.type) && !/\.(mp4|mov|mkv|webm|avi|mp3|m4a|wav|aac|flac|jpg|jpeg|png|webp)$/i.test(file.name)) {
      return 'Unsupported file type'
    }
    if (file.size > MAX_BYTES) return 'File too large'
    return null
  }

  function enqueue(files: File[] | FileList) {
    for (const file of Array.from(files)) {
      const error = validate(file)
      items.value.push({
        id: `${Date.now()}-${Math.random().toString(36).slice(2)}`,
        file,
        status: error ? 'error' : 'pending',
        progress: 0,
        error,
        controller: null,
      })
    }
    void processQueue()
  }

  async function processQueue() {
    if (processing.value) return
    processing.value = true
    try {
      for (;;) {
        const next = items.value.find((i) => i.status === 'pending')
        if (!next) break
        await uploadItem(next)
      }
    } finally {
      processing.value = false
    }
  }

  async function uploadItem(item: UploadItem) {
    item.status = 'uploading'
    item.progress = 0
    item.error = null
    item.controller = new AbortController()
    try {
      await projectService.uploadAsset(projectId, item.file, {
        onProgress: (f) => { item.progress = f },
        signal: item.controller.signal,
      })
      item.status = 'done'
      item.progress = 1
      await cache.invalidateQueries({ key: ['projects', projectId, 'assets'] })
    } catch (e: unknown) {
      item.status = item.controller?.signal.aborted ? 'canceled' : 'error'
      item.error = item.status === 'canceled' ? 'Canceled' : (toError(e).message || 'Upload failed')
    } finally {
      item.controller = null
    }
  }

  function cancel(id: string) {
    const item = items.value.find((i) => i.id === id)
    if (!item) return
    if (item.status === 'uploading') item.controller?.abort()
    else if (item.status === 'pending') { item.status = 'canceled'; item.error = 'Canceled' }
  }

  function retry(id: string) {
    const item = items.value.find((i) => i.id === id)
    if (!item || (item.status !== 'error' && item.status !== 'canceled')) return
    const error = validate(item.file)
    if (error) { item.error = error; return }
    item.status = 'pending'
    item.error = null
    item.progress = 0
    void processQueue()
  }

  function remove(id: string) {
    const item = items.value.find((i) => i.id === id)
    if (item?.status === 'uploading') item.controller?.abort()
    items.value = items.value.filter((i) => i.id !== id)
  }

  function clearFinished() {
    items.value = items.value.filter((i) => i.status === 'pending' || i.status === 'uploading')
  }

  return { items, anyActive, activeCount, enqueue, cancel, retry, remove, clearFinished }
}
