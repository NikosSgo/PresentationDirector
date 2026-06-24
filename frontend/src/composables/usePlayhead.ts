import { ref, readonly, type Ref } from 'vue'

export type PlayheadSource = 'idle' | 'scrub' | 'playback' | 'ai'

export function usePlayhead(initialTime = 0) {
  const time = ref(initialTime)
  const source = ref<PlayheadSource>('idle')

  function set(t: number, src: PlayheadSource = 'idle') {
    time.value = Math.max(0, t)
    source.value = src
  }

  function reset() {
    time.value = 0
    source.value = 'idle'
  }

  return {
    time: readonly(time) as Ref<number>,
    source: readonly(source) as Ref<PlayheadSource>,
    set,
    reset,
    // Exposed for internal use by playback loop etc.
    _time: time,
    _source: source,
  }
}
