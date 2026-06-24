import { onMounted, onUnmounted, ref } from 'vue'

export interface HotkeyConfig {
  key: string
  ctrl?: boolean
  meta?: boolean
  alt?: boolean
  shift?: boolean
  context?: string
  description?: string
  priority?: number
  handler: (event: KeyboardEvent) => void
}

const currentContext = ref('global')
const handlers = new Map<string, HotkeyConfig>()

function matchesHotkey(event: KeyboardEvent, config: HotkeyConfig): boolean {
  if (event.key.toLowerCase() !== config.key.toLowerCase()) return false

  const isMac = /Mac|iPod|iPhone|iPad/.test(navigator.platform)
  const hasCtrlOrMeta = isMac ? event.metaKey : event.ctrlKey

  if (config.ctrl || config.meta) {
    if (!hasCtrlOrMeta) return false
  } else if (event.ctrlKey || event.metaKey) {
    return false
  }

  if (config.alt ? !event.altKey : event.altKey) return false
  if (config.shift ? !event.shiftKey : event.shiftKey) return false

  return true
}

function handleKeydown(event: KeyboardEvent): void {
  const target = event.target as HTMLElement
  const isEditable =
    target.isContentEditable ||
    target instanceof HTMLInputElement ||
    target instanceof HTMLTextAreaElement ||
    target instanceof HTMLSelectElement

  if (isEditable && !event.ctrlKey && !event.metaKey && !event.altKey && event.key !== 'Escape') {
    return
  }

  const ctx = currentContext.value
  const sorted = Array.from(handlers.values())
    .filter((h) => !h.context || h.context === ctx)
    .sort((a, b) => (b.priority ?? 0) - (a.priority ?? 0))

  for (const config of sorted) {
    if (!matchesHotkey(event, config)) continue
    event.preventDefault()
    event.stopPropagation()
    config.handler(event)
    return
  }
}

let isInitialized = false

export function useHotkey() {
  function setContext(context: string) {
    currentContext.value = context
  }

  function register(config: HotkeyConfig): () => void {
    const id = `${config.context ?? 'global'}+${config.ctrl ? 'ctrl+' : ''}${config.alt ? 'alt+' : ''}${config.shift ? 'shift+' : ''}${config.key.toLowerCase()}`
    handlers.set(id, config)
    return () => { handlers.delete(id) }
  }

  onMounted(() => {
    if (!isInitialized) {
      document.addEventListener('keydown', handleKeydown, true)
      isInitialized = true
    }
  })

  onUnmounted(() => {
    // keep listener alive — other components may need it
  })

  return { setContext, register, currentContext }
}
