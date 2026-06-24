export interface DirectorAssistantSuggestion {
  operationType: string
  operationVersion: number
  pluginKey: string | null
  payloadJson: string
  title: string
  description: string
}

export interface DirectorAssistantNextAction {
  actionKey: string
  title: string
  details: string
}

export interface DirectorToolResult {
  tool: string
  output: any
  durationMs?: number
  summary?: string
}

export interface DirectorAiAction {
  id: string
  type: 'read' | 'propose' | 'mutate' | 'observe' | 'ui'
  tool: string
  status: 'pending' | 'running' | 'success' | 'failed' | 'approved' | 'rejected'
  summary?: string
  payloadJson?: string
  resultJson?: string
  requiresApproval?: boolean
  durationMs?: number
  occurredAt?: string
}

export interface DirectorAssistantResponse {
  summary: string
  answer: string
  suggestedOperations: DirectorAssistantSuggestion[]
  nextActions: DirectorAssistantNextAction[]
  actions?: DirectorAiAction[]
  toolResults?: DirectorToolResult[]
}

export interface DirectorAssistantChatEntry {
  id: string
  projectId: string
  role: 'user' | 'assistant'
  prompt: string
  response: DirectorAssistantResponse | null
  error: string | null
  createdAt: string
  kind?: 'text' | 'card'
  payloadJson?: string | null
}

export interface DirectorAssistantReviewState {
  status: 'idle' | 'asking' | 'responded' | 'action' | 'error'
  response: DirectorAssistantResponse | null
  entries: DirectorAssistantChatEntry[]
  updatedAt: Date
}

export interface ApprovalRequestPayload {
  actionId: string
  tool: string
  summary: string
  payload: Record<string, unknown>
}

export interface ApprovalResponseBody {
  actionId: string
  decision: 'approved' | 'rejected'
  comment?: string | null
}

export interface AiActivityDto {
  id: string
  projectId: string
  workflowId?: string
  source: string
  activityType: string
  summary: string
  detailsMarkdown?: string
  severity: string
  occurredAt: string
}

export interface ProactiveSuggestionDto {
  id: string
  projectId: string
  type: string
  title: string
  description: string
  confidence: number
  context: Record<string, unknown>
  createdAt: string
}
