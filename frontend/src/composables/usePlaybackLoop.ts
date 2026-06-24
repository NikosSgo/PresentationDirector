import { ref, onUnmounted } from 'vue'

export function usePlaybackLoop(
  onFrame: (deltaMs: number) => void,
) {
  const isPlaying = ref(false)
  let rafId: number | null = null
  let lastTime = 0

  function start(): void {
    if (isPlaying.value) return
    isPlaying.value = true
    lastTime = performance.now()
    rafId = requestAnimationFrame(tick)
  }

  function stop(): void {
    isPlaying.value = false
    if (rafId !== null) {
      cancelAnimationFrame(rafId)
      rafId = null
    }
  }

  function tick(now: number): void {
    if (!isPlaying.value) return
    const delta = now - lastTime
    lastTime = now
    onFrame(delta)
    rafId = requestAnimationFrame(tick)
  }

  onUnmounted(() => stop())

  return { isPlaying, start, stop }
}
