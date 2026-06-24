import { cubicBezier } from '@/composables/useKeyframes'
import type { KeyframeData } from '@/types/director-keyframe'

// ── Layout (canvas-space, device-independent) ──
export const CANVAS_WIDTH = 640
export const CANVAS_HEIGHT = 360
export const PADDING = { top: 24, right: 20, bottom: 28, left: 48 }
export const PLOT_W = CANVAS_WIDTH - PADDING.left - PADDING.right
export const PLOT_H = CANVAS_HEIGHT - PADDING.top - PADDING.bottom
export const KF_RADIUS = 6
export const HANDLE_RADIUS = 5

export interface CurveScene {
  keyframes: KeyframeData[]
  playheadTime?: number | null
  timeRange: { min: number; max: number }
  valueRange: { min: number; max: number }
  gridStepX: number
  gridStepY: number
  /** Maps (seconds, value) → canvas pixel coordinates. */
  toCanvas: (seconds: number, value: number) => { x: number; y: number }
  selectedIndices: Set<number>
  /** The single selected keyframe (bezier handles are drawn for it), or null. */
  selectedKf: KeyframeData | null
  /** Index of the single selected keyframe, -1 if none. */
  singleSelectedIdx: number
  /** Active rubber-band selection rectangle, in canvas pixels. */
  rectSelect: { start: { x: number; y: number }; end: { x: number; y: number } } | null
  /** Snap guide lines; dragKfIdx is the dragged keyframe index (null unless a kf drag). */
  snap: { snapTime: boolean; snapValue: boolean; dragKfIdx: number | null } | null
}

/**
 * Pure renderer for the keyframe curve editor — reads a scene snapshot and paints
 * it; mutates no state. Extracted from KeyframeCurveEditor.vue so the canvas
 * drawing is independently testable. See docs/refactor/04-code-architecture.md.
 */
export function drawCurve(ctx: CanvasRenderingContext2D, scene: CurveScene): void {
  const { keyframes, timeRange: r, valueRange: v, gridStepX, gridStepY, toCanvas } = scene
  const w = CANVAS_WIDTH
  const h = CANVAS_HEIGHT

  ctx.clearRect(0, 0, w, h)

  // Background
  ctx.fillStyle = '#0e1117'
  ctx.fillRect(0, 0, w, h)

  // Clip to plot area
  ctx.save()
  ctx.beginPath()
  ctx.rect(PADDING.left, PADDING.top, PLOT_W, PLOT_H)
  ctx.clip()

  // Grid
  ctx.strokeStyle = 'rgba(255,255,255,0.06)'
  ctx.lineWidth = 1

  for (let s = Math.ceil(r.min / gridStepX) * gridStepX; s <= r.max; s += gridStepX) {
    const cx = toCanvas(s, 0).x
    ctx.beginPath()
    ctx.moveTo(cx, PADDING.top)
    ctx.lineTo(cx, PADDING.top + PLOT_H)
    ctx.stroke()
  }
  for (let val = Math.ceil(v.min / gridStepY) * gridStepY; val <= v.max; val += gridStepY) {
    const cy = toCanvas(0, val).y
    ctx.beginPath()
    ctx.moveTo(PADDING.left, cy)
    ctx.lineTo(PADDING.left + PLOT_W, cy)
    ctx.stroke()
  }

  // Draw curve segments between keyframes
  if (keyframes.length >= 2) {
    for (let i = 0; i < keyframes.length - 1; i++) {
      const a = keyframes[i]
      const b = keyframes[i + 1]
      const pA = toCanvas(a.timeSeconds, a.value)
      const pB = toCanvas(b.timeSeconds, b.value)

      ctx.beginPath()
      ctx.moveTo(pA.x, pA.y)

      const segmentRes = 100
      const segDuration = b.timeSeconds - a.timeSeconds

      if (b.easing === 'linear') {
        ctx.lineTo(pB.x, pB.y)
      } else if (b.easing === 'bezier') {
        const cp1 = b.controlPoint1 ?? { x: 0.4, y: 0 }
        const cp2 = b.controlPoint2 ?? { x: 0.2, y: 1 }
        for (let j = 1; j <= segmentRes; j++) {
          const rawT = j / segmentRes
          const easedT = cubicBezier(rawT, cp1, cp2)
          const time = a.timeSeconds + rawT * segDuration
          const val = a.value + (b.value - a.value) * easedT
          const pt = toCanvas(time, val)
          ctx.lineTo(pt.x, pt.y)
        }
        ctx.lineTo(pB.x, pB.y)
      } else {
        for (let j = 1; j <= segmentRes; j++) {
          const t = j / segmentRes
          const time = a.timeSeconds + t * segDuration
          let easedT: number
          switch (b.easing) {
            case 'ease-in': easedT = t * t; break
            case 'ease-out': easedT = t * (2 - t); break
            case 'ease-in-out': easedT = t < 0.5 ? 2 * t * t : -1 + (4 - 2 * t) * t; break
            default: easedT = t
          }
          const val = a.value + (b.value - a.value) * easedT
          const pt = toCanvas(time, val)
          ctx.lineTo(pt.x, pt.y)
        }
        ctx.lineTo(pB.x, pB.y)
      }

      ctx.strokeStyle = '#37d6cb'
      ctx.lineWidth = 2
      ctx.stroke()
    }
  }

  // Playhead indicator line
  if (scene.playheadTime != null) {
    const phPt = toCanvas(scene.playheadTime, 0)
    if (phPt.x >= PADDING.left && phPt.x <= PADDING.left + PLOT_W) {
      ctx.save()
      ctx.beginPath()
      ctx.rect(PADDING.left, PADDING.top, PLOT_W, PLOT_H)
      ctx.clip()
      ctx.beginPath()
      ctx.moveTo(phPt.x, PADDING.top)
      ctx.lineTo(phPt.x, PADDING.top + PLOT_H)
      ctx.strokeStyle = 'rgba(255,200,50,0.5)'
      ctx.lineWidth = 1.5
      ctx.setLineDash([4, 4])
      ctx.stroke()
      ctx.setLineDash([])
      ctx.restore()
    }
  }

  // Draw keyframe points
  for (let i = 0; i < keyframes.length; i++) {
    const kf = keyframes[i]
    const pt = toCanvas(kf.timeSeconds, kf.value)
    const isSelected = scene.selectedIndices.has(i)

    // Selection ring
    if (isSelected) {
      ctx.beginPath()
      ctx.arc(pt.x, pt.y, KF_RADIUS + 3, 0, Math.PI * 2)
      ctx.strokeStyle = 'rgba(255,255,255,0.6)'
      ctx.lineWidth = 2
      ctx.stroke()
    }

    // Point fill
    ctx.beginPath()
    ctx.arc(pt.x, pt.y, KF_RADIUS, 0, Math.PI * 2)
    ctx.fillStyle = isSelected ? '#37d6cb' : 'rgba(55,214,203,0.7)'
    ctx.fill()
    ctx.strokeStyle = 'rgba(55,214,203,0.4)'
    ctx.lineWidth = 1
    ctx.stroke()
  }

  // Draw bezier handles for single-selected keyframe
  if (scene.selectedKf && scene.selectedKf.easing === 'bezier') {
    const idx = scene.singleSelectedIdx
    const kf = scene.selectedKf
    const pt = toCanvas(kf.timeSeconds, kf.value)
    const cp1 = kf.controlPoint1 ?? { x: 0.4, y: 0 }
    const cp2 = kf.controlPoint2 ?? { x: 0.2, y: 1 }

    // Compute handle positions in canvas space
    const prevT = idx > 0 ? keyframes[idx - 1].timeSeconds : kf.timeSeconds - 1
    const nextT = idx < keyframes.length - 1 ? keyframes[idx + 1].timeSeconds : kf.timeSeconds + 1
    const segDur = nextT - prevT

    // Handle 1 (left side — influences incoming curve)
    const h1Time = kf.timeSeconds - segDur * cp1.x * 0.5
    const h1Val = kf.value - segDur * (cp1.y - 0.5) * 0.5
    const h1 = toCanvas(h1Time, h1Val)

    // Handle 2 (right side — influences outgoing curve)
    const h2Time = kf.timeSeconds + segDur * cp2.x * 0.5
    const h2Val = kf.value + segDur * (cp2.y - 0.5) * 0.5
    const h2 = toCanvas(h2Time, h2Val)

    // Tangent lines
    ctx.beginPath()
    ctx.moveTo(pt.x, pt.y)
    ctx.lineTo(h1.x, h1.y)
    ctx.strokeStyle = 'rgba(200,200,200,0.5)'
    ctx.lineWidth = 1
    ctx.setLineDash([3, 3])
    ctx.stroke()
    ctx.setLineDash([])

    ctx.beginPath()
    ctx.moveTo(pt.x, pt.y)
    ctx.lineTo(h2.x, h2.y)
    ctx.strokeStyle = 'rgba(200,200,200,0.5)'
    ctx.lineWidth = 1
    ctx.setLineDash([3, 3])
    ctx.stroke()
    ctx.setLineDash([])

    // Handle points
    for (const hp of [h1, h2]) {
      ctx.beginPath()
      ctx.arc(hp.x, hp.y, HANDLE_RADIUS, 0, Math.PI * 2)
      ctx.fillStyle = 'rgba(200,200,200,0.8)'
      ctx.fill()
      ctx.strokeStyle = 'rgba(200,200,200,0.4)'
      ctx.lineWidth = 1
      ctx.stroke()
    }
  }

  // Rect selection overlay
  if (scene.rectSelect) {
    const rStart = scene.rectSelect.start
    const rEnd = scene.rectSelect.end
    ctx.save()
    ctx.beginPath()
    ctx.rect(PADDING.left, PADDING.top, PLOT_W, PLOT_H)
    ctx.clip()
    ctx.fillStyle = 'rgba(55,214,203,0.06)'
    ctx.fillRect(
      Math.min(rStart.x, rEnd.x),
      Math.min(rStart.y, rEnd.y),
      Math.abs(rEnd.x - rStart.x),
      Math.abs(rEnd.y - rStart.y),
    )
    ctx.strokeStyle = 'rgba(55,214,203,0.4)'
    ctx.lineWidth = 1
    ctx.setLineDash([3, 3])
    ctx.strokeRect(
      Math.min(rStart.x, rEnd.x),
      Math.min(rStart.y, rEnd.y),
      Math.abs(rEnd.x - rStart.x),
      Math.abs(rEnd.y - rStart.y),
    )
    ctx.setLineDash([])
    ctx.restore()
  }

  ctx.restore()

  // Axis labels
  ctx.fillStyle = 'rgba(255,255,255,0.35)'
  ctx.font = '9px monospace'
  ctx.textAlign = 'right'
  ctx.textBaseline = 'middle'
  for (let val = Math.ceil(v.min / gridStepY) * gridStepY; val <= v.max; val += gridStepY) {
    const cy = toCanvas(0, val).y
    ctx.fillText(val.toFixed(1), PADDING.left - 6, cy)
  }

  ctx.textAlign = 'center'
  ctx.textBaseline = 'top'
  for (let s = Math.ceil(r.min / gridStepX) * gridStepX; s <= r.max; s += gridStepX) {
    const cx = toCanvas(s, 0).x
    ctx.fillText(s.toFixed(1) + 's', cx, PADDING.top + PLOT_H + 4)
  }

  // Snap indicator
  if (scene.snap && scene.snap.dragKfIdx != null) {
    ctx.save()
    ctx.strokeStyle = 'rgba(55,214,203,0.3)'
    ctx.lineWidth = 1
    ctx.setLineDash([2, 3])
    const kf = keyframes[scene.snap.dragKfIdx]
    const pt = toCanvas(kf.timeSeconds, kf.value)
    if (scene.snap.snapTime) {
      ctx.beginPath()
      ctx.moveTo(pt.x, PADDING.top)
      ctx.lineTo(pt.x, PADDING.top + PLOT_H)
      ctx.stroke()
    }
    if (scene.snap.snapValue) {
      ctx.beginPath()
      ctx.moveTo(PADDING.left, pt.y)
      ctx.lineTo(PADDING.left + PLOT_W, pt.y)
      ctx.stroke()
    }
    ctx.setLineDash([])
    ctx.restore()
  }
}
