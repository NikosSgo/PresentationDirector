import { ORCHESTRATOR_URL } from '@/config/orchestrator'
import { useAuthStore } from '@/stores/auth'
import { getActivePinia } from 'pinia'

export interface OrchestratorChatMessage {
  id: string
  role: 'user' | 'assistant'
  kind: 'text' | 'card'
  text: string
  payload_json: string | null
  created_at: string
}

export interface OrchestratorChatHistory {
  project_id: string
  conversation_id: string
  messages: OrchestratorChatMessage[]
}

function getToken(): string | null {
  try {
    const pinia = getActivePinia()
    if (!pinia) return null
    return useAuthStore(pinia).getAccessToken()
  } catch {
    return null
  }
}

function authHeaders(): Record<string, string> {
  const token = getToken()
  const base: Record<string, string> = { 'Content-Type': 'application/json' }
  if (token) base['Authorization'] = `Bearer ${token}`
  return base
}

export const orchestratorChatService = {
  async getHistory(projectId: string): Promise<OrchestratorChatHistory> {
    const res = await fetch(`${ORCHESTRATOR_URL}/director/chat/${projectId}`, {
      headers: authHeaders(),
    })
    if (!res.ok) throw new Error(`Chat history fetch failed: ${res.status}`)
    return res.json()
  },

  async saveCardMessage(
    projectId: string,
    text: string,
    payload: object,
  ): Promise<OrchestratorChatMessage> {
    const res = await fetch(`${ORCHESTRATOR_URL}/director/chat/${projectId}/cards`, {
      method: 'POST',
      headers: authHeaders(),
      body: JSON.stringify({ text, payload_json: JSON.stringify(payload) }),
    })
    if (!res.ok) throw new Error(`Save card failed: ${res.status}`)
    return res.json()
  },

  async clearHistory(projectId: string): Promise<void> {
    await fetch(`${ORCHESTRATOR_URL}/director/chat/${projectId}`, {
      method: 'DELETE',
      headers: authHeaders(),
    })
  },
}
