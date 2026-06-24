export type AnimatedProperty = 'posX' | 'posY' | 'scale' | 'rotation' | 'opacity' | 'volume' | 'speed' | 'zoom' | 'panX' | 'panY'

export type EasingType = 'linear' | 'ease-in' | 'ease-out' | 'ease-in-out' | 'bezier'

export interface BezierControlPoint {
  x: number
  y: number
}

export interface KeyframeData {
  patchOperationId: string
  clipId: string
  property: AnimatedProperty
  timeSeconds: number
  value: number
  easing: EasingType
  controlPoint1?: BezierControlPoint
  controlPoint2?: BezierControlPoint
}

export interface AddKeyframePayload {
  targetOperationId: string
  property: AnimatedProperty
  timeSeconds: number
  value: number
  easing?: EasingType
  controlPoint1?: BezierControlPoint
  controlPoint2?: BezierControlPoint
}

export interface RemoveKeyframePayload {
  targetOperationId: string
}
