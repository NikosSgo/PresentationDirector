import { ref, computed, type Ref, type ComputedRef } from 'vue'
import type { ClipTransform } from '@/composables/useClipTransform'

/**
 * useTransformGizmo — interactive move/scale/rotate gizmo for the selected clip.
 *
 * Works in *frame-local* coordinates: the gizmo SVG overlays the project frame
 * rect (see usePreviewViewport.frameRect), so `posX/posY` map 1:1 to on-screen
 * pixels and the box always lines up with the letterboxed video — regardless of
 * zoom or aspect ratio. Dragging move snaps to the frame center (and shows
 * alignment guides) like CapCut / Premiere.
 */

export interface FrameRect {
  left: number
  top: number
  width: number
  height: number
}

const SNAP_PX = 6

export function useTransformGizmo(opts: {
  frameRect: Ref<FrameRect> | ComputedRef<FrameRect>
  transform: ComputedRef<ClipTransform | null>
  selectedClipId: Ref<string | null> | ComputedRef<string | null>
  setTransform: (id: string, t: Partial<ClipTransform>) => void
  onChange: () => void
  onCommit: (id: string, t: ClipTransform) => void
}) {
  const { frameRect, transform, selectedClipId, setTransform, onChange, onCommit } = opts

  const dragging = ref<'move' | 'scale' | 'rotate' | null>(null)
  /** Active alignment guides during a move drag (frame-local coords). */
  const guides = ref<{ vCenter: boolean; hCenter: boolean }>({ vCenter: false, hCenter: false })

  /** Gizmo box in frame-local px (origin = frame top-left). */
  const gizmoBox = computed(() => {
    const t = transform.value
    if (!t) return null
    const fw = frameRect.value.width
    const fh = frameRect.value.height
    const w = fw * t.scale
    const h = fh * t.scale
    const cx = fw / 2 + t.posX
    const cy = fh / 2 + t.posY
    return { left: cx - w / 2, top: cy - h / 2, width: w, height: h, cx, cy, rotation: t.rotation }
  })

  function commit() {
    const id = selectedClipId.value
    if (id && transform.value) onCommit(id, { ...transform.value })
  }

  function attach(onMove: (e: PointerEvent) => void) {
    function onUp() {
      dragging.value = null
      guides.value = { vCenter: false, hCenter: false }
      document.removeEventListener('pointermove', onMove)
      document.removeEventListener('pointerup', onUp)
      commit()
    }
    document.addEventListener('pointermove', onMove)
    document.addEventListener('pointerup', onUp)
  }

  function onMoveStart(event: PointerEvent) {
    const t = transform.value
    const id = selectedClipId.value
    if (!t || !id) return
    event.preventDefault()
    ;(event.target as Element).setPointerCapture?.(event.pointerId)
    const start = { x: event.clientX, y: event.clientY, posX: t.posX, posY: t.posY }
    dragging.value = 'move'

    attach((e) => {
      let nextX = start.posX + (e.clientX - start.x)
      let nextY = start.posY + (e.clientY - start.y)
      // Snap to frame center unless shift held (free move)
      const vCenter = !e.shiftKey && Math.abs(nextX) <= SNAP_PX
      const hCenter = !e.shiftKey && Math.abs(nextY) <= SNAP_PX
      if (vCenter) nextX = 0
      if (hCenter) nextY = 0
      guides.value = { vCenter, hCenter }
      setTransform(id, { posX: nextX, posY: nextY })
      onChange()
    })
  }

  function onScaleStart(event: PointerEvent) {
    const t = transform.value
    const id = selectedClipId.value
    if (!t || !id) return
    event.preventDefault()
    event.stopPropagation()
    const start = { x: event.clientX, scale: t.scale }
    dragging.value = 'scale'

    attach((e) => {
      const dx = e.clientX - start.x
      const newScale = Math.max(0.1, start.scale + dx / 300)
      setTransform(id, { scale: newScale })
      onChange()
    })
  }

  function onRotateStart(event: PointerEvent) {
    const t = transform.value
    const id = selectedClipId.value
    if (!t || !id) return
    event.preventDefault()
    event.stopPropagation()
    dragging.value = 'rotate'

    attach((e) => {
      const box = gizmoBox.value
      if (!box) return
      // Convert pointer to frame-local coords via the frame rect offset.
      const cx = frameRect.value.left + box.cx
      const cy = frameRect.value.top + box.cy
      let angle = Math.atan2(e.clientY - cy, e.clientX - cx) * (180 / Math.PI) + 90
      if (!e.shiftKey) {
        // Snap to 15° increments
        const snapped = Math.round(angle / 15) * 15
        if (Math.abs(angle - snapped) < 4) angle = snapped
      }
      setTransform(id, { rotation: Math.round(angle * 10) / 10 })
      onChange()
    })
  }

  return { dragging, guides, gizmoBox, onMoveStart, onScaleStart, onRotateStart }
}
