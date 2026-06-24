<script setup lang="ts">
import { ref, computed, watch, onUnmounted } from 'vue'
import { useMediaQuery } from '@vueuse/core'
import { useRoute, useRouter } from 'vue-router'
import { useProjectStore } from '@/stores/project'
import { usePatchStore } from '@/stores/patch'
import { useExecutionStore } from '@/stores/execution'
import { useEditorStore } from '@/stores/editor'
import { useTimelineStore } from '@/stores/timeline'
import { useCreatePatch, useAddPatchOperation, useRemoveLastPatchOperation } from '@/composables/usePatchData'
import { useModal } from '@/composables/useModal'
import { useAuthStore } from '@/stores/auth'
import { toast } from 'vue-sonner'
import AppShell from '@/components/layout/AppShell.vue'
import AppIconButton from '@/components/ui/AppIconButton.vue'
import AppSegmentedControl from '@/components/ui/AppSegmentedControl.vue'
import AppResizeHandle from '@/components/ui/AppResizeHandle.vue'
import MediaDockBody from '@/components/editor/MediaDockBody.vue'
import ContextDockBody from '@/components/editor/ContextDockBody.vue'
import EditorDrawer from '@/components/editor/EditorDrawer.vue'
import { SplitterGroup, SplitterPanel } from 'reka-ui'
import { useWorkspaceStore } from '@/stores/workspace'
import AppCard from '@/components/ui/AppCard.vue'
import AppSpinner from '@/components/ui/AppSpinner.vue'
import CommandPalette from '@/components/modals/CommandPalette.vue'
import PluginManagerPanel from '@/components/plugins/PluginManagerPanel.vue'
import ExecutionPanel from '@/components/execution/ExecutionPanel.vue'
import AlertsPanel from '@/components/editor/AlertsPanel.vue'
import TimelineEditor from '@/components/editor/TimelineEditor.vue'
import PreviewPanel from '@/components/editor/PreviewPanel.vue'
import { useSubtitleStore } from '@/stores/subtitle'
import SettingsModal from '@/components/modals/SettingsModal.vue'
import ShortcutsCheatSheet from '@/components/modals/ShortcutsCheatSheet.vue'
import CanvasSettingsModal from '@/components/modals/CanvasSettingsModal.vue'
import ClipUploadModal from '@/components/modals/ClipUploadModal.vue'
import TextOverlayModal from '@/components/modals/TextOverlayModal.vue'
import DiagnosticsModal from '@/components/modals/DiagnosticsModal.vue'
import { executionService } from '@/services/executionService'
import { projectService } from '@/services/projectService'
import { useKeyframes } from '@/composables/useKeyframes'
import { useKeyframeEditors } from '@/composables/useKeyframeEditors'
import { useSubtitleSync } from '@/composables/useSubtitleSync'
import { useDirectorOperations, type OpInput } from '@/composables/useDirectorOperations'
import { useEditorCommands } from '@/composables/useEditorCommands'
import { useEditorBootstrap } from '@/composables/useEditorBootstrap'
import { toError } from '@/utils/toError'
import KeyframeValueEditor from '@/components/editor/KeyframeValueEditor.vue'
import KeyframeCurveEditor from '@/components/editor/KeyframeCurveEditor.vue'
import { OP } from '@/constants/operation-types'
import type { AnimatedProperty, EasingType, KeyframeData, BezierControlPoint, AddKeyframePayload } from '@/types/director-keyframe'
import type { DirectorAsset } from '@/types/director-project'
import type { DirectorPatch } from '@/types/director-patch'
import type { DirectorExecution, DirectorArtifact } from '@/types/director-execution'

const route = useRoute()
const router = useRouter()
const projectStore = useProjectStore()
const patchStore = usePatchStore()
const executionStore = useExecutionStore()
const editorStore = useEditorStore()
const timelineStore = useTimelineStore()
const modal = useModal()
const auth = useAuthStore()
const subtitleStore = useSubtitleStore()
const ws = useWorkspaceStore()
const pluginPanelOpen = ref(false)

// Responsive: on narrow viewports auto-collapse side docks into rails so the
// center (preview/timeline) stays usable. Only collapses — never force-expands —
// so a desktop user's expanded layout is preserved. (Full overlay drawers land
// with the EditorWorkspace extraction in Phase 4 — see docs/refactor/02-editor-ia.md.)
const isNarrow = useMediaQuery('(max-width: 1024px)')
watch(isNarrow, (narrow) => {
  if (narrow) {
    ws.leftCollapsed = true
    ws.rightCollapsed = true
  }
}, { immediate: true })

type EditorMode = 'edit' | 'ai'
const editorMode = ref<EditorMode>('edit')

// Workspace presets — drive both the right-dock content (Inspector vs Copilot)
// and dock visibility. Shown as a segmented control in the topbar centre.
type WorkspacePreset = 'edit' | 'copilot' | 'review'
const workspacePresetOptions: { value: string; label: string; title: string }[] = [
  { value: 'edit', label: 'Edit', title: 'Media · Preview/Timeline · Inspector' },
  { value: 'copilot', label: 'Copilot', title: 'Preview/Timeline · AI Copilot' },
  { value: 'review', label: 'Review', title: 'Preview/Timeline only' },
]
// Derived from actual layout so the highlight never lies; '' = custom (no match),
// which leaves all options clickable.
const workspacePreset = computed<WorkspacePreset | ''>(() => {
  if (ws.leftCollapsed && ws.rightCollapsed) return 'review'
  if (editorMode.value === 'ai' && !ws.rightCollapsed) return 'copilot'
  if (editorMode.value === 'edit' && !ws.leftCollapsed && !ws.rightCollapsed) return 'edit'
  return ''
})
function applyWorkspacePreset(p: string) {
  if (p === 'edit') {
    editorMode.value = 'edit'
    ws.leftCollapsed = false
    ws.rightCollapsed = false
  } else if (p === 'copilot') {
    editorMode.value = 'ai'
    ws.leftCollapsed = true
    ws.rightCollapsed = false
  } else if (p === 'review') {
    ws.leftCollapsed = true
    ws.rightCollapsed = true
  }
}

const projectId = computed(() => route.params.projectId as string)

// Server data → stores, real-time wiring, mount-time init + project guard.
const { assetsData, refetchAssets, isDataReady, currentProject } = useEditorBootstrap(projectId)


// ── Artifact preview ──
const previewArtifactUrl = ref<string | null>(null)
const previewLoading = ref(false)

async function loadPreviewArtifact() {
  const exec = executionStore.latestSucceeded
  if (!exec || exec.artifacts.length === 0) return
  const art = exec.artifacts[0]
  previewLoading.value = true
  try {
    const blob = await executionService.downloadArtifact(projectId.value, exec.executionId, art.artifactId)
    if (previewArtifactUrl.value) URL.revokeObjectURL(previewArtifactUrl.value)
    previewArtifactUrl.value = URL.createObjectURL(blob)

    // Auto-promote the first artifact to a project asset so it appears in
    // the media bin and can be dragged onto the timeline for reuse.
    autoPromoteArtifact(exec, art)
  } catch (e: unknown) {
    toast.error('Failed to load preview: ' + toError(e).message)
  } finally {
    previewLoading.value = false
  }
}

/** Promote an execution artifact to a permanent project asset (fire-and-forget). */
async function autoPromoteArtifact(exec: DirectorExecution, art: DirectorArtifact) {
  try {
    await executionService.promoteArtifact(projectId.value, exec.executionId, art.artifactId)
    refetchAssets()
  } catch (e: unknown) {
    // Don't fail the render — the preview still works. Warn only.
    console.warn('[DirectorEditorPage] Auto-promote artifact failed:', toError(e).message)
  }
}

watch(() => executionStore.latestSucceeded, (exec) => {
  if (exec && exec.artifacts.length > 0) {
    loadPreviewArtifact()
  } else {
    if (previewArtifactUrl.value) URL.revokeObjectURL(previewArtifactUrl.value)
    previewArtifactUrl.value = null
  }
})

// ── Source video preview (when a clip is selected) ──
const sourceVideoUrl = ref<string | null>(null)

watch(() => editorStore.selectedClipIds, async (ids) => {
  // Revoke previous blob URL
  if (sourceVideoUrl.value && sourceVideoUrl.value.startsWith('blob:')) {
    URL.revokeObjectURL(sourceVideoUrl.value)
  }
  sourceVideoUrl.value = null

  if (ids.length !== 1) return
  const clipId = ids[0]
  const clip = timelineStore.clips.find((c) => c.patchOperationId === clipId)
  if (!clip) return
  // Only load for video assets
  const asset = projectStore.assets.find((a: DirectorAsset) => a.assetId === clip.assetId)
  if (!asset || !asset.contentType.startsWith('video/')) return
  try {
    const blob = await projectService.downloadAsset(projectId.value, clip.assetId)
    sourceVideoUrl.value = URL.createObjectURL(blob)
  } catch (e: unknown) {
    toast.error('Failed to load source video: ' + toError(e).message)
  }
}, { immediate: true })

onUnmounted(() => {
  if (previewArtifactUrl.value) URL.revokeObjectURL(previewArtifactUrl.value)
  if (sourceVideoUrl.value && sourceVideoUrl.value.startsWith('blob:')) {
    URL.revokeObjectURL(sourceVideoUrl.value)
  }
})
// ── end preview ──

const { mutateAsync: createPatch } = useCreatePatch()
const addOp = useAddPatchOperation(projectId.value)
const removeLastOp = useRemoveLastPatchOperation(projectId.value)
const ops = useDirectorOperations(projectId)

// ── Keyframes ──
const { keyframesByClip } = useKeyframes()
const {
  kfEditClipId, kfEditProperty, kfEditTimeSeconds, kfEditValue, kfEditEasing, kfEditorVisible,
  openKeyframeEditor, closeKeyframeEditor,
  curveEditClipId, curveEditProperty, curveEditKeyframes, curveEditorVisible, curveEditPlayheadTime,
  openCurveEditor, closeCurveEditor,
} = useKeyframeEditors(keyframesByClip)

async function handleUndo() {
  if (!editorStore.canUndo) return
  const group = editorStore.popUndoGroup()
  if (!group) return
  const pid = projectId.value
  if (!pid) { toast.error('No project ID'); return }
  const patch = patchStore.draftPatch
  if (!patch) {
    editorStore.pushRedoGroup(group)
    toast.error('Patch already submitted — undo not available')
    return
  }
  try {
    for (const _op of group.operations) {
      await removeLastOp.mutateAsync(patch.patchId)
    }
    editorStore.pushRedoGroup(group)
    timelineStore.bumpEpoch()
  } catch (e: unknown) {
    console.error('handleUndo error:', toError(e))
    toast.error(toError(e).message || 'Failed to undo')
  }
}

async function handleRedo() {
  if (!editorStore.canRedo) return
  const group = editorStore.popRedoGroup()
  if (!group) return
  const pid = projectId.value
  if (!pid) { toast.error('No project ID'); return }
  const patch = patchStore.draftPatch
  if (!patch) {
    toast.error('Patch already submitted — redo not available')
    return
  }
  try {
    for (const op of group.operations) {
      await addOp.mutateAsync({ patchId: patch.patchId, operation: op })
    }
    editorStore.pushUndoGroup(group)
    timelineStore.bumpEpoch()
  } catch (e: unknown) {
    console.error('handleRedo error:', toError(e))
    toast.error(toError(e).message || 'Failed to redo')
  }
}

async function handleSuggestionApplied(suggestion: {
  operationType: string
  operationVersion: number
  pluginKey: string | null
  payloadJson: string
}) {
  editorStore.startActionGroup()
  try {
    const pid = projectId.value
    const list = patchStore.patches
    let activePatch = list.find((p: DirectorPatch) => p.status === 'draft' && p.projectId === pid)
    if (!activePatch) {
      activePatch = await createPatch(pid)
    }
    const opData = {
      operationType: suggestion.operationType,
      operationVersion: suggestion.operationVersion,
      pluginKey: suggestion.pluginKey,
      payloadJson: suggestion.payloadJson,
      outputs: null,
    }
    await addOp.mutateAsync({ patchId: activePatch.patchId, operation: opData })
    editorStore.pushOperationToGroup(opData)
    timelineStore.bumpEpoch()
    editorStore.endActionGroup()
    toast.success(`Applied: ${suggestion.operationType}`)
  } catch (e: unknown) {
    editorStore.cancelActionGroup()
    console.error('handleSuggestionApplied error:', toError(e))
    toast.error(toError(e).message || 'Failed to apply suggestion')
  }
}

// ── Track operations ──

async function handleUpdateTrack(trackId: string, props: Record<string, unknown>) {
  await ops.apply([{ operationType: OP.UPDATE_TRACK, payload: { trackId, props } }], { error: 'Failed to update track' })
}

async function handleReorderTrack(trackId: string, newIndex: number) {
  await ops.apply([{ operationType: OP.REORDER_TRACK, payload: { trackId, newIndex } }], { error: 'Failed to reorder track' })
}

// ── Timeline operations ──

async function handleAddToTimeline(assetId: string, trackIndex: number, startSeconds: number) {
  const asset = projectStore.assets.find((a: DirectorAsset) => a.assetId === assetId)
  await ops.apply(
    [{ operationType: 'add-asset-to-timeline', payload: { assetId, trackIndex, startSeconds, sourceInSeconds: 0, durationSeconds: asset?.durationSeconds ?? 5 } }],
    { success: `Added ${asset?.name ?? 'asset'} to timeline`, error: 'Failed to add asset to timeline' },
  )
}

async function handleMoveClip(clipId: string, startSeconds: number, trackIndex: number) {
  await ops.apply([{ operationType: 'move-clip', payload: { targetOperationId: clipId, trackIndex, startSeconds } }], { error: 'Failed to move clip' })
}

async function handleTrimClip(clipId: string, startSeconds: number, sourceInSeconds: number, durationSeconds: number) {
  const clip = timelineStore.clips.find((c) => c.patchOperationId === clipId)
  if (!clip) return
  const list: OpInput[] = []
  // Ripple trim: shift subsequent clips by the duration delta
  if (editorStore.rippleMode) {
    const durationDelta = durationSeconds - clip.durationSeconds
    if (durationDelta !== 0) {
      const clipEnd = clip.startSeconds + clip.durationSeconds
      for (const sc of timelineStore.clips.filter((c) => c.startSeconds >= clipEnd && c.patchOperationId !== clipId)) {
        list.push({ operationType: 'move-clip', payload: { targetOperationId: sc.patchOperationId, startSeconds: sc.startSeconds + durationDelta, trackIndex: sc.trackIndex } })
      }
    }
  }
  list.push({ operationType: 'trim-clip', payload: { targetOperationId: clipId, assetId: clip.assetId, startSeconds, sourceInSeconds, durationSeconds } })
  await ops.apply(list, { error: 'Failed to trim clip' })
}

async function handleRemoveClip(clipIds: string[]) {
  const list: OpInput[] = []
  // Ripple delete: shift clips to the right left by the removed gap
  if (editorStore.rippleMode) {
    const removedClips = timelineStore.clips.filter((c) => clipIds.includes(c.patchOperationId))
    if (removedClips.length > 0) {
      const sorted = [...removedClips].sort((a, b) => a.startSeconds - b.startSeconds)
      const minStart = sorted[0].startSeconds
      const totalGap = sorted.reduce((sum, c) => sum + c.durationSeconds, 0)
      for (const sc of timelineStore.clips.filter((c) => c.startSeconds >= minStart && !clipIds.includes(c.patchOperationId))) {
        list.push({ operationType: 'move-clip', payload: { targetOperationId: sc.patchOperationId, startSeconds: sc.startSeconds - totalGap, trackIndex: sc.trackIndex } })
      }
    }
  }
  for (const clipId of clipIds) list.push({ operationType: 'remove-clip', payload: { targetOperationId: clipId } })
  const label = clipIds.length === 1 ? 'Clip' : `${clipIds.length} clips`
  await ops.apply(list, { success: `${label} queued for removal`, error: 'Failed to remove clip' })
}
async function handleSetClipTransform(clipId: string, transform: { posX: number; posY: number; scale: number; rotation: number; opacity: number }) {
  await ops.apply([{ operationType: OP.SET_CLIP_TRANSFORM, payload: { targetOperationId: clipId, ...transform } }], { error: 'Failed to save clip transform' })
}

async function handleSetClipSpeed(clipId: string, speed: number) {
  await ops.apply([{ operationType: OP.SET_CLIP_SPEED, payload: { targetOperationId: clipId, speed } }], { error: 'Failed to set clip speed' })
}

async function handleSetClipVolume(clipId: string, volume: number) {
  await ops.apply([{ operationType: OP.SET_CLIP_VOLUME, payload: { targetOperationId: clipId, volume } }], { error: 'Failed to set clip volume' })
}

async function handleSetClipMotionBlur(clipId: string, amount: number) {
  await ops.apply([{ operationType: OP.SET_CLIP_MOTION_BLUR, payload: { targetOperationId: clipId, amount } }], { error: 'Failed to set motion blur' })
}

async function handleSetClipFade(clipId: string, fadeInSeconds: number, fadeOutSeconds: number) {
  await ops.apply([{ operationType: OP.SET_CLIP_FADE, payload: { targetOperationId: clipId, fadeInSeconds, fadeOutSeconds } }], { error: 'Failed to set clip fade' })
}

async function handleAddMarker(time: number) {
  const markerId = crypto.randomUUID()
  await ops.apply([{ operationType: OP.ADD_MARKER, payload: { markerId, time, label: 'Marker', color: '#a78bfa' } }], { error: 'Failed to add marker' })
}

async function handleRemoveMarker(markerId: string) {
  await ops.apply([{ operationType: OP.REMOVE_MARKER, payload: { markerId } }], { error: 'Failed to remove marker' })
}

async function handleSplitClip(clipId: string, splitTime: number) {
  await ops.apply([{ operationType: OP.SPLIT_CLIP, payload: { targetOperationId: clipId, splitTime } }], { success: 'Clip split', error: 'Failed to split clip' })
}

/** Split the currently selected clip at the playhead position. */
function splitSelectedClip() {
  if (editorStore.selectedClipIds.length !== 1) {
    toast.error('Select a single clip to split')
    return
  }
  const clipId = editorStore.selectedClipIds[0]
  const clip = timelineStore.clips.find((c) => c.patchOperationId === clipId)
  if (!clip) return
  const playhead = editorStore.playheadTime
  const splitTime = playhead - clip.startSeconds
  if (splitTime <= 0 || splitTime >= clip.durationSeconds) {
    toast.error('Playhead must be inside the clip to split')
    return
  }
  handleSplitClip(clipId, splitTime)
}

/** Context-menu "Ask AI about this clip": select it and switch the right dock to Copilot. */
function handleAskAiAboutClip(clipId: string) {
  editorStore.selectClip(clipId)
  editorMode.value = 'ai'
  ws.rightCollapsed = false
}
/** Merge consecutive clips on the same track into one, removing the originals. */
async function handleMergeClips(clipIds: string[]) {
  if (clipIds.length < 2) {
    toast.error('Need at least 2 clips to merge')
    return
  }
  const mergeClips = clipIds
    .map((id) => timelineStore.clips.find((c) => c.patchOperationId === id))
    .filter((c): c is NonNullable<typeof c> => c !== undefined)
    .sort((a, b) => a.startSeconds - b.startSeconds)

  if (mergeClips.length < 2) return
  const trackId = mergeClips[0].trackId
  if (mergeClips.some((c) => c.trackId !== trackId)) {
    toast.error('All clips must be on the same track to merge')
    return
  }

  const list: OpInput[] = [
    {
      operationType: OP.MERGE_CLIPS,
      payload: {
        clipIds: mergeClips.map((c) => c.patchOperationId),
        mergedStartSeconds: mergeClips[0].startSeconds,
        mergedDurationSeconds: mergeClips.reduce((sum, c) => sum + c.durationSeconds, 0),
        mergedSourceInSeconds: mergeClips[0].sourceInSeconds,
        trackId,
      },
    },
    // Remove originals — merge replaces them
    ...mergeClips.map((clip) => ({ operationType: 'remove-clip', payload: { targetOperationId: clip.patchOperationId } })),
  ]
  if (await ops.apply(list, { success: `Merged ${mergeClips.length} clips`, error: 'Failed to merge clips' })) {
    editorStore.deselectAll()
  }
}

async function handleAddTransition(fromOpId: string, toOpId: string, type: string, duration: number) {
  await ops.apply(
    [{ operationType: OP.ADD_TRANSITION, payload: { transitionId: crypto.randomUUID(), fromOpId, toOpId, type, duration } }],
    { success: 'Transition added', error: 'Failed to add transition' },
  )
}

async function handleUpdateTransition(transitionId: string, type: string, duration: number) {
  const tr = timelineStore.transitions.find((t) => t.transitionId === transitionId)
  if (!tr) return
  // No atomic update op — remove the old transition and add a replacement.
  const newId = crypto.randomUUID()
  const ok = await ops.apply([
    { operationType: OP.REMOVE_TRANSITION, payload: { transitionId } },
    { operationType: OP.ADD_TRANSITION, payload: { transitionId: newId, fromOpId: tr.fromOpId, toOpId: tr.toOpId, type, duration } },
  ], { success: 'Transition updated', error: 'Failed to update transition' })
  if (ok) editorStore.selectTransition(newId)
}

async function handleRemoveTransition(transitionId: string) {
  await ops.apply([{ operationType: OP.REMOVE_TRANSITION, payload: { transitionId } }], { success: 'Transition removed', error: 'Failed to remove transition' })
}

// ── Keyframe operations ──

async function handleAddKeyframe(clipId: string, property: AnimatedProperty, timeSeconds: number, value: number) {
  await ops.apply([{ operationType: OP.ADD_KEYFRAME, payload: { targetOperationId: clipId, property, timeSeconds, value, easing: 'linear' } }], { error: 'Failed to add keyframe' })
}

async function handleAddSpotlight(clipId: string, params: {
  x: number; y: number; w: number; h: number; feather: number; intensity: number
  startSeconds: number | null; durationSeconds: number | null
}) {
  const payload: Record<string, unknown> = {
    targetOperationId: clipId,
    x: params.x, y: params.y, w: params.w, h: params.h,
    feather: params.feather, intensity: params.intensity,
  }
  if (params.startSeconds != null) payload.startSeconds = params.startSeconds
  if (params.durationSeconds != null) payload.durationSeconds = params.durationSeconds
  await ops.apply([{ operationType: OP.ADD_SPOTLIGHT, payload }], { success: 'Focus blur added', error: 'Failed to add focus blur' })
}

interface TextOverlayPayload {
  text: string
  fontSize: number
  color: string
  x: number
  y: number
  startSeconds: number
  durationSeconds: number
  outlineWidth: number
  outlineColor: string
  backgroundColor?: string
  backgroundOpacity: number
  bold: boolean
  animation: string
}

async function handleAddText(payload: TextOverlayPayload) {
  if (!payload.text?.trim()) return
  await ops.apply([{ operationType: OP.ADD_TEXT, payload: { ...payload } }], { success: 'Text overlay added at playhead', error: 'Failed to add text overlay' })
}

async function handleRemoveKeyframe(clipId: string, property: AnimatedProperty) {
  const clipKfs = keyframesByClip.value.get(clipId)?.get(property)
  if (!clipKfs || clipKfs.length === 0) return
  const playheadClipLocal = editorStore.playheadTime - (timelineStore.clips.find(c => c.patchOperationId === clipId)?.startSeconds ?? 0)
  const kf = clipKfs.find(k => Math.abs(k.timeSeconds - playheadClipLocal) < 0.05)
  if (!kf) return
  await ops.apply([{ operationType: OP.REMOVE_KEYFRAME, payload: { targetOperationId: kf.patchOperationId } }], { error: 'Failed to remove keyframe' })
}

async function handleUpdateKeyframe(clipId: string, property: AnimatedProperty, timeSeconds: number, newValue: number, newEasing: EasingType, cp1?: BezierControlPoint, cp2?: BezierControlPoint) {
  const clipKfs = keyframesByClip.value.get(clipId)?.get(property)
  const oldKf = clipKfs?.find(k => Math.abs(k.timeSeconds - timeSeconds) < 0.05)
  const addPayload: AddKeyframePayload = { targetOperationId: clipId, property, timeSeconds, value: newValue, easing: newEasing }
  if (cp1) addPayload.controlPoint1 = cp1
  if (cp2) addPayload.controlPoint2 = cp2
  const list: OpInput[] = []
  // Remove old keyframe, then add the updated one (no atomic update op exists)
  if (oldKf) list.push({ operationType: OP.REMOVE_KEYFRAME, payload: { targetOperationId: oldKf.patchOperationId } })
  list.push({ operationType: OP.ADD_KEYFRAME, payload: { ...addPayload } })
  if (await ops.apply(list, { error: 'Failed to update keyframe' })) closeKeyframeEditor()
}

async function handleDeleteKeyframe(clipId: string, property: AnimatedProperty, timeSeconds: number) {
  const clipKfs = keyframesByClip.value.get(clipId)?.get(property)
  const kf = clipKfs?.find(k => Math.abs(k.timeSeconds - timeSeconds) < 0.05)
  if (!kf) return
  if (await ops.apply([{ operationType: OP.REMOVE_KEYFRAME, payload: { targetOperationId: kf.patchOperationId } }], { error: 'Failed to delete keyframe' })) {
    closeKeyframeEditor()
  }
}

async function handleApplyAnimationPreset(
  clipId: string,
  keyframes: { property: AnimatedProperty; time: number; value: number; easing: EasingType }[],
) {
  await ops.apply(
    keyframes.map((kf) => ({ operationType: OP.ADD_KEYFRAME, payload: { targetOperationId: clipId, property: kf.property, timeSeconds: kf.time, value: kf.value, easing: kf.easing } })),
    { success: 'Animation preset applied', error: 'Failed to apply preset' },
  )
}

// ── end timeline operations ──

// Command palette + global hotkeys (registered on mount inside the composable).
useEditorCommands({
  pluginPanelOpen,
  editorMode,
  modal,
  router,
  onSplit: splitSelectedClip,
  onUndo: handleUndo,
  onRedo: handleRedo,
})

// ── Subtitle operations ──
const { loadVtt: handleLoadSubtitleVtt } = useSubtitleSync(projectId, assetsData)

async function handleSubtitleApplyChanges() {
  const s = subtitleStore.style
  const payload = {
    srtContent: subtitleStore.toSrt(),
    fontName: s.fontName,
    fontSize: s.fontSize,
    bold: s.bold,
    primaryColor: s.primaryColor,
    outlineColor: s.outlineColor,
    outlineWidth: s.outlineWidth,
    bgColor: s.bgColor,
    bgOpacity: s.bgOpacity,
    position: s.position,
    marginBottom: s.marginBottom,
    marginSide: s.marginSide,
  }
  if (await ops.apply([{ operationType: 'add-subtitle-track', payload }], { success: 'Subtitle changes queued for render', error: 'Failed to apply subtitle changes' })) {
    subtitleStore.markClean()
  }
}
// ── end subtitle operations ──
</script>

<template>
  <AppShell :title="currentProject?.name ?? ''" subtitle="Editor">
    <template #mode-bar>
      <AppSegmentedControl
        :model-value="workspacePreset"
        :options="workspacePresetOptions"
        label="Workspace preset"
        @update:model-value="applyWorkspacePreset"
      />
    </template>

    <template #topbar-actions>
      <!-- Render + executions drawer (moved out of the bottom panel to free vertical space) -->
      <ExecutionPanel
        :projectId="projectId"
        :activePatch="patchStore.activeEditPatch"
      />
      <!-- Alerts drawer (failed assets) — was an always-on banner above the workspace -->
      <AlertsPanel />
      <span class="w-px h-5 bg-surface-border mx-0.5" aria-hidden="true" />

      <AppIconButton label="Add text overlay at playhead" @click="modal.open('text-overlay')">
        <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <polyline points="4 7 4 4 20 4 20 7" />
          <line x1="9" y1="20" x2="15" y2="20" />
          <line x1="12" y1="4" x2="12" y2="20" />
        </svg>
      </AppIconButton>

      <AppIconButton label="Plugin Manager" @click="pluginPanelOpen = true">
        <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M19.439 7.85c-.049.322.059.648.289.878l1.568 1.568c.47.47.706 1.087.706 1.704s-.235 1.233-.706 1.704l-1.611 1.611a.98.98 0 0 1-.837.276c-.47-.07-.802-.48-.968-.925a2.501 2.501 0 1 0-3.214 3.214c.446.166.855.497.925.968a.979.979 0 0 1-.276.837l-1.61 1.61a2.404 2.404 0 0 1-1.705.707 2.402 2.402 0 0 1-1.704-.706l-1.568-1.568a1.026 1.026 0 0 0-.877-.29c-.493.074-.84.504-1.02.968a2.5 2.5 0 1 1-3.237-3.237c.464-.18.894-.527.967-1.02a1.026 1.026 0 0 0-.289-.877l-1.568-1.568A2.402 2.402 0 0 1 1.998 12c0-.617.236-1.234.706-1.704L4.23 8.77c.24-.24.581-.353.917-.303.515.077.877.528 1.073 1.01a2.5 2.5 0 1 0 3.259-3.259c-.482-.196-.933-.558-1.01-1.073-.05-.336.062-.676.303-.917l1.525-1.525A2.402 2.402 0 0 1 12 1.998c.617 0 1.234.236 1.704.706l1.568 1.568c.23.23.556.338.877.29.493-.074.84-.504 1.02-.968a2.5 2.5 0 1 1 3.237 3.237c-.464.18-.894.527-.967 1.02Z" />
        </svg>
      </AppIconButton>

      <router-link to="/director/projects">
        <AppIconButton label="Projects">
          <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
            <path d="m3 9 9-7 9 7v11a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z" />
            <polyline points="9 22 9 12 15 12 15 22" />
          </svg>
        </AppIconButton>
      </router-link>
    </template>

    <div class="h-full p-5 overflow-hidden flex flex-col gap-3.5">
      <div v-if="!isDataReady" class="flex-1 flex items-center justify-center">
        <AppSpinner size="lg" />
      </div>

      <template v-else>
        <!-- Failed-asset alerts moved to a topbar trigger + bottom drawer (AlertsPanel). -->

        <!-- Unified workspace: resizable docks (Media · Preview/Timeline · Inspector|Copilot) -->
        <div class="flex-1 min-h-0 flex gap-2">
          <!-- Collapsed left rail -->
          <button
            v-if="ws.leftCollapsed"
            class="shrink-0 w-9 rounded-xl border border-surface-border bg-surface-2 flex flex-col items-center gap-3 pt-2.5 text-text-muted hover:text-text-strong hover:border-accent/30 transition-colors"
            title="Expand Media"
            @click="ws.toggleLeft()"
          >
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="9 18 15 12 9 6" /></svg>
            <span class="[writing-mode:vertical-rl] text-[0.6rem] font-bold tracking-[0.16em] uppercase">Media</span>
          </button>

          <!-- auto-save-id bumped to -h2: the pre-`order` layout persisted under
               "director-ws-h" recorded panels in the wrong order, mapping saved
               sizes onto the wrong panels (resize felt inverted/linked). A new key
               abandons that stale data so existing users get a correct fresh layout. -->
          <SplitterGroup direction="horizontal" auto-save-id="director-ws-h2" class="flex-1 min-w-0">
            <!-- LEFT dock: Media -->
            <!-- id + order are required by reka-ui because this panel is conditionally
                 rendered (v-if); without them sizes get mis-restored and panels behave
                 as if "linked". -->
            <SplitterPanel v-if="!ws.leftCollapsed && !isNarrow" id="ws-left" :order="1" :default-size="18" :min-size="12" :max-size="32" class="min-w-0">
              <MediaDockBody
                :assets="projectStore.assets"
                @collapse="ws.toggleLeft()"
                @addAsset="(asset: DirectorAsset) => handleAddToTimeline(asset.assetId, 0, timelineStore.editDuration)"
                @openUpload="modal.open('clip-upload')"
                @loadSubtitleVtt="handleLoadSubtitleVtt"
              />
            </SplitterPanel>
            <AppResizeHandle v-if="!ws.leftCollapsed && !isNarrow" />

            <!-- CENTER: Preview / Timeline + Execution -->
            <SplitterPanel id="ws-center" :order="2" :default-size="58" :min-size="34" class="min-w-0">
              <SplitterGroup direction="vertical" auto-save-id="director-ws-v" class="h-full">
                <SplitterPanel :default-size="60" :min-size="25" class="min-h-0">
                  <PreviewPanel
                    mode="composite"
                    class="h-full"
                    :projectId="projectId"
                    :tracks="timelineStore.tracks"
                    :sourceUrl="sourceVideoUrl"
                    :artifactUrl="previewArtifactUrl"
                    :loading="previewLoading"
                    :durationSeconds="timelineStore.editDuration"
                    @setClipTransform="handleSetClipTransform"
                  />
                </SplitterPanel>
                <AppResizeHandle />
                <SplitterPanel :default-size="40" :min-size="18" class="min-h-0">
                  <AppCard variant="default" class="h-full min-h-0 flex flex-col gap-3 overflow-hidden">
                    <TimelineEditor
                      :tracks="timelineStore.tracks"
                      :durationSeconds="timelineStore.editDuration"
                      :clipCount="timelineStore.clips.length"
                      :transitions="timelineStore.transitions"
                      :keyframesByClip="keyframesByClip"
                      :projectId="projectId"
                      @moveClip="handleMoveClip"
                      @trimClip="handleTrimClip"
                      @removeClip="handleRemoveClip"
                      @addClip="handleAddToTimeline"
                      @addTransition="handleAddTransition"
                      @undo="handleUndo"
                      @redo="handleRedo"
                      @updateTrack="handleUpdateTrack"
                      @reorderTrack="handleReorderTrack"
                      @openKeyframeEditor="openKeyframeEditor"
                      @openCurveEditor="openCurveEditor"
                      @splitClip="splitSelectedClip"
                      @setClipSpeed="handleSetClipSpeed"
                      @askAiAboutClip="handleAskAiAboutClip"
                      @setClipFade="handleSetClipFade"
                      @bladeSplit="handleSplitClip"
                      @addMarker="handleAddMarker"
                      @removeMarker="handleRemoveMarker"
                      @importMedia="modal.open('clip-upload')"
                      @askAi="() => { editorMode = 'ai'; ws.rightCollapsed = false }"
                    />
                  </AppCard>
                </SplitterPanel>
              </SplitterGroup>
            </SplitterPanel>

            <!-- RIGHT dock: Inspector (edit) / Copilot (ai) -->
            <AppResizeHandle v-if="!ws.rightCollapsed && !isNarrow" />
            <SplitterPanel v-if="!ws.rightCollapsed && !isNarrow" id="ws-right" :order="3" :default-size="24" :min-size="16" :max-size="42" class="min-w-0">
              <ContextDockBody
                :mode="editorMode"
                :projectId="projectId"
                @collapse="ws.toggleRight()"
                @suggestion-applied="handleSuggestionApplied"
                @setClipTransform="handleSetClipTransform"
                @setClipSpeed="handleSetClipSpeed"
                @setClipVolume="handleSetClipVolume"
                @splitClip="handleSplitClip"
                @mergeClips="handleMergeClips"
                @addTransition="handleAddTransition"
                @updateTransition="handleUpdateTransition"
                @removeTransition="handleRemoveTransition"
                @addKeyframe="handleAddKeyframe"
                @removeKeyframe="handleRemoveKeyframe"
                @openKeyframeEditor="openKeyframeEditor"
                @applyAnimationPreset="handleApplyAnimationPreset"
                @addSpotlight="handleAddSpotlight"
                @setClipMotionBlur="handleSetClipMotionBlur"
                @applyChanges="handleSubtitleApplyChanges"
              />
            </SplitterPanel>
          </SplitterGroup>

          <!-- Collapsed right rail -->
          <button
            v-if="ws.rightCollapsed"
            class="shrink-0 w-9 rounded-xl border border-surface-border bg-surface-2 flex flex-col items-center gap-3 pt-2.5 text-text-muted hover:text-text-strong hover:border-accent/30 transition-colors"
            :title="`Expand ${editorMode === 'ai' ? 'Copilot' : 'Inspector'}`"
            @click="ws.toggleRight()"
          >
            <svg class="w-4 h-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><polyline points="15 18 9 12 15 6" /></svg>
            <span class="[writing-mode:vertical-rl] text-[0.6rem] font-bold tracking-[0.16em] uppercase">{{ editorMode === 'ai' ? 'Copilot' : 'Inspector' }}</span>
          </button>

          <!-- Narrow screens: side docks float over the center as overlay drawers
               instead of consuming layout width (see isNarrow auto-collapse above). -->
          <EditorDrawer v-if="isNarrow && !ws.leftCollapsed" side="left" @close="ws.toggleLeft()">
            <MediaDockBody
              :assets="projectStore.assets"
              @collapse="ws.toggleLeft()"
              @addAsset="(asset: DirectorAsset) => handleAddToTimeline(asset.assetId, 0, timelineStore.editDuration)"
              @openUpload="modal.open('clip-upload')"
              @loadSubtitleVtt="handleLoadSubtitleVtt"
            />
          </EditorDrawer>
          <EditorDrawer v-if="isNarrow && !ws.rightCollapsed" side="right" @close="ws.toggleRight()">
            <ContextDockBody
              :mode="editorMode"
              :projectId="projectId"
              @collapse="ws.toggleRight()"
              @suggestion-applied="handleSuggestionApplied"
              @setClipTransform="handleSetClipTransform"
              @setClipSpeed="handleSetClipSpeed"
              @setClipVolume="handleSetClipVolume"
              @splitClip="handleSplitClip"
              @mergeClips="handleMergeClips"
              @addTransition="handleAddTransition"
              @updateTransition="handleUpdateTransition"
              @removeTransition="handleRemoveTransition"
              @addKeyframe="handleAddKeyframe"
              @removeKeyframe="handleRemoveKeyframe"
              @openKeyframeEditor="openKeyframeEditor"
              @applyAnimationPreset="handleApplyAnimationPreset"
              @addSpotlight="handleAddSpotlight"
              @setClipMotionBlur="handleSetClipMotionBlur"
              @applyChanges="handleSubtitleApplyChanges"
            />
          </EditorDrawer>
        </div>
      </template>
    </div>
  </AppShell>

  <!-- Modals -->
  <SettingsModal :open="modal.isOpen('settings')" @close="modal.close('settings')" />
  <ShortcutsCheatSheet :open="modal.isOpen('shortcuts')" @close="modal.close('shortcuts')" />
  <CanvasSettingsModal :open="modal.isOpen('canvas-settings')" :projectId="projectId" @close="modal.close('canvas-settings')" />
  <ClipUploadModal :open="modal.isOpen('clip-upload')" :projectId="projectId" @close="modal.close('clip-upload')" />
  <TextOverlayModal
    :open="modal.isOpen('text-overlay')"
    :defaultStart="editorStore.playheadTime"
    @submit="handleAddText"
    @close="modal.close('text-overlay')"
  />
  <DiagnosticsModal :open="modal.isOpen('diagnostics')" :projectId="projectId" @close="modal.close('diagnostics')" />
  <CommandPalette />
  <PluginManagerPanel :open="pluginPanelOpen" @close="pluginPanelOpen = false" />

  <!-- Keyframe value editor popover -->
  <KeyframeValueEditor
    v-if="kfEditorVisible && kfEditClipId && kfEditProperty"
    :clipId="kfEditClipId"
    :property="kfEditProperty"
    :timeSeconds="kfEditTimeSeconds"
    :value="kfEditValue"
    :easing="kfEditEasing"
    @update="(newValue, newEasing) => handleUpdateKeyframe(kfEditClipId!, kfEditProperty!, kfEditTimeSeconds, newValue, newEasing)"
    @delete="handleDeleteKeyframe(kfEditClipId!, kfEditProperty!, kfEditTimeSeconds)"
    @close="closeKeyframeEditor"
    @openCurveEditor="openCurveEditor(kfEditClipId!, kfEditProperty!)"
  />

  <!-- Keyframe curve editor -->
  <KeyframeCurveEditor
    v-if="curveEditorVisible && curveEditClipId && curveEditProperty"
    :clipId="curveEditClipId"
    :property="curveEditProperty"
    :keyframes="curveEditKeyframes"
    :playheadTime="curveEditPlayheadTime"
    @updateKeyframe="(kfId, timeSeconds, value, easing, cp1, cp2) => handleUpdateKeyframe(curveEditClipId!, curveEditProperty!, timeSeconds, value, easing, cp1, cp2)"
    @addKeyframe="(timeSeconds, value) => handleAddKeyframe(curveEditClipId!, curveEditProperty!, timeSeconds, value)"
    @deleteKeyframe="(kfId) => handleDeleteKeyframe(curveEditClipId!, curveEditProperty!, curveEditKeyframes.find(k => k.patchOperationId === kfId)?.timeSeconds ?? 0)"
    @close="closeCurveEditor"
  />
</template>
