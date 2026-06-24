import { getActivePinia } from 'pinia'
import { useAuthStore } from '@/stores/auth'

export class ApiClientError extends Error {
  status: number
  body: string | null

  constructor(message: string, status: number, body: string | null) {
    super(message)
    this.name = 'ApiClientError'
    this.status = status
    this.body = body
  }
}

function getBaseUrl(): string {
  return import.meta.env.VITE_API_BASE_URL ?? ''
}

function getTokenSilent(): string | null {
  try {
    const pinia = getActivePinia()
    if (!pinia) return null
    const auth = useAuthStore(pinia)
    return auth.getAccessToken()
  } catch {
    return null
  }
}

async function handleResponse(res: Response): Promise<unknown> {
  if (!res.ok) {
    const body = await res.text().catch(() => null)
    if (res.status === 401) {
      try {
        const pinia = getActivePinia()
        if (pinia) {
          useAuthStore(pinia).handleAuthorizationFailure()
        }
      } catch {}
    }
    throw new ApiClientError(
      body || `Request failed with status ${res.status}`,
      res.status,
      body,
    )
  }

  if (res.status === 204 || res.headers.get('content-length') === '0') {
    return null
  }

  const contentType = res.headers.get('content-type') ?? ''
  if (contentType.includes('application/json')) {
    return res.json()
  }

  return res.blob()
}

function buildHeaders(isBlob = false): Record<string, string> {
  const headers: Record<string, string> = {}
  if (!isBlob) {
    headers['Content-Type'] = 'application/json'
  }
  const token = getTokenSilent()
  if (token) {
    headers['Authorization'] = `Bearer ${token}`
  }
  return headers
}

export const apiClient = {
  async get<T = unknown>(path: string): Promise<T> {
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'GET',
      headers: buildHeaders(),
    })
    return handleResponse(res) as T
  },

  async post<T = unknown>(path: string, body?: unknown): Promise<T> {
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'POST',
      headers: buildHeaders(),
      body: body !== undefined ? JSON.stringify(body) : undefined,
    })
    return handleResponse(res) as T
  },

  async patch<T = unknown>(path: string, body?: unknown): Promise<T> {
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'PATCH',
      headers: buildHeaders(),
      body: body !== undefined ? JSON.stringify(body) : undefined,
    })
    return handleResponse(res) as T
  },

  async put<T = unknown>(path: string, body?: unknown): Promise<T> {
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'PUT',
      headers: buildHeaders(),
      body: body !== undefined ? JSON.stringify(body) : undefined,
    })
    return handleResponse(res) as T
  },

  async del<T = unknown>(path: string): Promise<T> {
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'DELETE',
      headers: buildHeaders(),
    })
    return handleResponse(res) as T
  },

  async download(path: string): Promise<Blob> {
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'GET',
      headers: buildHeaders(true),
    })
    return (await handleResponse(res)) as Blob
  },

  async upload<T = unknown>(path: string, formData: FormData): Promise<T> {
    const headers: Record<string, string> = {}
    const token = getTokenSilent()
    if (token) {
      headers['Authorization'] = `Bearer ${token}`
    }
    const res = await fetch(`${getBaseUrl()}${path}`, {
      method: 'POST',
      headers,
      body: formData,
    })
    return handleResponse(res) as T
  },

  /**
   * Upload via XHR so we can report progress and support cancellation —
   * `fetch` exposes neither for request bodies. Mirrors `upload`'s auth + error
   * handling. Used by the multi-file upload queue (plan 06 #5).
   */
  uploadProgress<T = unknown>(
    path: string,
    formData: FormData,
    opts?: { onProgress?: (fraction: number) => void; signal?: AbortSignal },
  ): Promise<T> {
    return new Promise<T>((resolve, reject) => {
      const xhr = new XMLHttpRequest()
      xhr.open('POST', `${getBaseUrl()}${path}`)
      const token = getTokenSilent()
      if (token) xhr.setRequestHeader('Authorization', `Bearer ${token}`)

      xhr.upload.onprogress = (e) => {
        if (e.lengthComputable && opts?.onProgress) opts.onProgress(e.loaded / e.total)
      }
      xhr.onload = () => {
        if (xhr.status >= 200 && xhr.status < 300) {
          const ct = xhr.getResponseHeader('content-type') ?? ''
          try {
            resolve((ct.includes('application/json') && xhr.responseText
              ? JSON.parse(xhr.responseText)
              : xhr.responseText) as T)
          } catch {
            resolve(xhr.responseText as T)
          }
        } else {
          if (xhr.status === 401) {
            try {
              const pinia = getActivePinia()
              if (pinia) useAuthStore(pinia).handleAuthorizationFailure()
            } catch {}
          }
          reject(new ApiClientError(xhr.responseText || `Upload failed with status ${xhr.status}`, xhr.status, xhr.responseText))
        }
      }
      xhr.onerror = () => reject(new ApiClientError('Network error during upload', 0, null))
      xhr.onabort = () => reject(new ApiClientError('Upload canceled', 0, null))

      if (opts?.signal) {
        if (opts.signal.aborted) { xhr.abort(); return }
        opts.signal.addEventListener('abort', () => xhr.abort(), { once: true })
      }
      xhr.send(formData)
    })
  },
}
