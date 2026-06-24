import { apiClient } from './apiClient'
import type { DirectorAssistantResponse, AiActivityDto, ProactiveSuggestionDto } from '@/types/director-assistant'

export interface ChapterPlan {
  chapterCount: number
  totalDuration: number
  assetName: string
  chapters: Array<{ title: string; startSeconds: number; endSeconds: number }>
}

export interface PauseAnalysis {
  assetId: string
  assetName: string
  totalDuration: number
  defaultThreshold: number
  pauseCount: number
  removedSeconds: number
  pauses: Array<{ startSeconds: number; endSeconds: number; gapSeconds: number }>
  transcriptWords: Array<{ text: string; start: number; end: number }>
  transcriptSegments: Array<{ start: number; end: number; text: string }>
}

export interface SubtitlePlan {
  patchId: string
  srtContent: string
  vttContent?: string
  segmentCount: number
  durationSeconds: number
  assetName: string
}

export interface EditCommandPlan {
  explanation: string
  operations: Array<{ operationType: string; payloadJson: string }>
  patchId: string
}

export interface MotionGraphicPlan {
  assetId: string
  assetName: string
  componentCode: string
  compositionId: string
  durationSeconds: number
  storageKey: string
}

export interface MotionGraphicClarification {
  clarification: string
}

export type MotionGraphicResult = MotionGraphicPlan | MotionGraphicClarification

export function isMotionGraphicClarification(r: MotionGraphicResult): r is MotionGraphicClarification {
  return 'clarification' in r
}

export const assistantService = {
  query(projectId: string, prompt: string): Promise<DirectorAssistantResponse> {
    return apiClient.post<DirectorAssistantResponse>(
      `/api/director/projects/${projectId}/assistant/query`,
      { prompt },
    )
  },

  getActivities(projectId: string, limit?: number): Promise<AiActivityDto[]> {
    const qs = limit !== undefined ? `?limit=${limit}` : ''
    return apiClient.get<AiActivityDto[]>(
      `/api/director/projects/${projectId}/activities${qs}`,
    )
  },

  registerAutonomous(projectId: string): Promise<void> {
    return apiClient.post<void>(`/proactive/register/${projectId}`)
  },

  unregisterAutonomous(projectId: string): Promise<void> {
    return apiClient.post<void>(`/proactive/unregister/${projectId}`)
  },

  getSuggestions(projectId: string): Promise<ProactiveSuggestionDto[]> {
    return apiClient.get<ProactiveSuggestionDto[]>(`/proactive/suggestions/${projectId}`)
  },

  generateSubtitles(projectId: string, assetId?: string): Promise<SubtitlePlan> {
    return apiClient.post<SubtitlePlan>(
      `/api/director/projects/${projectId}/ai/auto-subtitles`,
      { assetId: assetId ?? null },
    )
  },

  applySubtitles(projectId: string, patchId: string): Promise<{ executionId: string }> {
    return apiClient.post<{ executionId: string }>(
      `/api/director/projects/${projectId}/ai/auto-subtitles/${patchId}/apply`,
      {},
    )
  },

  detectPauses(projectId: string, assetId?: string, threshold = 0.5): Promise<PauseAnalysis> {
    return apiClient.post<PauseAnalysis>(
      `/api/director/projects/${projectId}/ai/auto-pauses`,
      { assetId: assetId ?? null, threshold },
    )
  },

  detectChapters(projectId: string, assetId?: string): Promise<ChapterPlan> {
    return apiClient.post<ChapterPlan>(
      `/api/director/projects/${projectId}/ai/auto-chapters`,
      { assetId: assetId ?? null },
    )
  },

  generateMotionGraphic(
    projectId: string,
    prompt: string,
    startSeconds: number,
    opts?: { durationSeconds?: number; width?: number; height?: number; fps?: number },
  ): Promise<MotionGraphicResult> {
    return apiClient.post<MotionGraphicResult>(
      `/api/director/projects/${projectId}/ai/motion-graphic`,
      { prompt, startSeconds, ...opts },
    )
  },

  parseEditCommand(projectId: string, command: string): Promise<EditCommandPlan> {
    return apiClient.post<EditCommandPlan>(
      `/api/director/projects/${projectId}/ai/edit-command/parse`,
      { command },
    )
  },

  applyEditCommand(projectId: string, patchId: string): Promise<{ patchId: string }> {
    return apiClient.post<{ patchId: string }>(
      `/api/director/projects/${projectId}/ai/edit-command/${patchId}/apply`,
      {},
    )
  },
}

export const patchService = {
  createPatch(projectId: string): Promise<{ patchId: string }> {
    return apiClient.post<{ patchId: string }>(
      `/api/director/projects/${projectId}/patches`,
      {},
    )
  },

  addOperation(
    projectId: string,
    patchId: string,
    op: { operationType: string; payloadJson: string },
  ): Promise<void> {
    return apiClient.post<void>(
      `/api/director/projects/${projectId}/patches/${patchId}/operations`,
      { operationType: op.operationType, operationVersion: 1, pluginKey: null, payloadJson: op.payloadJson },
    )
  },

  submitPatch(projectId: string, patchId: string): Promise<void> {
    return apiClient.post<void>(
      `/api/director/projects/${projectId}/patches/${patchId}:submit`,
      {},
    )
  },
}
