import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import { useStorage } from '@vueuse/core'
import type { PlayheadSource } from '@/composables/usePlayhead'

export type EditorTool = 'select' | 'cut' | 'trim'

export interface ActionOperationData {
  operationType: string
  operationVersion: number
  pluginKey: string | null
  payloadJson: string
  outputs: string | null
}

export interface ActionGroup {
  operations: ActionOperationData[]
}

const MAX_UNDO_STEPS = 100

export const useEditorStore = defineStore('editor', () => {
  const selectedClipIds = ref<string[]>([])
  const selectedTransitionId = ref<string | null>(null)
  const playheadTime = ref(0)
  const playheadSource = ref<PlayheadSource>('idle')
  const activeTool = ref<EditorTool>('select')

  const actionStack = ref<ActionGroup[]>([])
  const redoStack = ref<ActionGroup[]>([])
  const privateTransaction = ref<ActionGroup | null>(null)
  const rippleMode = ref(false)
  // Snap clip edges/playhead to neighbours (persisted). Toggle with S / the toolbar.
  const snapEnabled = useStorage('director-snap-enabled', true)
  const activeSubtitleVtt = ref<string | null>(null)

  function setActiveSubtitleVtt(vtt: string | null) {
    activeSubtitleVtt.value = vtt
  }

  const canUndo = computed(() => actionStack.value.length > 0)
  const canRedo = computed(() => redoStack.value.length > 0)

  function startActionGroup() {
    privateTransaction.value = { operations: [] }
  }

  function endActionGroup() {
    if (!privateTransaction.value) return
    if (privateTransaction.value.operations.length > 0) {
      actionStack.value.push(privateTransaction.value)
      if (actionStack.value.length > MAX_UNDO_STEPS) {
        actionStack.value.shift()
      }
      redoStack.value = []
    }
    privateTransaction.value = null
  }

  function cancelActionGroup() {
    privateTransaction.value = null
  }

  function pushOperationToGroup(op: ActionOperationData) {
    if (privateTransaction.value) {
      privateTransaction.value.operations.push(op)
    }
  }

  function popUndoGroup(): ActionGroup | undefined {
    return actionStack.value.pop()
  }

  function popRedoGroup(): ActionGroup | undefined {
    return redoStack.value.pop()
  }

  function pushRedoGroup(group: ActionGroup) {
    redoStack.value.push(group)
  }

  function pushUndoGroup(group: ActionGroup) {
    actionStack.value.push(group)
    if (actionStack.value.length > MAX_UNDO_STEPS) {
      actionStack.value.shift()
    }
    redoStack.value = []
  }

  function toggleRippleMode() {
    rippleMode.value = !rippleMode.value
  }

  function toggleSnap() {
    snapEnabled.value = !snapEnabled.value
  }

  function selectClip(clipId: string, event?: PointerEvent | MouseEvent) {
    selectedTransitionId.value = null
    const isMulti = event?.ctrlKey ?? event?.metaKey ?? false
    if (isMulti) {
      const idx = selectedClipIds.value.indexOf(clipId)
      selectedClipIds.value = idx >= 0
        ? selectedClipIds.value.filter((id) => id !== clipId)
        : [...selectedClipIds.value, clipId]
    } else {
      selectedClipIds.value = [clipId]
    }
  }

  function selectTransition(transitionId: string) {
    selectedTransitionId.value = transitionId
    selectedClipIds.value = []
  }

  function deselectAll() {
    selectedClipIds.value = []
    selectedTransitionId.value = null
  }

  function setPlayhead(time: number, source: PlayheadSource = 'idle') {
    playheadTime.value = Math.max(0, time)
    playheadSource.value = source
  }

  function setActiveTool(tool: EditorTool) {
    activeTool.value = tool
  }

  function isSelected(clipId: string): boolean {
    return selectedClipIds.value.includes(clipId)
  }

  return {
    selectedClipIds,
    selectedTransitionId,
    playheadTime,
    playheadSource,
    activeTool,
    selectClip,
    selectTransition,
    deselectAll,
    setPlayhead,
    setActiveTool,
    isSelected,
    actionStack,
    redoStack,
    privateTransaction,
    rippleMode,
    canUndo,
    canRedo,
    startActionGroup,
    endActionGroup,
    cancelActionGroup,
    pushOperationToGroup,
    popUndoGroup,
    popRedoGroup,
    pushRedoGroup,
    pushUndoGroup,
    toggleRippleMode,
    snapEnabled,
    toggleSnap,
    activeSubtitleVtt,
    setActiveSubtitleVtt,
  }
})
