import { getActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/auth'
import { ORCHESTRATOR_URL } from '@/config/orchestrator'

function getToken(): string | null {
  try {
    const pinia = getActivePinia()
    if (!pinia) return null
    return useAuthStore(pinia).getAccessToken()
  } catch {
    return null
  }
}

import type { ApprovalRequestPayload, DirectorAiAction, DirectorToolResult } from '@/types/director-assistant'

export interface StreamCallbacks {
  onToken?: (delta: string) => void
  onStatus?: (phase: string, tool?: string, actionId?: string, status?: string) => void
  onApprovalRequested?: (approval: ApprovalRequestPayload) => void
  onDone?: (summary: string, usedTools: string[], toolResults?: DirectorToolResult[], actions?: DirectorAiAction[]) => void
  onError?: (error: string) => void
}

export async function streamAssistantResponse(
  projectId: string,
  prompt: string,
  callbacks: StreamCallbacks,
  signal?: AbortSignal,
  /**
   * Composition mode: "stepwise" (agent builds the patch; render is gated for
   * review) or "oneshot" (build + render automatically). See docs/orchestrator/MIGRATION.md.
   */
  mode: 'stepwise' | 'oneshot' = 'stepwise',
  /** The editor's active draft patch — the agent edits THIS patch so its ops show live. */
  patchId: string | null = null,
): Promise<void> {
  const headers: Record<string, string> = {
    'Content-Type': 'application/json',
  }
  const token = getToken()
  if (token) {
    headers['Authorization'] = `Bearer ${token}`
  }

  const response = await fetch(`${ORCHESTRATOR_URL}/director/respond/stream`, {
    method: 'POST',
    headers,
    body: JSON.stringify({ projectId, prompt, mode, patchId }),
    signal,
  })

  if (!response.ok) {
    const body = await response.text().catch(() => '')
    throw new Error(
      `Assistant request failed (${response.status}): ${body}`,
    )
  }

  const reader = response.body!.getReader()
  const decoder = new TextDecoder()
  let buffer = ''
  let currentEvent = ''

  while (true) {
    const { done, value } = await reader.read()
    if (done) break

    buffer += decoder.decode(value, { stream: true })
    const lines = buffer.split('\n')
    buffer = lines.pop() || ''

    for (const line of lines) {
      if (line.startsWith('event: ')) {
        currentEvent = line.slice(7).trim()
      } else if (line.startsWith('data: ')) {
        const data = JSON.parse(line.slice(6))
        switch (currentEvent) {
          case 'token':
            callbacks.onToken?.(data.delta)
            break
          case 'status':
            callbacks.onStatus?.(data.phase, data.tool, data.actionId, data.status)
            break
          case 'approval_requested':
            callbacks.onApprovalRequested?.({
              actionId: data.actionId,
              tool: data.tool,
              summary: data.summary,
              payload: data.payload ?? {},
            })
            break
          case 'done':
            callbacks.onDone?.(data.summary ?? '', data.usedTools ?? [], data.toolResults, data.actions)
            break
        }
      }
    }
  }
}

