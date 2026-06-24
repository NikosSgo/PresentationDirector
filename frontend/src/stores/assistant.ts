import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import type {
  ApprovalRequestPayload,
  DirectorAssistantChatEntry,
  DirectorAssistantResponse,
} from '@/types/director-assistant'
import {
  orchestratorChatService,
  type OrchestratorChatMessage,
} from '@/services/orchestratorChatService'

export const useAssistantStore = defineStore('assistant', () => {
  const entries = ref<DirectorAssistantChatEntry[]>([])
  const pendingApprovals = ref<ApprovalRequestPayload[]>([])
  const historyLoaded = ref(false)

  const chatHistory = computed(() =>
    [...entries.value].sort((a, b) => a.createdAt.localeCompare(b.createdAt)),
  )

  const hasPendingApprovals = computed(() => pendingApprovals.value.length > 0)

  async function loadHistory(projectId: string): Promise<void> {
    try {
      const history = await orchestratorChatService.getHistory(projectId)
      const restored: DirectorAssistantChatEntry[] = history.messages.map(
        (m: OrchestratorChatMessage) => {
          if (m.kind === 'card') {
            return {
              id: m.id,
              projectId,
              role: 'assistant' as const,
              prompt: '',
              response: null,
              error: null,
              createdAt: m.created_at,
              kind: 'card' as const,
              payloadJson: m.payload_json,
            }
          }
          return {
            id: m.id,
            projectId,
            role: m.role,
            prompt: m.role === 'user' ? m.text : '',
            response:
              m.role === 'assistant'
                ? { summary: '', answer: m.text, suggestedOperations: [], nextActions: [] }
                : null,
            error: null,
            createdAt: m.created_at,
            kind: 'text' as const,
            payloadJson: null,
          }
        },
      )
      entries.value = restored
      historyLoaded.value = true
    } catch {
      historyLoaded.value = true
    }
  }

  function addEntry(entry: DirectorAssistantChatEntry) {
    entries.value = [...entries.value, entry]
  }

  function addCardEntry(projectId: string, savedMsg: OrchestratorChatMessage) {
    entries.value = [
      ...entries.value,
      {
        id: savedMsg.id,
        projectId,
        role: 'assistant',
        prompt: '',
        response: null,
        error: null,
        createdAt: savedMsg.created_at,
        kind: 'card',
        payloadJson: savedMsg.payload_json,
      },
    ]
  }

  function updateEntryResponse(id: string, patch: Partial<DirectorAssistantResponse>) {
    const idx = entries.value.findIndex((e) => e.id === id)
    if (idx === -1) return
    const entry = entries.value[idx]
    if (!entry.response) return
    const updated: DirectorAssistantChatEntry = {
      ...entry,
      response: { ...entry.response, ...patch },
    }
    const copy = [...entries.value]
    copy[idx] = updated
    entries.value = copy
  }

  function updateEntryError(id: string, errorMsg: string) {
    const idx = entries.value.findIndex((e) => e.id === id)
    if (idx === -1) return
    const copy = [...entries.value]
    copy[idx] = { ...copy[idx], error: errorMsg }
    entries.value = copy
  }

  function addPendingApproval(approval: ApprovalRequestPayload) {
    pendingApprovals.value = [...pendingApprovals.value, approval]
  }

  function removePendingApproval(actionId: string) {
    pendingApprovals.value = pendingApprovals.value.filter((a) => a.actionId !== actionId)
  }

  function clear() {
    entries.value = []
    pendingApprovals.value = []
    historyLoaded.value = false
  }

  return {
    entries,
    pendingApprovals,
    historyLoaded,
    chatHistory,
    hasPendingApprovals,
    loadHistory,
    addEntry,
    addCardEntry,
    updateEntryResponse,
    updateEntryError,
    addPendingApproval,
    removePendingApproval,
    clear,
  }
})
