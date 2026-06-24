import { ref, onUnmounted } from 'vue'
import type { TimelineTrackData } from '@/types/director-timeline'
import { findAllClipsAtPlayhead } from './useTimelineUtils'

export function useAudioMixer(getVideoEl: (assetId: string) => HTMLVideoElement | null) {
  let ctx: AudioContext | null = null
  const masterGain = ref<GainNode | null>(null)
  const isActive = ref(false)

  // ── Stereo level metering (VU meter) ──
  let analyserL: AnalyserNode | null = null
  let analyserR: AnalyserNode | null = null
  let meterBufL: Float32Array<ArrayBuffer> | null = null
  let meterBufR: Float32Array<ArrayBuffer> | null = null
  /** Smoothed peak levels per channel, 0..1. */
  const levels = ref<{ left: number; right: number }>({ left: 0, right: 0 })

  const sourceNodes = new Map<HTMLVideoElement, {
    source: MediaElementAudioSourceNode
    gain: GainNode
  }>()

  function ensureContext(): AudioContext | null {
    if (!ctx) {
      try {
        ctx = new AudioContext()
        masterGain.value = ctx.createGain()
        masterGain.value.gain.value = 1
        masterGain.value.connect(ctx.destination)

        // Tap the master bus into a stereo pair of analysers for the VU meter.
        const splitter = ctx.createChannelSplitter(2)
        masterGain.value.connect(splitter)
        analyserL = ctx.createAnalyser()
        analyserR = ctx.createAnalyser()
        analyserL.fftSize = 256
        analyserR.fftSize = 256
        splitter.connect(analyserL, 0)
        splitter.connect(analyserR, 1)
        meterBufL = new Float32Array(new ArrayBuffer(analyserL.fftSize * 4))
        meterBufR = new Float32Array(new ArrayBuffer(analyserR.fftSize * 4))
      } catch {
        return null
      }
    }
    if (ctx.state === 'suspended') {
      ctx.resume()
    }
    return ctx
  }

  function peakOf(analyser: AnalyserNode | null, buf: Float32Array<ArrayBuffer> | null): number {
    if (!analyser || !buf) return 0
    analyser.getFloatTimeDomainData(buf)
    let peak = 0
    for (let i = 0; i < buf.length; i++) {
      const a = Math.abs(buf[i])
      if (a > peak) peak = a
    }
    return peak
  }

  /** Sample current levels; call once per animation frame during playback. */
  function sampleLevels(): void {
    const pL = peakOf(analyserL, meterBufL)
    const pR = peakOf(analyserR, meterBufR)
    // Fast attack, slow release for a natural-looking meter.
    const prev = levels.value
    levels.value = {
      left: pL > prev.left ? pL : prev.left * 0.82,
      right: pR > prev.right ? pR : prev.right * 0.82,
    }
  }

  function resetLevels(): void {
    levels.value = { left: 0, right: 0 }
  }

  function updateMix(tracks: TimelineTrackData[], playheadTime: number): void {
    const audioCtx = ensureContext()
    if (!audioCtx) return

    const audioClips = findAllClipsAtPlayhead(
      tracks.filter(t => t.type === 'audio'),
      playheadTime,
    )

    const activeVideoElements = new Set<HTMLVideoElement>()

    for (const clip of audioClips) {
      const video = getVideoEl(clip.assetId)
      if (!video) continue
      activeVideoElements.add(video)

      let entry = sourceNodes.get(video)
      if (!entry) {
        try {
          const source = audioCtx.createMediaElementSource(video)
          const gain = audioCtx.createGain()
          source.connect(gain)
          gain.connect(masterGain.value!)
          entry = { source, gain }
          sourceNodes.set(video, entry)
        } catch {
          continue
        }
      }

      entry.gain.gain.value = clip.volume ?? 1
    }

    for (const [video, entry] of sourceNodes) {
      if (!activeVideoElements.has(video)) {
        entry.source.disconnect()
        entry.gain.disconnect()
        sourceNodes.delete(video)
      }
    }
  }

  function releaseAll(): void {
    for (const [, entry] of sourceNodes) {
      entry.source.disconnect()
      entry.gain.disconnect()
    }
    sourceNodes.clear()
  }

  function setMasterVolume(v: number): void {
    if (masterGain.value) {
      masterGain.value.gain.value = Math.max(0, Math.min(1, v))
    }
  }

  function suspend(): void {
    ctx?.suspend()
    isActive.value = false
  }

  function resume(): void {
    ctx?.resume()
    isActive.value = true
  }

  onUnmounted(() => {
    releaseAll()
    ctx?.close()
    ctx = null
    isActive.value = false
  })

  return { ensureContext, updateMix, setMasterVolume, suspend, resume, isActive, releaseAll, levels, sampleLevels, resetLevels }
}
