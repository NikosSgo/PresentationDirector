import { ref, computed, type Ref } from 'vue'
import { useEditorStore } from '@/stores/editor'
import { usePlaybackLoop } from '@/composables/usePlaybackLoop'
import { computeVideoTime } from '@/composables/useTimelineUtils'
import type { TimelineTrackData } from '@/types/director-timeline'

/**
 * usePreviewPlayback — playback brain for the preview monitor.
 *
 * Owns transport state (play/pause, JKL shuttle, loop, in/out region) and the
 * RAF composite-playback loop. The actual frame draw is delegated to the panel
 * via `renderFrameAt` (which closes over the canvas + frame options), and per-
 * clip video seeking/playing goes through the shared video `pool`. The legacy
 * `<video>`-element path (rendered artifact result) is handled here too so the
 * panel has a single transport API regardless of mode.
 */

interface VideoPoolLike {
  pauseOne: (key: string) => void
  playOne: (key: string, rate: number) => void
  seekTo: (key: string, time: number) => Promise<void>
  seekAll: (keys: string[], times: Map<string, number>) => Promise<void>
  playAll: (keys: string[], rates: Map<string, number>) => Promise<void>
  pauseAll: () => void
}

interface AudioMixerLike {
  updateMix: (tracks: TimelineTrackData[], time: number) => void
  sampleLevels: () => void
  resetLevels: () => void
}

export function usePreviewPlayback(opts: {
  isComposite: Ref<boolean>
  artifactMode: Ref<boolean>
  durationSeconds: () => number
  fps: () => number
  pool: VideoPoolLike
  audioMixer: AudioMixerLike
  /** Live tracks (gizmo transforms merged), without keyframe baking. */
  getTracks: () => TimelineTrackData[]
  /** Draw a composite frame at `time`; noSeek=true during forward playback. */
  renderFrameAt: (time: number, noSeek?: boolean) => void
  videoEl: Ref<HTMLVideoElement | null>
}) {
  const { isComposite, artifactMode, durationSeconds, fps, pool, audioMixer, getTracks, renderFrameAt, videoEl } = opts
  const editorStore = useEditorStore()

  const playbackRate = ref(1)
  const loop = ref(false)
  /** In/out region (timeline seconds); null = unset. */
  const inPoint = ref<number | null>(null)
  const outPoint = ref<number | null>(null)

  // Legacy <video> element playing flag (artifact / plain-video mode)
  const videoPlaying = ref(false)

  let activePlayClipKeys = new Set<string>()

  function clipKey(clip: { patchOperationId?: string; assetId: string }): string {
    return clip.patchOperationId ?? clip.assetId
  }

  /** Lower/upper bounds of the active playback range (respects in/out). */
  const rangeStart = computed(() => Math.max(0, inPoint.value ?? 0))
  const rangeEnd = computed(() => {
    const dur = durationSeconds()
    const out = outPoint.value ?? dur
    return Math.min(dur, out > rangeStart.value ? out : dur)
  })

  function collectVisible(tracks: TimelineTrackData[], time: number) {
    const visible: string[] = []
    const seekTimes = new Map<string, number>()
    const speeds = new Map<string, number>()
    for (const track of tracks) {
      if (track.muted || track.locked) continue
      for (const clip of track.clips) {
        if (!clip.enabled) continue
        const end = clip.startSeconds + clip.durationSeconds
        if (time >= clip.startSeconds && time < end) {
          const key = clipKey(clip)
          visible.push(key)
          seekTimes.set(key, computeVideoTime(clip, time))
          speeds.set(key, (clip.speed ?? 1) * playbackRate.value)
        }
      }
    }
    return { visible, seekTimes, speeds }
  }

  function syncVisibleVideos(tracks: TimelineTrackData[], time: number) {
    const { visible, seekTimes, speeds } = collectVisible(tracks, time)
    const nowVisible = new Set(visible)

    for (const key of activePlayClipKeys) {
      if (!nowVisible.has(key)) pool.pauseOne(key)
    }
    for (const key of activePlayClipKeys) {
      if (nowVisible.has(key)) {
        const speed = speeds.get(key)
        if (speed !== undefined) pool.playOne(key, speed)
      }
    }
    for (const key of nowVisible) {
      if (!activePlayClipKeys.has(key)) {
        const time2 = seekTimes.get(key)
        if (time2 !== undefined) {
          pool.seekTo(key, time2).then(() => {
            const speed = speeds.get(key)
            if (speed !== undefined) pool.playOne(key, speed)
          })
        }
      }
    }
    activePlayClipKeys = nowVisible
  }

  const playbackLoop = usePlaybackLoop((deltaMs) => {
    const tracks = getTracks()
    audioMixer.updateMix(tracks, editorStore.playheadTime)
    audioMixer.sampleLevels()

    const end = rangeEnd.value
    const start = rangeStart.value
    let newTime = editorStore.playheadTime + (deltaMs / 1000) * playbackRate.value

    if (playbackRate.value >= 0 && newTime >= end) {
      if (loop.value) {
        newTime = start
        activePlayClipKeys = new Set()
      } else {
        newTime = end
        editorStore.setPlayhead(newTime, 'playback')
        stop()
        return
      }
    } else if (playbackRate.value < 0 && newTime <= start) {
      if (loop.value) {
        newTime = end
        activePlayClipKeys = new Set()
      } else {
        newTime = start
        editorStore.setPlayhead(newTime, 'playback')
        stop()
        return
      }
    }

    editorStore.setPlayhead(Math.max(0, newTime), 'playback')

    if (playbackRate.value > 0) {
      syncVisibleVideos(tracks, editorStore.playheadTime)
      renderFrameAt(editorStore.playheadTime, true)
    } else {
      renderFrameAt(editorStore.playheadTime, false)
    }
  })

  const isPlaying = computed(() =>
    isComposite.value ? playbackLoop.isPlaying.value : videoPlaying.value,
  )

  async function start() {
    if (playbackLoop.isPlaying.value) return
    const tracks = getTracks()
    let time = editorStore.playheadTime
    // Snap into the loop region if the playhead is outside it.
    if (time >= rangeEnd.value || time < rangeStart.value) {
      time = playbackRate.value < 0 ? rangeEnd.value : rangeStart.value
      editorStore.setPlayhead(time, 'scrub')
    }
    if (playbackRate.value > 0) {
      const { visible, seekTimes, speeds } = collectVisible(tracks, time)
      if (visible.length > 0) {
        await pool.seekAll(visible, seekTimes)
        await pool.playAll(visible, speeds)
      }
      activePlayClipKeys = new Set(visible)
    }
    playbackLoop.start()
  }

  function stop() {
    pool.pauseAll()
    activePlayClipKeys = new Set()
    playbackLoop.stop()
    audioMixer.resetLevels()
  }

  function togglePlay() {
    if (isComposite.value) {
      if (playbackLoop.isPlaying.value) {
        stop()
        editorStore.setPlayhead(editorStore.playheadTime, 'idle')
      } else {
        start()
      }
    } else {
      const el = videoEl.value
      if (!el) return
      if (videoPlaying.value) el.pause()
      else el.play().catch(() => {})
      videoPlaying.value = !videoPlaying.value
    }
  }

  function scrubTo(time: number) {
    const clamped = Math.max(0, Math.min(time, durationSeconds()))
    if (isComposite.value) {
      stop()
      editorStore.setPlayhead(clamped, 'scrub')
      renderFrameAt(clamped, false)
    } else if (videoEl.value) {
      videoEl.value.currentTime = clamped
      editorStore.setPlayhead(clamped)
    }
  }

  function stepFrames(deltaFrames: number) {
    const frameStep = deltaFrames / fps()
    if (isComposite.value) {
      stop()
      scrubTo(editorStore.playheadTime + frameStep)
    } else if (videoEl.value) {
      videoEl.value.currentTime += frameStep
      editorStore.setPlayhead(videoEl.value.currentTime)
    }
  }

  function goToStart() {
    scrubTo(inPoint.value ?? 0)
  }

  function goToEnd() {
    scrubTo(outPoint.value ?? durationSeconds())
  }

  // ── JKL shuttle ──
  function shuttleBackward() {
    if (isComposite.value) {
      playbackRate.value = playbackRate.value < 0 ? Math.max(-8, playbackRate.value * 2) : -1
      if (!playbackLoop.isPlaying.value) start()
    } else {
      playbackRate.value = -1
      if (videoEl.value) { videoEl.value.playbackRate = 1; videoEl.value.play().catch(() => {}) }
      videoPlaying.value = true
    }
  }

  function shuttlePause() {
    if (isComposite.value) {
      stop()
      playbackRate.value = 0
    } else if (videoEl.value) {
      videoEl.value.pause()
      videoPlaying.value = false
    }
  }

  function shuttleForward() {
    if (isComposite.value) {
      if (playbackLoop.isPlaying.value && playbackRate.value < 0) playbackRate.value = 1
      else if (playbackLoop.isPlaying.value) playbackRate.value = Math.min(8, playbackRate.value * 2)
      else { playbackRate.value = 1; start() }
    } else {
      const el = videoEl.value
      if (!el) return
      if (!videoPlaying.value) { el.playbackRate = 1; el.play().catch(() => {}); playbackRate.value = 1 }
      else playbackRate.value = playbackRate.value >= 4 ? 8 : Math.max(1, playbackRate.value * 2)
      el.playbackRate = Math.abs(playbackRate.value)
      videoPlaying.value = true
    }
  }

  // ── In/out region ──
  function setIn() {
    const t = editorStore.playheadTime
    inPoint.value = outPoint.value !== null && t >= outPoint.value ? null : t
  }
  function setOut() {
    const t = editorStore.playheadTime
    outPoint.value = inPoint.value !== null && t <= inPoint.value ? null : t
  }
  function clearInOut() {
    inPoint.value = null
    outPoint.value = null
  }

  /** Handle a transport-related key; returns true if consumed. */
  function handleKey(e: KeyboardEvent): boolean {
    switch (e.key.toLowerCase()) {
      case ' ': e.preventDefault(); togglePlay(); return true
      case 'j': e.preventDefault(); shuttleBackward(); return true
      case 'k': e.preventDefault(); shuttlePause(); return true
      case 'l': e.preventDefault(); shuttleForward(); return true
      case 'i': e.preventDefault(); setIn(); return true
      case 'o': e.preventDefault(); setOut(); return true
      case 'arrowleft': e.preventDefault(); stepFrames(e.shiftKey ? -10 : -1); return true
      case 'arrowright': e.preventDefault(); stepFrames(e.shiftKey ? 10 : 1); return true
      case 'home': e.preventDefault(); goToStart(); return true
      case 'end': e.preventDefault(); goToEnd(); return true
    }
    return false
  }

  return {
    playbackRate,
    loop,
    inPoint,
    outPoint,
    rangeStart,
    rangeEnd,
    isPlaying,
    videoPlaying,
    start,
    stop,
    togglePlay,
    scrubTo,
    stepFrames,
    goToStart,
    goToEnd,
    setIn,
    setOut,
    clearInOut,
    handleKey,
  }
}
