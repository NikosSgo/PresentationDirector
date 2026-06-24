export interface DirectorPlugin {
  pluginKey: string
  description?: string | null
  endpointUrl?: string | null
  status: string
  lastHeartbeatAt?: string | null
  operations: DirectorPluginOperation[]
}

export interface DirectorPluginOperation {
  operationType: string
  version: number
  pluginKey?: string | null
  workerCapability: string
  description?: string | null
  inputSchemaJson?: string | null
  outputSchemaJson?: string | null
}

export interface LiveWorkerRegistration {
  workerId: string
  workerName: string
  workerKind: string
  queueName: string
  pluginKey?: string | null
  capabilities: string[]
  lastSeenAt: string
}

export interface DirectorRegistryOperation {
  operationType: string
  version: number
  pluginKey?: string | null
  workerCapability: string
  description?: string | null
  inputSchemaJson?: string | null
  outputSchemaJson?: string | null
}

export interface PluginManifest {
  pluginKey: string
  name: string
  version: string
  description?: string | null
  endpointUrl?: string | null
  operations: PluginManifestOperation[]
}

export interface PluginManifestOperation {
  type: string
  version: number
  description?: string | null
  workerCapability: string
  inputSchema: Record<string, unknown> | null
  outputSchema: Record<string, unknown> | null
}
