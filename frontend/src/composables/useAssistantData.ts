import { useMutation } from '@pinia/colada'
import { assistantService } from '@/services/assistantService'

export function useAssistantQuery(projectId: string) {
  return useMutation({
    mutation: (prompt: string) =>
      assistantService.query(projectId, prompt),
  })
}
