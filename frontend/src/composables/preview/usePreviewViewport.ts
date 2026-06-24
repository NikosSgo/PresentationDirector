import { ref, computed, type Ref } from 'vue'

/**
 * usePreviewViewport — viewport framing/zoom/pan for the preview monitor.
 *
 * Pro editors always frame the program at the *project* aspect ratio (16:9 etc.)
 * letterboxed inside the panel, and let you zoom in (Fit, 50–400%) and pan
 * (hand tool / space-drag) to inspect detail. This composable computes the
 * on-screen rect of the project frame (`frameRect`) from the container size and
 * the project aspect, which everything else (canvas, gizmo, overlays) aligns to.
 *
 * Zoom semantics: a numeric zoom is the on-screen scale relative to the project
 * pixels (1 = 100% = one project px per screen px). `'fit'` auto-scales the
 * frame to fit the container.
 */

export type ZoomMode = 'fit' | number

const ZOOM_PRESETS = [0.25, 0.5, 1, 2, 4] as const

export function usePreviewViewport(opts: {
  containerRect: Ref<{ width: number; height: number }>
  /** Project canvas size; falsy values fall back to 16:9. */
  projectWidth: Ref<number | null | undefined>
  projectHeight: Ref<number | null | undefined>
}) {
  const { containerRect, projectWidth, projectHeight } = opts

  const zoom = ref<ZoomMode>('fit')
  const pan = ref({ x: 0, y: 0 })
  const isPanning = ref(false)
  /** Space held → hand tool armed (cursor + drag-to-pan). */
  const handToolArmed = ref(false)

  const projW = computed(() => projectWidth.value || 1920)
  const projH = computed(() => projectHeight.value || 1080)
  const aspect = computed(() => projW.value / projH.value)

  /** Scale that makes the project frame fit fully inside the container. */
  const fitScale = computed(() => {
    const cw = Math.max(1, containerRect.value.width)
    const ch = Math.max(1, containerRect.value.height)
    return Math.min(cw / projW.value, ch / projH.value)
  })

  /** Effective on-screen scale (project px → screen px). */
  const effectiveScale = computed(() =>
    zoom.value === 'fit' ? fitScale.value : zoom.value,
  )

  /** Whether the frame is larger than the container (panning meaningful). */
  const canPan = computed(() => {
    const fw = projW.value * effectiveScale.value
    const fh = projH.value * effectiveScale.value
    return fw > containerRect.value.width + 0.5 || fh > containerRect.value.height + 0.5
  })

  /** On-screen rect of the project frame inside the container (CSS px). */
  const frameRect = computed(() => {
    const cw = containerRect.value.width
    const ch = containerRect.value.height
    const fw = projW.value * effectiveScale.value
    const fh = projH.value * effectiveScale.value
    const px = canPan.value ? pan.value.x : 0
    const py = canPan.value ? pan.value.y : 0
    return {
      left: (cw - fw) / 2 + px,
      top: (ch - fh) / 2 + py,
      width: fw,
      height: fh,
    }
  })

  /** Human label for the current zoom level. */
  const zoomLabel = computed(() =>
    zoom.value === 'fit' ? 'Fit' : `${Math.round(zoom.value * 100)}%`,
  )

  function clampPan() {
    if (!canPan.value) {
      pan.value = { x: 0, y: 0 }
      return
    }
    const fw = projW.value * effectiveScale.value
    const fh = projH.value * effectiveScale.value
    const maxX = Math.max(0, (fw - containerRect.value.width) / 2)
    const maxY = Math.max(0, (fh - containerRect.value.height) / 2)
    pan.value = {
      x: Math.max(-maxX, Math.min(maxX, pan.value.x)),
      y: Math.max(-maxY, Math.min(maxY, pan.value.y)),
    }
  }

  function setZoom(z: ZoomMode) {
    zoom.value = z
    if (z === 'fit') pan.value = { x: 0, y: 0 }
    else clampPan()
  }

  function zoomIn() {
    const cur = effectiveScale.value
    const next = ZOOM_PRESETS.find((p) => p > cur + 1e-3)
    setZoom(next ?? ZOOM_PRESETS[ZOOM_PRESETS.length - 1])
  }

  function zoomOut() {
    const cur = effectiveScale.value
    const lower = [...ZOOM_PRESETS].reverse().find((p) => p < cur - 1e-3)
    if (lower && lower > fitScale.value) setZoom(lower)
    else setZoom('fit')
  }

  function resetZoom() {
    setZoom('fit')
  }

  // ── Hand-tool panning (space-drag or middle-drag) ──
  function startPan(event: PointerEvent) {
    if (!canPan.value) return
    isPanning.value = true
    const startX = event.clientX
    const startY = event.clientY
    const origin = { ...pan.value }
    ;(event.target as Element).setPointerCapture?.(event.pointerId)

    function onMove(e: PointerEvent) {
      pan.value = { x: origin.x + (e.clientX - startX), y: origin.y + (e.clientY - startY) }
      clampPan()
    }
    function onUp() {
      isPanning.value = false
      document.removeEventListener('pointermove', onMove)
      document.removeEventListener('pointerup', onUp)
    }
    document.addEventListener('pointermove', onMove)
    document.addEventListener('pointerup', onUp)
  }

  /** Ctrl/⌘ + wheel zooms; plain wheel pans when zoomed in. */
  function onWheel(event: WheelEvent) {
    if (event.ctrlKey || event.metaKey) {
      event.preventDefault()
      if (event.deltaY < 0) zoomIn()
      else zoomOut()
    } else if (canPan.value) {
      event.preventDefault()
      pan.value = { x: pan.value.x - event.deltaX, y: pan.value.y - event.deltaY }
      clampPan()
    }
  }

  return {
    zoom,
    zoomLabel,
    pan,
    isPanning,
    handToolArmed,
    canPan,
    aspect,
    effectiveScale,
    fitScale,
    frameRect,
    setZoom,
    zoomIn,
    zoomOut,
    resetZoom,
    startPan,
    onWheel,
    clampPan,
  }
}
