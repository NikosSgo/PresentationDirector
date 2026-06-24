import {
  HubConnectionBuilder,
  HubConnectionState,
  LogLevel,
  type HubConnection,
} from '@microsoft/signalr'
import { getActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/auth'
import type { SignalREventMap } from './types'

function getBaseUrl(): string {
  return import.meta.env.VITE_API_BASE_URL ?? ''
}

function getHubUrl(): string {
  return `${getBaseUrl()}/hubs/director/execution`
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

/**
 * Typed SignalR service — singleton, provided via Vue's `provide/inject`.
 *
 * Lifecycle (lives at app level, driven by auth state):
 *   `connect()` — establish WebSocket (called by App.vue when authenticated)
 *   `disconnect()` — tear down (called by App.vue on logout)
 *
 * Per-page subscriptions:
 *   `joinProjectExecutions(projectId)` — subscribe to all execution groups
 *   `joinExecution(executionId)` — subscribe to a single execution
 *
 * Components listen to typed events via `useSignalREvent(event, handler)`.
 */
export class SignalRService {
  private _connection: HubConnection | null = null
  private _projectId: string | null = null
  private _handlerRegistry = new Map<string, Set<(...args: any[]) => void>>()

  get connected(): boolean {
    return this._connection?.state === HubConnectionState.Connected
  }

  /** Establish WebSocket. No-ops if already connected. */
  async connect(): Promise<void> {
    if (this._connection?.state === HubConnectionState.Connected) return
    if (this._connection) {
      await this._connection.stop()
      this._connection = null
    }

    const token = getToken()
    if (!token) {
      console.warn('[SignalR] No auth token — skipping connection')
      return
    }

    this._connection = new HubConnectionBuilder()
      .withUrl(getHubUrl(), {
        accessTokenFactory: () => getToken() ?? '',
      })
      .withAutomaticReconnect([0, 2000, 5000, 10_000, 30_000])
      .configureLogging(LogLevel.Warning)
      .build()

    // Re-register all tracked handlers on the new connection
    for (const [event, handlers] of this._handlerRegistry) {
      for (const handler of handlers) {
        this._connection.on(event, handler)
      }
    }

    this._connection.onreconnected(() => {
      if (this._projectId) {
        this.joinProjectExecutions(this._projectId)
      }
    })

    try {
      await this._connection.start()
      // Re-join project groups if we know which one
      if (this._projectId) {
        await this.joinProjectExecutions(this._projectId)
      }
    } catch (err) {
      console.error('[SignalR] Connection failed:', err)
    }
  }

  /** Tear down WebSocket. Safe to call multiple times. */
  async disconnect(): Promise<void> {
    if (!this._connection) return
    try {
      await this._connection.stop()
    } catch { /* ignore */ }
    this._connection = null
    this._projectId = null
  }

  // ── Typed event subscription ──

  on<E extends keyof SignalREventMap>(
    event: E,
    handler: (data: SignalREventMap[E]) => void,
  ): void {
    const eventName = event as string
    const wrapped = handler as (...args: any[]) => void
    this._connection?.on(eventName, wrapped)

    let handlers = this._handlerRegistry.get(eventName)
    if (!handlers) {
      handlers = new Set()
      this._handlerRegistry.set(eventName, handlers)
    }
    handlers.add(wrapped)
  }

  off<E extends keyof SignalREventMap>(
    event: E,
    handler: (data: SignalREventMap[E]) => void,
  ): void {
    const eventName = event as string
    const wrapped = handler as (...args: any[]) => void
    this._connection?.off(eventName, wrapped)

    const handlers = this._handlerRegistry.get(eventName)
    if (handlers) {
      handlers.delete(wrapped)
      if (handlers.size === 0) this._handlerRegistry.delete(eventName)
    }
  }

  // ── Server-invokable methods ──

  async joinExecution(executionId: string): Promise<void> {
    if (!this._connection || this._connection.state !== HubConnectionState.Connected) return
    try {
      await this._connection.invoke('JoinExecution', this._projectId, executionId)
    } catch (err) {
      console.error('[SignalR] Failed to join execution:', err)
    }
  }

  /** Subscribe to ALL execution groups for a project. */
  async joinProjectExecutions(projectId: string): Promise<void> {
    this._projectId = projectId
    if (!this._connection || this._connection.state !== HubConnectionState.Connected) return
    try {
      await this._connection.invoke('JoinProjectExecutions', projectId)
    } catch (err) {
      console.error('[SignalR] Failed to join project executions:', err)
    }
  }
}
