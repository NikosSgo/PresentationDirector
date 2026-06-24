import { watch, onUnmounted, type Ref } from 'vue'
import { useQueryCache } from '@pinia/colada'
import type { DirectorAsset } from '@/types/director-project'

/**
 * Polls the asset list while any asset is still `probing`, so the media bin
 * flips to `ready` (with poster/peaks) without a manual refresh. Stops as soon
 * as nothing is probing (plan 06 #6 — pragmatic stand-in for a realtime channel).
 */
export function useAssetProbePolling(projectId: string, assets: Ref<DirectorAsset[]>, intervalMs = 2500) {
  const cache = useQueryCache()
  let timer: ReturnType<typeof setInterval> | null = null

  function stop() {
    if (timer) { clearInterval(timer); timer = null }
  }
  function start() {
    if (timer) return
    timer = setInterval(() => {
      cache.invalidateQueries({ key: ['projects', projectId, 'assets'] })
    }, intervalMs)
  }

  watch(
    () => assets.value.some((a) => a.status === 'probing' || a.status === 'uploaded'),
    (anyProbing) => { anyProbing ? start() : stop() },
    { immediate: true },
  )

  onUnmounted(stop)
}
