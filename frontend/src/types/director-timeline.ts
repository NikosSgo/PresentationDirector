// Timeline domain types — derived from patch operations on the frontend.
// No backend "Track" entity needed: tracks are reconstructed from add-track operations.

export interface TimelineClipTransform {
  posX: number
  posY: number
  scale: number
  rotation: number
  opacity: number
}

export interface TimelineClipData {
  patchOperationId: string
  assetId: string
  assetName: string
  startSeconds: number
  sourceInSeconds: number
  durationSeconds: number
  maxDurationSeconds: number
  /** Resolved track ID — either from payload trackId, or synthetic from trackIndex */
  trackId: string
  /** Backward-compat trackIndex (used for legacy projects without add-track) */
  trackIndex: number
  /** Playback speed multiplier (1.0 = normal). Undefined = 1.0 */
  speed: number
  /** Audio volume (1.0 = 100%). Undefined = 1.0 */
  volume: number
  /** Frame-averaging motion blur amount (0 = off, 1 = strongest) */
  motionBlur: number
  /** Visual transform for preview panel. Null = reset/identity */
  transform: TimelineClipTransform | null
  /** Clip visibility. False = hidden/hidden from preview */
  enabled: boolean
  /** Fade-in duration in seconds (0 = none) */
  fadeInSeconds: number
  /** Fade-out duration in seconds (0 = none) */
  fadeOutSeconds: number
}

export interface TimelineTrackData {
  trackId: string
  index: number
  type: 'video' | 'audio' | 'text'
  label: string
  muted: boolean
  locked: boolean
  solo: boolean
  height: number | null
  blendMode: string
  clips: TimelineClipData[]
}

export interface TimelineTransitionData {
  transitionId: string
  type: string
  fromOpId: string
  toOpId: string
  duration: number
  label?: string
}

export interface TimelineMarkerData {
  markerId: string
  time: number
  label?: string
  color?: string
}

export interface TimelineWorkArea {
  inTime: number
  outTime: number
}
