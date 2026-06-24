import { ref } from 'vue'

export interface ClipTransform {
  posX: number
  posY: number
  scale: number
  rotation: number
  opacity: number
}

const clipTransforms = ref<Record<string, ClipTransform>>({})

export function useClipTransform() {
  function getTransform(clipId: string): ClipTransform {
    if (!clipTransforms.value[clipId]) {
      clipTransforms.value[clipId] = { posX: 0, posY: 0, scale: 1, rotation: 0, opacity: 1 }
    }
    return clipTransforms.value[clipId]
  }

  function setTransform(clipId: string, t: Partial<ClipTransform>) {
    const current = getTransform(clipId)
    const rounded: Partial<ClipTransform> = {}
    if (t.posX !== undefined) rounded.posX = Math.round(t.posX)
    if (t.posY !== undefined) rounded.posY = Math.round(t.posY)
    if (t.scale !== undefined) rounded.scale = Math.round(t.scale * 100) / 100
    if (t.rotation !== undefined) rounded.rotation = Math.round(t.rotation * 10) / 10
    if (t.opacity !== undefined) rounded.opacity = Math.round(t.opacity * 100) / 100
    clipTransforms.value[clipId] = { ...current, ...rounded }
  }

  function resetTransform(clipId: string) {
    clipTransforms.value[clipId] = { posX: 0, posY: 0, scale: 1, rotation: 0, opacity: 1 }
  }

  /** Sync local transform from a clip's persisted transform (e.g. on selection change). */
  function syncFromClip(clipId: string, t?: ClipTransform) {
    if (t) {
      clipTransforms.value[clipId] = { ...t }
    }
  }

  return { clipTransforms, getTransform, setTransform, resetTransform, syncFromClip }
}