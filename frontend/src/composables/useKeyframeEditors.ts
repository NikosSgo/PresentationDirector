import { ref, computed, type ComputedRef } from 'vue'
import { useEditorStore } from '@/stores/editor'
import { useTimelineStore } from '@/stores/timeline'
import type { AnimatedProperty, EasingType, KeyframeData } from '@/types/director-keyframe'

type KeyframeMap = Map<string, Map<AnimatedProperty, KeyframeData[]>>

/**
 * Open/close state for the keyframe value popover and the bezier curve editor.
 * Extracted from DirectorEditorPage; destructure the result so template bindings
 * stay reactive and unchanged. See docs/refactor/04-code-architecture.md.
 */
export function useKeyframeEditors(keyframesByClip: ComputedRef<KeyframeMap>) {
  const editorStore = useEditorStore()
  const timelineStore = useTimelineStore()

  // ── Value editor (simple popover) ──
  const kfEditClipId = ref<string | null>(null)
  const kfEditProperty = ref<AnimatedProperty | null>(null)
  const kfEditTimeSeconds = ref(0)
  const kfEditValue = ref(0)
  const kfEditEasing = ref<EasingType>('linear')
  const kfEditorVisible = ref(false)

  function openKeyframeEditor(clipId: string, property: AnimatedProperty, timeSeconds: number, value: number, easing: EasingType) {
    kfEditClipId.value = clipId
    kfEditProperty.value = property
    kfEditTimeSeconds.value = timeSeconds
    kfEditValue.value = value
    kfEditEasing.value = easing
    kfEditorVisible.value = true
  }

  function closeKeyframeEditor() {
    kfEditorVisible.value = false
    kfEditClipId.value = null
    kfEditProperty.value = null
  }

  // ── Curve editor ──
  const curveEditClipId = ref<string | null>(null)
  const curveEditProperty = ref<AnimatedProperty | null>(null)
  const curveEditKeyframes = ref<KeyframeData[]>([])
  const curveEditorVisible = ref(false)
  const curveEditPlayheadTime = computed(() => {
    if (!curveEditClipId.value) return undefined
    const clip = timelineStore.clips.find(c => c.patchOperationId === curveEditClipId.value)
    if (!clip) return undefined
    return editorStore.playheadTime - clip.startSeconds
  })

  function openCurveEditor(clipId: string, property: AnimatedProperty) {
    const kfs = keyframesByClip.value.get(clipId)?.get(property)
    if (!kfs || kfs.length === 0) return
    curveEditClipId.value = clipId
    curveEditProperty.value = property
    curveEditKeyframes.value = kfs
    curveEditorVisible.value = true
    closeKeyframeEditor() // close the simple editor if open
  }

  function closeCurveEditor() {
    curveEditorVisible.value = false
    curveEditClipId.value = null
    curveEditProperty.value = null
    curveEditKeyframes.value = []
  }

  return {
    kfEditClipId, kfEditProperty, kfEditTimeSeconds, kfEditValue, kfEditEasing, kfEditorVisible,
    openKeyframeEditor, closeKeyframeEditor,
    curveEditClipId, curveEditProperty, curveEditKeyframes, curveEditorVisible, curveEditPlayheadTime,
    openCurveEditor, closeCurveEditor,
  }
}
