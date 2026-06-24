import type { InjectionKey } from 'vue'
import type { SignalRService } from './SignalRService'

export const SIGNALR_KEY: InjectionKey<SignalRService> = Symbol('SignalRService')

/** Payload for director.execution.status.changed */
export interface ExecutionStatusChangedPayload {
  executionId: string
  status: string
  progress: number
  errorSummary: string | null
}

/** Payload for director.execution.node.status.changed */
export interface NodeStatusChangedPayload {
  executionId: string
  nodeId: string
  operationType: string
  status: string
  progress: number
  errorMessage: string | null
}

/** Payload for director.execution.node.progress */
export interface NodeProgressPayload {
  executionId: string
  nodeId: string
  progress: number
  phase?: string
  phaseProgress?: number
  etaSeconds?: number
}

/** Payload for director.execution.activity.appended */
export interface ExecutionActivityAppendedPayload {
  executionId: string
  activityId: string
  category: string
  message: string
  executionNodeId: string | null
  leaseId: string | null
  metadataJson: string | null
  createdAt: string
}

/** Map of SignalR event names → their typed payloads */
export interface SignalREventMap {
  'director.execution.status.changed': ExecutionStatusChangedPayload
  'director.execution.node.status.changed': NodeStatusChangedPayload
  'director.execution.node.progress': NodeProgressPayload
  'director.execution.activity.appended': ExecutionActivityAppendedPayload
}
