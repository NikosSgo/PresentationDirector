export interface RenderFrame {
  /** Width of output canvas in CSS pixels */
  width: number
  /** Height of output canvas in CSS pixels */
  height: number
  /** Resolution scale factor (1 = full, 0.5 = half, etc.) */
  scale: number
}

export interface CompositeStats {
  drawCalls: number
  poolHits: number
  poolMisses: number
  frameTimeMs: number
}
