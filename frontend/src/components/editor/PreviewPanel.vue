<script setup lang="ts">
import { computed, ref, watch, onMounted, onUnmounted } from 'vue'
import { useEditorStore } from '@/stores/editor'
import { useTimelineStore } from '@/stores/timeline'
import { useSubtitleStore } from '@/stores/subtitle'
import { useProjectStore } from '@/stores/project'
import { useCompositeRenderer } from '@/composables/useCompositeRenderer'
import { useVideoPool } from '@/composables/useVideoPool'
import { useAudioMixer } from '@/composables/useAudioMixer'
import { useClipTransform } from '@/composables/useClipTransform'
import { useKeyframes } from '@/composables/useKeyframes'
import { computeVideoTime } from '@/composables/useTimelineUtils'
import { usePreviewViewport } from '@/composables/preview/usePreviewViewport'
import { usePreviewPlayback } from '@/composables/preview/usePreviewPlayback'
import { useTransformGizmo } from '@/composables/preview/useTransformGizmo'
import { projectService } from '@/services/projectService'
import type { TimelineTrackData } from '@/types/director-timeline'
import type { RenderFrame } from '@/types/director-composite'
import SubtitleOverlay from './SubtitleOverlay.vue'
import PreviewToolbar from './preview/PreviewToolbar.vue'
import PreviewTransport from './preview/PreviewTransport.vue'
import PreviewVuMeter from './preview/PreviewVuMeter.vue'

const props = defineProps<{
  videoUrl?: string | null
  loading: boolean
  durationSeconds: number
  sourceUrl?: string | null
  sourceDurationSeconds?: number
  artifactUrl?: string | null
  mode?: 'video' | 'composite'
  projectId: string
  tracks?: TimelineTrackData[]
}>()

const emit = defineEmits<{
  setClipTransform: [clipId: string, transform: {
    posX: number; posY: number; scale: number; rotation: number; opacity: number
  }]
}>()

const editorStore = useEditorStore()
const timelineStore = useTimelineStore()
const subtitleStore = useSubtitleStore()
const projectStore = useProjectStore()
const { getTransform, setTransform, syncFromClip, clipTransforms } = useClipTransform()

// ── Project frame (aspect + fps) ──
const projectWidth = computed(() => projectStore.currentProject?.canvasWidth ?? null)
const projectHeight = computed(() => projectStore.currentProject?.canvasHeight ?? null)
const fps = computed(() => projectStore.currentProject?.frameRate || 30)

// ── Display mode: live composite vs rendered artifact result ──
const displayMode = ref<'composite' | 'result'>('composite')
const artifactDuration = ref(0)
const isArtifactMode = computed(() => displayMode.value === 'result' && !!props.artifactUrl)
const origIsComposite = computed(() => props.mode === 'composite')
/** False in artifact mode so the transport uses the <video> path. */
const isComposite = computed(() => props.mode === 'composite' && !isArtifactMode.value)

const effectiveDuration = computed(() =>
  isArtifactMode.value && artifactDuration.value > 0 ? artifactDuration.value : props.durationSeconds,
)

watch(() => props.artifactUrl, (url) => {
  if (url) displayMode.value = 'result'
  else { displayMode.value = 'composite'; artifactDuration.value = 0 }
}, { immediate: true })

function onArtifactMetadata() {
  if (videoEl.value && videoEl.value.duration > 0) artifactDuration.value = videoEl.value.duration
}

// ── Stage refs ──
const containerEl = ref<HTMLElement | null>(null)
const compositeCanvas = ref<HTMLCanvasElement | null>(null)
const videoEl = ref<HTMLVideoElement | null>(null)
const currentTime = ref(0)

const safeMargins = ref(false)
const resolution = ref<'full' | 'half' | 'quarter'>('full')
const resolutionScale = computed(() =>
  resolution.value === 'half' ? 0.5 : resolution.value === 'quarter' ? 0.25 : 1,
)

// ── Container resize ──
const containerRect = ref({ width: 1, height: 1 })
function updateRect() {
  if (containerEl.value) {
    containerRect.value = { width: containerEl.value.clientWidth, height: containerEl.value.clientHeight }
  }
}
let resizeObserver: ResizeObserver | null = null

// ── Viewport (aspect framing + zoom + pan) ──
const viewport = usePreviewViewport({ containerRect, projectWidth, projectHeight })

// ── Compositor + video pool + audio ──
function getAssetUrl(assetId: string): string | null {
  return props.projectId ? projectService.getAssetDownloadUrl(props.projectId, assetId) : null
}
const pool = useVideoPool(getAssetUrl)
function getVideoEl(clipKey: string, assetId: string): HTMLVideoElement | null {
  return pool.getOrCreate(clipKey, assetId)
}
const { renderFrame: _renderFrame } = useCompositeRenderer(compositeCanvas, getVideoEl)
const { resolveAnimatedTracks } = useKeyframes()
const audioMixer = useAudioMixer((assetId) => getVideoEl(assetId, assetId))

function clipKey(clip: { patchOperationId?: string; assetId: string }): string {
  return clip.patchOperationId ?? clip.assetId
}

function resolveTracks(): TimelineTrackData[] {
  return props.tracks ?? timelineStore.tracks
}

/** Merge live gizmo transforms into track data for rendering. */
function resolveLiveTracks(): TimelineTrackData[] {
  const tracks = resolveTracks()
  const ct = clipTransforms.value
  if (Object.keys(ct).length === 0) return tracks
  return tracks.map(track => ({
    ...track,
    clips: track.clips.map(clip => {
      if (!clip.patchOperationId) return clip
      const live = ct[clip.patchOperationId]
      return live ? { ...clip, transform: { ...live } } : clip
    }),
  }))
}

function frameOpts(): RenderFrame {
  return { width: viewport.frameRect.value.width, height: viewport.frameRect.value.height, scale: resolutionScale.value }
}

/** Single composite-draw entry point: bakes keyframes + live transforms at `time`. */
function renderFrameAt(time: number, noSeek = false) {
  const tracks = resolveAnimatedTracks(resolveLiveTracks(), time)
  _renderFrame(tracks, time, frameOpts(), noSeek, timelineStore.transitions)
}

function rerenderComposite() {
  if (!isComposite.value || playback.isPlaying.value) return
  renderFrameAt(editorStore.playheadTime)
}

// ── Playback engine ──
const playback = usePreviewPlayback({
  isComposite,
  artifactMode: isArtifactMode,
  durationSeconds: () => props.durationSeconds,
  fps: () => fps.value,
  pool,
  audioMixer,
  getTracks: resolveLiveTracks,
  renderFrameAt,
  videoEl,
})

const displayTime = computed(() => isComposite.value ? editorStore.playheadTime : currentTime.value)

// ── Gizmo ──
const selectedClipId = computed(() =>
  editorStore.selectedClipIds.length === 1 ? editorStore.selectedClipIds[0] : null,
)
const clipTransform = computed(() => selectedClipId.value ? getTransform(selectedClipId.value) : null)
const selectedClipName = computed(() => {
  const id = selectedClipId.value
  if (!id) return null
  return timelineStore.clips.find(c => c.patchOperationId === id)?.assetName ?? null
})

const gizmo = useTransformGizmo({
  frameRect: viewport.frameRect,
  transform: clipTransform,
  selectedClipId,
  setTransform,
  onChange: rerenderComposite,
  onCommit: (id, t) => emit('setClipTransform', id, t),
})

function onStagePointerDown(e: PointerEvent) {
  const target = e.target as Element
  if (target.closest?.('.gizmo-move-rect') || target.closest?.('[data-gizmo-handle]')) return
  if (viewport.canPan.value) viewport.startPan(e)
}

// ── Fullscreen ──
function toggleFullscreen() {
  if (!containerEl.value) return
  if (document.fullscreenElement) document.exitFullscreen()
  else containerEl.value.requestFullscreen()
}

// ── Legacy <video> (artifact/result) handlers ──
function onVideoTimeUpdate() {
  if (!videoEl.value) return
  currentTime.value = videoEl.value.currentTime
  if (!isArtifactMode.value) editorStore.setPlayhead(videoEl.value.currentTime)
}
function onVideoEnded() {
  if (!playback.loop.value || !videoEl.value) return
  videoEl.value.currentTime = 0
  videoEl.value.play().catch(() => {})
}

// ── Composite re-render on scrub/idle/ai playhead changes (raf-throttled) ──
let scrubRafPending = false
watch(() => editorStore.playheadTime, (newTime) => {
  if (!isComposite.value) {
    // Legacy: sync <video> element to ruler scrubbing
    const el = videoEl.value
    if (el && props.videoUrl && !props.loading && Math.abs(el.currentTime - newTime) > 0.2) {
      el.currentTime = newTime
    }
    return
  }
  const src = editorStore.playheadSource
  if (src === 'scrub' || src === 'idle' || src === 'ai') {
    if (scrubRafPending) return
    scrubRafPending = true
    requestAnimationFrame(() => {
      scrubRafPending = false
      renderFrameAt(editorStore.playheadTime)
    })
  }
})

// ── Pre-warm video pool + render the current frame (composite mode) ──
async function prewarmAndRender() {
  if (!isComposite.value || !props.projectId) return
  const tracks = resolveTracks()
  const allAssetIds = [...new Set(tracks.flatMap(t => t.clips.map(c => c.assetId)))]
  if (allAssetIds.length === 0) return
  try {
    const results = await Promise.allSettled(allAssetIds.map(id => projectService.getAssetBlobUrl(props.projectId, id)))
    const ok = new Set<string>()
    allAssetIds.forEach((id, i) => { if (results[i].status === 'fulfilled') ok.add(id) })
    if (ok.size === 0) return
    const allClips = tracks.flatMap(t => t.clips).filter(c => ok.has(c.assetId) && !!c.assetId)
    await Promise.allSettled(allClips.map(c => pool.acquire(clipKey(c), c.assetId)))
    const seekTimes = new Map<string, number>()
    for (const clip of allClips) seekTimes.set(clipKey(clip), computeVideoTime(clip, editorStore.playheadTime))
    await pool.seekAll([...seekTimes.keys()], seekTimes)
    renderFrameAt(editorStore.playheadTime)
  } catch (e) {
    console.error('[PreviewPanel] Pre-warming failed:', e)
  }
}

const assetIdsKey = computed(() =>
  resolveTracks().map(t => t.clips.map(c => c.assetId).join(',')).join('|'),
)
watch(assetIdsKey, () => prewarmAndRender(), { immediate: true })

// Entering composite mode (e.g. Result → Live toggle) needs a fresh warm + draw,
// since the pool/canvas weren't kept current while the artifact <video> was shown.
watch(isComposite, (composite) => { if (composite) prewarmAndRender() })

// ── Sync gizmo transform from store on selection / transform edits ──
watch(selectedClipId, (id) => {
  if (!id) return
  const clip = timelineStore.clips.find(c => c.patchOperationId === id)
  if (clip?.transform) syncFromClip(id, clip.transform)
})
watch(clipTransforms, () => rerenderComposite(), { deep: true })
watch(() => timelineStore.clips, () => {
  if (!isComposite.value || playback.isPlaying.value) return
  const id = selectedClipId.value
  if (!id) return
  const clip = timelineStore.clips.find(c => c.patchOperationId === id)
  if (!clip?.transform) return
  syncFromClip(id, clip.transform)
  renderFrameAt(editorStore.playheadTime)
}, { deep: true })

// Re-render when the frame rect changes (resize / zoom / pan)
watch(() => viewport.frameRect.value, () => rerenderComposite(), { deep: true })

// ── Active transition label overlay ──
const activeTransitionLabel = computed<{ type: string; progress: number } | null>(() => {
  if (!origIsComposite.value) return null
  const time = editorStore.playheadTime
  for (const trans of timelineStore.transitions) {
    for (const track of resolveTracks()) {
      const fromClip = track.clips.find(c => c.patchOperationId === trans.fromOpId)
      if (!fromClip) continue
      const start = fromClip.startSeconds + fromClip.durationSeconds - trans.duration
      const end = fromClip.startSeconds + fromClip.durationSeconds
      if (time >= start && time < end) {
        return { type: trans.label ?? trans.type, progress: Math.min(1, Math.max(0, (time - start) / trans.duration)) }
      }
    }
  }
  return null
})

// ── Keyboard ──
function onKeyDown(e: KeyboardEvent) {
  const target = e.target as HTMLElement
  if (target.tagName === 'INPUT' || target.tagName === 'TEXTAREA' || target.contentEditable === 'true') return
  playback.handleKey(e)
}

onMounted(() => {
  updateRect()
  if (containerEl.value) {
    resizeObserver = new ResizeObserver(updateRect)
    resizeObserver.observe(containerEl.value)
  }
  window.addEventListener('keydown', onKeyDown)
  if (isComposite.value && resolveLiveTracks().length > 0) renderFrameAt(editorStore.playheadTime)
})

onUnmounted(() => {
  resizeObserver?.disconnect()
  window.removeEventListener('keydown', onKeyDown)
  playback.stop()
  audioMixer.releaseAll()
})

const frameStyle = computed(() => ({
  left: viewport.frameRect.value.left + 'px',
  top: viewport.frameRect.value.top + 'px',
  width: viewport.frameRect.value.width + 'px',
  height: viewport.frameRect.value.height + 'px',
}))

const showAudioMeter = computed(() => playback.isPlaying.value && isComposite.value)
</script>

<template>
  <div class="flex flex-col gap-2 overflow-hidden h-full">
    <PreviewToolbar
      :artifact-available="!!artifactUrl"
      :display-mode="displayMode"
      :zoom-label="viewport.zoomLabel.value"
      :resolution="resolution"
      :safe-margins="safeMargins"
      :selected-clip-name="selectedClipName"
      @update:display-mode="displayMode = $event"
      @update:resolution="resolution = $event"
      @update:safe-margins="safeMargins = $event"
      @set-zoom="viewport.setZoom"
      @zoom-in="viewport.zoomIn"
      @zoom-out="viewport.zoomOut"
    />

    <!-- Stage -->
    <div
      ref="containerEl"
      class="flex-1 min-h-0 relative rounded-lg border border-surface-border bg-sink overflow-hidden app-canvas"
      :class="{
        'cursor-grab': viewport.canPan.value && !viewport.isPanning.value,
        'cursor-grabbing': viewport.isPanning.value,
      }"
      @pointerdown="onStagePointerDown"
      @wheel="viewport.onWheel"
      @pointerenter="updateRect"
    >
      <div v-if="loading" class="absolute inset-0 flex items-center justify-center z-30">
        <div class="w-6 h-6 border-2 border-accent/40 border-t-accent rounded-full animate-spin" />
      </div>

      <!-- Project frame (letterboxed at project aspect) -->
      <div class="absolute" :style="frameStyle">
        <!-- Rendered artifact result -->
        <video
          v-if="isArtifactMode"
          ref="videoEl"
          class="w-full h-full object-contain pointer-events-none"
          :src="artifactUrl ?? undefined"
          muted playsinline autoplay :loop="playback.loop.value"
          @loadedmetadata="onArtifactMetadata"
          @timeupdate="onVideoTimeUpdate"
          @ended="onVideoEnded"
        />
        <!-- Live composite -->
        <canvas
          v-else-if="origIsComposite"
          ref="compositeCanvas"
          class="w-full h-full"
        />
        <!-- Legacy single video -->
        <video
          v-else-if="videoUrl"
          ref="videoEl"
          class="w-full h-full object-contain pointer-events-none"
          :src="videoUrl ?? undefined"
          muted playsinline :loop="playback.loop.value"
          @timeupdate="onVideoTimeUpdate"
          @ended="onVideoEnded"
        />

        <!-- Safe margins -->
        <svg v-if="safeMargins" class="absolute inset-0 w-full h-full pointer-events-none z-20" viewBox="0 0 100 100" preserveAspectRatio="none">
          <rect x="5" y="5" width="90" height="90" fill="none" stroke="rgba(255,255,255,0.25)" stroke-width="0.3" />
          <rect x="10" y="10" width="80" height="80" fill="none" stroke="rgba(255,255,255,0.12)" stroke-width="0.2" stroke-dasharray="2 1" />
          <line x1="50" y1="0" x2="50" y2="100" stroke="rgba(255,255,255,0.06)" stroke-width="0.15" />
          <line x1="0" y1="50" x2="100" y2="50" stroke="rgba(255,255,255,0.06)" stroke-width="0.15" />
        </svg>

        <!-- Subtitle overlay -->
        <SubtitleOverlay
          v-if="subtitleStore.hasCues"
          :currentTimeMs="displayTime * 1000"
          :containerWidth="viewport.frameRect.value.width"
          :containerHeight="viewport.frameRect.value.height"
          class="z-20"
        />

        <!-- Transform gizmo -->
        <svg
          v-if="selectedClipId && gizmo.gizmoBox.value && isComposite"
          class="absolute inset-0 pointer-events-none z-10"
          :width="viewport.frameRect.value.width"
          :height="viewport.frameRect.value.height"
        >
          <!-- Snap guides -->
          <line v-if="gizmo.guides.value.vCenter" :x1="viewport.frameRect.value.width / 2" y1="0" :x2="viewport.frameRect.value.width / 2" :y2="viewport.frameRect.value.height" stroke="rgba(255,120,200,0.8)" stroke-width="1" stroke-dasharray="4 3" />
          <line v-if="gizmo.guides.value.hCenter" x1="0" :y1="viewport.frameRect.value.height / 2" :x2="viewport.frameRect.value.width" :y2="viewport.frameRect.value.height / 2" stroke="rgba(255,120,200,0.8)" stroke-width="1" stroke-dasharray="4 3" />

          <g :transform="`rotate(${gizmo.gizmoBox.value.rotation} ${gizmo.gizmoBox.value.cx} ${gizmo.gizmoBox.value.cy})`">
            <rect
              :x="gizmo.gizmoBox.value.left" :y="gizmo.gizmoBox.value.top"
              :width="gizmo.gizmoBox.value.width" :height="gizmo.gizmoBox.value.height"
              fill="transparent" stroke="rgba(55,214,203,0.7)" stroke-width="1.5" stroke-dasharray="6 3"
              class="pointer-events-auto cursor-grab gizmo-move-rect"
              @pointerdown.stop="gizmo.onMoveStart($event)" />
            <template v-for="pos in (['tl', 'tr', 'bl', 'br'] as const)" :key="pos">
              <circle
                data-gizmo-handle
                :cx="pos === 'tl' || pos === 'bl' ? gizmo.gizmoBox.value.left : gizmo.gizmoBox.value.left + gizmo.gizmoBox.value.width"
                :cy="pos === 'tl' || pos === 'tr' ? gizmo.gizmoBox.value.top : gizmo.gizmoBox.value.top + gizmo.gizmoBox.value.height"
                r="6"
                fill="var(--t-sink, #090d11)" stroke="rgba(55,214,203,0.9)" stroke-width="2"
                class="pointer-events-auto cursor-nwse-resize"
                @pointerdown.prevent.stop="gizmo.onScaleStart($event)" />
            </template>
            <line :x1="gizmo.gizmoBox.value.cx" :y1="gizmo.gizmoBox.value.top - 20" :x2="gizmo.gizmoBox.value.cx" :y2="gizmo.gizmoBox.value.top - 2" stroke="rgba(55,214,203,0.5)" stroke-width="1" class="pointer-events-none" />
            <circle
              data-gizmo-handle
              :cx="gizmo.gizmoBox.value.cx" :cy="gizmo.gizmoBox.value.top - 20" r="5"
              fill="var(--t-sink, #090d11)" stroke="rgba(55,214,203,0.8)" stroke-width="2"
              class="pointer-events-auto cursor-crosshair"
              @pointerdown.prevent.stop="gizmo.onRotateStart($event)" />
          </g>
        </svg>
      </div>

      <!-- Empty state -->
      <div v-if="!isArtifactMode && !origIsComposite && !videoUrl" class="absolute inset-0 flex items-center justify-center z-10 pointer-events-none">
        <p class="text-text-muted text-sm">No preview available</p>
      </div>

      <!-- Transition indicator -->
      <div
        v-if="activeTransitionLabel"
        class="absolute top-2 left-2 z-20 flex items-center gap-2 px-2 py-1 rounded-md pointer-events-none select-none"
        style="background: rgba(99,102,241,0.2); backdrop-filter: blur(6px); -webkit-backdrop-filter: blur(6px); border: 1px solid rgba(99,102,241,0.3);"
      >
        <span class="text-[0.6rem] font-semibold uppercase tracking-wider text-indigo-300">
          {{ activeTransitionLabel.type === 'cross-dissolve' ? 'Cross dissolve' : activeTransitionLabel.type === 'dip-to-black' ? 'Dip to black' : activeTransitionLabel.type }}
        </span>
        <span class="text-[0.5rem] font-mono text-indigo-400/80">{{ Math.round(activeTransitionLabel.progress * 100) }}%</span>
        <div class="w-10 h-1 rounded-full overflow-hidden bg-raise-strong">
          <div class="h-full rounded-full" :style="{ width: (activeTransitionLabel.progress * 100) + '%', background: 'linear-gradient(90deg, rgba(99,102,241,0.6), rgba(139,92,246,0.8))' }" />
        </div>
      </div>

      <!-- Audio VU meter -->
      <div v-if="showAudioMeter" class="absolute top-2 right-2 bottom-2 w-3 z-20 pointer-events-none">
        <PreviewVuMeter :left="audioMixer.levels.value.left" :right="audioMixer.levels.value.right" />
      </div>
    </div>

    <PreviewTransport
      :display-time="displayTime"
      :duration="effectiveDuration"
      :fps="fps"
      :is-playing="playback.isPlaying.value"
      :playback-rate="playback.playbackRate.value"
      :loop="playback.loop.value"
      :in-point="playback.inPoint.value"
      :out-point="playback.outPoint.value"
      @scrub="playback.scrubTo"
      @toggle-play="playback.togglePlay"
      @step-frames="playback.stepFrames"
      @go-to-start="playback.goToStart"
      @go-to-end="playback.goToEnd"
      @toggle-loop="playback.loop.value = !playback.loop.value"
      @set-in="playback.setIn"
      @set-out="playback.setOut"
      @clear-in-out="playback.clearInOut"
      @toggle-fullscreen="toggleFullscreen"
    />
  </div>
</template>
