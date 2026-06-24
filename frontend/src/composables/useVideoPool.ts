import { ref, onUnmounted } from 'vue'

interface VideoPoolEntry {
  el: HTMLVideoElement
  key: string
  assetId: string
  lastUsed: number
  loaded: boolean
}

const MAX_POOL_SIZE = 16

export function useVideoPool(getAssetUrl: (assetId: string) => string | null) {
  const entries = ref<VideoPoolEntry[]>([])

  function findEntry(key: string): VideoPoolEntry | undefined {
    return entries.value.find(e => e.key === key)
  }

  function evictLRU(): void {
    if (entries.value.length < MAX_POOL_SIZE) return
    let oldest = entries.value[0]
    let oldestIdx = 0
    for (let i = 1; i < entries.value.length; i++) {
      if (entries.value[i].lastUsed < oldest.lastUsed) {
        oldest = entries.value[i]
        oldestIdx = i
      }
    }
    const [removed] = entries.value.splice(oldestIdx, 1)
    removed.el.pause()
    removed.el.removeAttribute('src')
    removed.el.load()
  }

  function touchEntry(entry: VideoPoolEntry): void {
    entry.lastUsed = Date.now()
  }

  function getOrCreate(key: string, assetId: string): HTMLVideoElement | null {
    const existing = findEntry(key)
    if (existing) {
      touchEntry(existing)
      return existing.el
    }

    const url = getAssetUrl(assetId)
    if (!url) return null

    evictLRU()

    const el = document.createElement('video')
    el.preload = 'auto'
    el.muted = true
    el.playsInline = true
    el.crossOrigin = 'anonymous'
    el.src = url

    entries.value.push({
      el,
      key,
      assetId,
      lastUsed: Date.now(),
      loaded: false,
    })

    el.load()
    return el
  }

  async function ensureLoaded(key: string): Promise<HTMLVideoElement | null> {
    const entry = findEntry(key)
    if (!entry) return null
    if (entry.loaded) return entry.el
    try {
      await promiseLoaded(entry.el)
      entry.loaded = true
      return entry.el
    } catch {
      const idx = entries.value.indexOf(entry)
      if (idx >= 0) entries.value.splice(idx, 1)
      return null
    }
  }

  async function acquire(key: string, assetId: string): Promise<HTMLVideoElement | null> {
    getOrCreate(key, assetId)
    return ensureLoaded(key)
  }

  async function seekTo(key: string, time: number): Promise<void> {
    const entry = findEntry(key)
    if (!entry) return
    if (Math.abs(entry.el.currentTime - time) < 0.05) return
    entry.el.currentTime = time
    if (entry.el.seeking) {
      await new Promise<void>((resolve) => {
        const onSeeked = () => {
          entry.el.removeEventListener('seeked', onSeeked)
          resolve()
        }
        entry.el.addEventListener('seeked', onSeeked, { once: true })
        setTimeout(resolve, 5000)
      })
    }
  }

  async function seekAll(keys: string[], times: Map<string, number>): Promise<void> {
    await Promise.all(
      keys.map(async (k) => {
        const time = times.get(k)
        if (time !== undefined) await seekTo(k, time)
      }),
    )
  }

  async function playOne(key: string, rate: number): Promise<void> {
    const entry = findEntry(key)
    if (!entry) return
    if (entry.el.paused) {
      entry.el.playbackRate = rate
      await entry.el.play().catch(() => {})
    } else if (Math.abs(entry.el.playbackRate - rate) > 0.01) {
      entry.el.playbackRate = rate
    }
  }

  function pauseOne(key: string): void {
    const entry = findEntry(key)
    if (!entry) return
    entry.el.pause()
  }

  async function playAll(keys: string[], speeds: Map<string, number>): Promise<void> {
    await Promise.allSettled(
      keys.map(async (k) => {
        const speed = speeds.get(k)
        if (speed !== undefined) await playOne(k, speed)
      }),
    )
  }

  function pauseAll(): void {
    for (const entry of entries.value) entry.el.pause()
  }

  function releaseAll(): void {
    for (const entry of entries.value) {
      entry.el.pause()
      entry.el.removeAttribute('src')
      entry.el.load()
    }
    entries.value = []
  }

  onUnmounted(() => releaseAll())

  return { getOrCreate, ensureLoaded, acquire, seekTo, seekAll, playOne, pauseOne, playAll, pauseAll, releaseAll, entries }
}

function promiseLoaded(video: HTMLVideoElement): Promise<void> {
  if (video.readyState >= 2) return Promise.resolve()
  return new Promise((resolve, reject) => {
    const onLoaded = () => {
      cleanup()
      resolve()
    }
    const onError = () => {
      cleanup()
      reject(new Error('Video failed to load'))
    }
    function cleanup() {
      video.removeEventListener('loadeddata', onLoaded)
      video.removeEventListener('error', onError)
    }
    video.addEventListener('loadeddata', onLoaded)
    video.addEventListener('error', onError)
  })
}
