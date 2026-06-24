export interface DirectorExecutionNode {
  nodeId: string
  executionId: string
  sortOrder: number
  operationType: string
  operationVersion: number
  pluginKey: string | null
  workerCapability: string
  instructionJson: string
  status: 'pending' | 'running' | 'succeeded' | 'failed' | 'skipped'
  errorMessage: string | null
  progress: number
  phase?: string
  phaseProgress?: number
  etaSeconds?: number
  metadataJson: string | null
  createdAt: string
  updatedAt: string
}

export interface DirectorArtifact {
  artifactId: string
  executionId: string
  executionNodeId: string | null
  name: string
  kind: string
  storageKey: string | null
  metadataJson: string | null
  createdAt: string
  updatedAt: string
}

export interface DirectorExecution {
  executionId: string
  projectId: string
  patchId: string
  retryOfExecutionId: string | null
  attemptNumber: number
  status: 'planned' | 'running' | 'succeeded' | 'failed' | 'canceled'
  progress: number
  errorSummary: string | null
  submittedByUserId: string | null
  nodes: DirectorExecutionNode[]
  artifacts: DirectorArtifact[]
  createdAt: string
  updatedAt: string
}
