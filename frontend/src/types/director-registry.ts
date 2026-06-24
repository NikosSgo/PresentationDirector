export interface DirectorWorkerInstance {
  workerId: string
  workerName: string
  workerKind: string
  workerVersion: string
  capabilities: string[]
  lastSeenAt: string
  currentTaskCount: number
  metadata: Record<string, string> | null
}

export interface DirectorOperationDefinition {
  operationType: string
  operationVersion: number
  label: string
  workerCapability: string
  inputSchemaJson: string
  outputSchemaJson?: string | null
  pluginKey?: string | null
}

export interface DirectorWorkerSnapshot {
  workerId: string
  workerName: string
  workerKind: string
  workerVersion: string
  status: string
  lastSeenAt: string
  currentTaskCount: number
  capabilities: string[]
  metadata: Record<string, string> | null
  createdAt: string
  updatedAt: string
}
