export interface DirectorPatchOperation {
  patchOperationId: string
  patchId: string
  sortOrder: number
  operationType: string
  operationVersion: number
  pluginKey: string | null
  payloadJson: string
  outputs: string | null
  createdAt: string
}

export interface DirectorPatch {
  patchId: string
  projectId: string
  status: 'draft' | 'submitted' | 'validated'
  operations: DirectorPatchOperation[]
  createdAt: string
  updatedAt: string
}
