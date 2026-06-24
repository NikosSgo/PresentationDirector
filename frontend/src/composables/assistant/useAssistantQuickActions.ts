import { ref, type Ref } from 'vue'
import { toast } from 'vue-sonner'
import { useAssistantStore } from '@/stores/assistant'
import { assistantService } from '@/services/assistantService'
import { orchestratorChatService } from '@/services/orchestratorChatService'

/**
 * One-tap AI actions in the assistant panel (subtitles, pause/chapter detection,
 * edit-command parsing, motion graphics) — thin wrappers over primitive plugin ops.
 * Editorial planning (montage, camera focus, …) is NOT here: the chat orchestrator
 * composes those natively on the patch. Each action runs a service call, drops a
 * result card into the chat, and toggles its own loading flag.
 * See docs/refactor/04-code-architecture.md.
 *
 * `prompt` is shared with the panel's input — actions that consume it clear it.
 */
export function useAssistantQuickActions(projectId: Ref<string>, prompt: Ref<string>) {
  const assistantStore = useAssistantStore()

  const isSubtitling = ref(false)
  const isDetectingPauses = ref(false)
  const isDetectingChapters = ref(false)
  const isParsingCommand = ref(false)
  const isGeneratingMotionGraphic = ref(false)
  const motionGraphicModalOpen = ref(false)

  async function addCardToChat(text: string, payload: object) {
    try {
      const saved = await orchestratorChatService.saveCardMessage(projectId.value, text, payload)
      assistantStore.addCardEntry(projectId.value, saved)
    } catch {
      // If saving fails — show card locally as ephemeral (no persistence)
      assistantStore.addEntry({
        id: crypto.randomUUID(),
        projectId: projectId.value,
        role: 'assistant',
        prompt: '',
        response: null,
        error: null,
        createdAt: new Date().toISOString(),
        kind: 'card',
        payloadJson: JSON.stringify(payload),
      })
    }
  }

  async function triggerAutoSubtitles() {
    isSubtitling.value = true
    try {
      const plan = await assistantService.generateSubtitles(projectId.value)
      await addCardToChat('Subtitle Plan ready', { cardType: 'subtitle_plan', ...plan })
    } catch (e) {
      toast.error(`Subtitles failed: ${e}`)
    } finally {
      isSubtitling.value = false
    }
  }

  async function triggerAutoRemovePauses() {
    isDetectingPauses.value = true
    try {
      const plan = await assistantService.detectPauses(projectId.value)
      await addCardToChat(`Detected ${plan.pauseCount} pauses`, { cardType: 'pause_analysis', ...plan })
    } catch (e) {
      toast.error(`Pause removal failed: ${e}`)
    } finally {
      isDetectingPauses.value = false
    }
  }

  async function triggerAutoChapters() {
    isDetectingChapters.value = true
    try {
      const plan = await assistantService.detectChapters(projectId.value)
      await addCardToChat(`Detected ${plan.chapterCount} chapters`, { cardType: 'chapter_plan', ...plan })
    } catch (e) {
      toast.error(`Chapter detection failed: ${e}`)
    } finally {
      isDetectingChapters.value = false
    }
  }

  async function parseEditCommand(command: string) {
    isParsingCommand.value = true
    try {
      const plan = await assistantService.parseEditCommand(projectId.value, command)
      await addCardToChat('Edit command parsed', { cardType: 'edit_command', ...plan })
    } catch (e) {
      toast.error(`Edit command failed: ${e}`)
    } finally {
      isParsingCommand.value = false
    }
  }

  async function triggerMotionGraphic(opts: { prompt: string; startSeconds: number; durationSeconds: number; width: number; height: number; fps: number }) {
    motionGraphicModalOpen.value = false
    isGeneratingMotionGraphic.value = true
    try {
      const result = await assistantService.generateMotionGraphic(
        projectId.value, opts.prompt, opts.startSeconds,
        { durationSeconds: opts.durationSeconds, width: opts.width, height: opts.height, fps: opts.fps },
      )
      await addCardToChat('Motion graphic generated', { cardType: 'motion_graphic', ...result })
    } catch (e) {
      toast.error(`Motion graphic failed: ${e}`)
    } finally {
      isGeneratingMotionGraphic.value = false
    }
  }

  return {
    isSubtitling, isDetectingPauses, isDetectingChapters,
    isParsingCommand, isGeneratingMotionGraphic, motionGraphicModalOpen,
    addCardToChat,
    triggerAutoSubtitles, triggerAutoRemovePauses, triggerAutoChapters,
    parseEditCommand, triggerMotionGraphic,
  }
}
