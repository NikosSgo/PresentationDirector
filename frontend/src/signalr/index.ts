import { inject, onMounted, onUnmounted, type App } from 'vue'
import { SignalRService } from './SignalRService'
import { SIGNALR_KEY, type SignalREventMap } from './types'

/** Install the SignalRService as a global app-level provide */
export function createSignalRPlugin(): { install(app: App): void } {
  return {
    install(app: App) {
      const service = new SignalRService()
      app.provide(SIGNALR_KEY, service)
    },
  }
}

/** Inject the singleton SignalR service (call inside setup()) */
export function injectSignalR(): SignalRService {
  const service = inject(SIGNALR_KEY)
  if (!service) {
    throw new Error(
      'SignalRService not provided. Ensure createSignalRPlugin() is installed in main.ts',
    )
  }
  return service
}

/**
 * Convenience composable — registers a typed SignalR event handler
 * scoped to the component's lifecycle (auto cleanup on unmount).
 *
 * @example
 * ```ts
 * useSignalREvent('director.execution.node.progress', (data) => {
 *   console.log(data.progress)
 * })
 * ```
 */
export function useSignalREvent<E extends keyof SignalREventMap>(
  event: E,
  handler: (data: SignalREventMap[E]) => void,
): void {
  const signalR = injectSignalR()
  onMounted(() => signalR.on(event, handler))
  onUnmounted(() => signalR.off(event, handler))
}
