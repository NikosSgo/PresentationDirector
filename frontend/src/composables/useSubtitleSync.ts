import { toValue, watch, type MaybeRefOrGetter, type Ref } from 'vue'
import { toast } from 'vue-sonner'
import { projectService } from '@/services/projectService'
import { useEditorStore } from '@/stores/editor'
import { useSubtitleStore } from '@/stores/subtitle'
import { toError } from '@/utils/toError'
import type { DirectorAsset } from '@/types/director-project'

/** SRT-style `,ms` → VTT `.ms` so the cue parser accepts both. */
function normalizeVtt(vtt: string): string {
  return vtt.replace(/(\d{2}:\d{2}:\d{2}),(\d{3})/g, '$1.$2')
}

/**
 * Loads subtitle (VTT) assets into the subtitle store: an explicit loader and a
 * one-shot auto-restore of the latest ready VTT when assets first arrive.
 * Extracted from DirectorEditorPage. See docs/refactor/04-code-architecture.md.
 */
export function useSubtitleSync(
  projectId: MaybeRefOrGetter<string>,
  assetsData: Ref<DirectorAsset[] | undefined>,
) {
  const editorStore = useEditorStore()
  const subtitleStore = useSubtitleStore()

  async function loadVtt(asset: DirectorAsset) {
    try {
      const blob = await projectService.downloadAsset(toValue(projectId), asset.assetId)
      const normalized = normalizeVtt(await blob.text())
      editorStore.setActiveSubtitleVtt(normalized)
      subtitleStore.loadFromVtt(normalized, asset.assetId)
    } catch (e: unknown) {
      toast.error(toError(e).message || 'Failed to load subtitle track')
    }
  }

  // Auto-restore the most recent ready VTT once, when assets first load.
  watch(assetsData, async (assets) => {
    if (!assets) return
    const vttAssets = assets
      .filter((a) => a.contentType === 'text/vtt' && a.status === 'ready')
      .sort((a, b) => new Date(b.createdAt).getTime() - new Date(a.createdAt).getTime())
    if (vttAssets.length === 0) return
    try {
      const blob = await projectService.downloadAsset(toValue(projectId), vttAssets[0].assetId)
      const normalized = normalizeVtt(await blob.text())
      editorStore.setActiveSubtitleVtt(normalized)
      subtitleStore.loadFromVtt(normalized, vttAssets[0].assetId)
    } catch { /* non-critical */ }
  }, { once: true })

  return { loadVtt }
}
