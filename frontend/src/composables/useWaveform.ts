import { ref, watch, onUnmounted } from 'vue'
import { projectService } from '@/services/projectService'
import { useProjectStore } from '@/stores/project'

const peakCache = new Map<string, number[]>()

export function useWaveform(assetId: string | null | undefined, numBars = 128) {
  const peaks = ref<number[]>([])
  const loading = ref(false)
  const error = ref<string | null>(null)

  let audioCtx: AudioContext | null = null

  async function decodeAudio(assetId: string): Promise<void> {
    const cached = peakCache.get(assetId)
    if (cached) {
      peaks.value = cached
      return
    }

    loading.value = true
    error.value = null

    try {
      const projectStore = useProjectStore()
      const projectId = projectStore.currentProjectId
      if (!projectId) throw new Error('No active project')

      // Prefer server-computed peaks — no full-file download + decode (plan 06 #7).
      const serverPeaks = await projectService.getPeaks(projectId, assetId)
      if (serverPeaks && serverPeaks.length) {
        const barCount = Math.min(numBars, serverPeaks.length)
        const per = serverPeaks.length / barCount
        const resampled: number[] = []
        for (let i = 0; i < barCount; i++) {
          const start = Math.floor(i * per)
          const end = Math.max(start + 1, Math.floor((i + 1) * per))
          let max = 0
          for (let j = start; j < end && j < serverPeaks.length; j++) {
            if (serverPeaks[j] > max) max = serverPeaks[j]
          }
          resampled.push(Math.pow(max, 0.6))
        }
        peakCache.set(assetId, resampled)
        peaks.value = resampled
        return
      }

      const url = await projectService.getAssetBlobUrl(projectId, assetId)
      if (!url) throw new Error('Failed to load audio asset')

      const response = await fetch(url)
      const arrayBuffer = await response.arrayBuffer()

      audioCtx = new AudioContext()
      const audioBuffer = await audioCtx.decodeAudioData(arrayBuffer)

      const channelData = audioBuffer.getChannelData(0)
      const totalSamples = channelData.length
      const barCount = Math.min(numBars, totalSamples)
      const samplesPerBar = Math.floor(totalSamples / barCount)

      const result: number[] = []
      for (let i = 0; i < barCount; i++) {
        const start = i * samplesPerBar
        const end = Math.min(start + samplesPerBar, totalSamples)
        let max = 0
        for (let j = start; j < end; j++) {
          const abs = Math.abs(channelData[j])
          if (abs > max) max = abs
        }
        // Apply a gentle curve to make quiet sections more visible
        result.push(Math.pow(max, 0.6))
      }

      peakCache.set(assetId, result)
      peaks.value = result
    } catch (e) {
      error.value = e instanceof Error ? e.message : 'Decode failed'
    } finally {
      loading.value = false
      audioCtx?.close()
      audioCtx = null
    }
  }

  watch(
    () => assetId,
    (val) => {
      if (val) {
        decodeAudio(val)
      } else {
        peaks.value = []
        loading.value = false
        error.value = null
      }
    },
    { immediate: true },
  )

  onUnmounted(() => {
    audioCtx?.close()
  })

  return { peaks, loading, error }
}
