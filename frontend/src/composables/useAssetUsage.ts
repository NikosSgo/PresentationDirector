import { computed } from 'vue'
import { useTimelineStore } from '@/stores/timeline'

/**
 * Derives asset⇄timeline linkage (plan 06 #4). Clips already carry `assetId`,
 * so usage is a pure projection of the timeline store: how many clips reference
 * each asset, and which clip op-id is the first occurrence (for "reveal").
 */
export function useAssetUsage() {
  const timeline = useTimelineStore()

  const usageByAsset = computed(() => {
    const map = new Map<string, { count: number; firstClipId: string }>()
    for (const clip of timeline.clips) {
      if (!clip.assetId) continue
      const existing = map.get(clip.assetId)
      if (existing) existing.count++
      else map.set(clip.assetId, { count: 1, firstClipId: clip.patchOperationId })
    }
    return map
  })

  function usageCount(assetId: string): number {
    return usageByAsset.value.get(assetId)?.count ?? 0
  }

  function firstClipId(assetId: string): string | null {
    return usageByAsset.value.get(assetId)?.firstClipId ?? null
  }

  return { usageByAsset, usageCount, firstClipId }
}
