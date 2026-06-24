import { defineStore } from 'pinia'
import { ref, computed } from 'vue'
import { authConfig, getAuthorizeEndpoint, getTokenEndpoint, getEndSessionEndpoint } from '@/config/auth'
import { decodeJwt, readJwtExpiry, extractRoles, createRandomString, createCodeChallenge } from '@/utils/oidc'

interface AuthUser {
  isAuthenticated: boolean
  userId: string | null
  subjectId: string | null
  userName: string | null
  email: string | null
  roles: string[]
}

interface KeycloakTokenResponse {
  access_token: string
  expires_in: number
  id_token: string
  refresh_token?: string
  refresh_expires_in?: number
  token_type: string
}

interface StoredAuthSession {
  accessToken: string
  accessTokenExpiresAt: number
  idToken: string
  idTokenExpiresAt: number
  refreshToken: string | null
  refreshTokenExpiresAt: number | null
  currentUser: AuthUser
  returnUrl: string
}

interface PendingAuthRequest {
  codeVerifier: string
  returnUrl: string
  state: string
  nonce: string
}

const SESSION_STORAGE_KEY = 'director.auth.session'
const PENDING_REQUEST_KEY = 'director.auth.pending'
const REFRESH_SKEW_MS = 60_000

export const useAuthStore = defineStore('auth', () => {
  const user = ref<AuthUser | null>(null)
  const isLoading = ref(false)
  const error = ref<string | null>(null)
  const session = ref<StoredAuthSession | null>(null)
  let refreshTimer: ReturnType<typeof setTimeout> | null = null

  const isAuthenticated = computed(() => user.value?.isAuthenticated ?? false)

  function initFromStorage() {
    const stored = readSession()
    if (stored) {
      if (Date.now() >= stored.idTokenExpiresAt - REFRESH_SKEW_MS) {
        if (stored.refreshToken) {
          refreshSession(stored.refreshToken, stored.returnUrl).catch(() => clearAuth())
        } else {
          clearAuth()
        }
      } else {
        setSession(stored)
      }
    }
  }

  function getAccessToken(): string | null {
    const s = session.value
    if (!s) return null
    if (Date.now() >= s.accessTokenExpiresAt - REFRESH_SKEW_MS) {
      refreshSession().catch(() => clearAuth())
    }
    return s.accessToken
  }

  async function startLogin(returnUrl: string) {
    const normalized = returnUrl.startsWith('/') ? returnUrl : `/${returnUrl}`
    const pending = await createPendingRequest(normalized)
    storePendingRequest(pending)

    const authorizeUrl = new URL(getAuthorizeEndpoint())
    authorizeUrl.searchParams.set('client_id', authConfig.clientId)
    authorizeUrl.searchParams.set('response_type', 'code')
    authorizeUrl.searchParams.set('scope', authConfig.scopes.join(' '))
    authorizeUrl.searchParams.set('redirect_uri', buildRedirectUri())
    authorizeUrl.searchParams.set('state', pending.state)
    authorizeUrl.searchParams.set('nonce', pending.nonce)
    authorizeUrl.searchParams.set('code_challenge', await createCodeChallenge(pending.codeVerifier))
    authorizeUrl.searchParams.set('code_challenge_method', 'S256')

    window.location.assign(authorizeUrl.toString())
  }

  async function handleCallback(callbackUrl: string): Promise<string> {
    isLoading.value = true
    error.value = null

    try {
      const pending = readPendingRequest()
      if (!pending) throw new Error('Missing pending login request')

      const callback = new URL(callbackUrl, window.location.origin)
      const err = callback.searchParams.get('error')
      if (err) {
        const desc = callback.searchParams.get('error_description')
        throw new Error(desc ? `${err}: ${desc}` : err)
      }

      const code = callback.searchParams.get('code')
      const state = callback.searchParams.get('state')
      if (!code || !state) throw new Error('Authorization response missing code or state')
      if (state !== pending.state) throw new Error('Authorization state mismatch')

      const tokenResponse = await exchangeAuthorizationCode(code, pending.codeVerifier)
      validateNonce(tokenResponse.id_token, pending.nonce)
      const s = toStoredSession(tokenResponse, pending.returnUrl)
      setSession(s)
      clearPendingRequest()

      return s.returnUrl
    } catch (err) {
      clearAuth()
      clearPendingRequest()
      error.value = err instanceof Error ? err.message : 'Login failed'
      throw err
    } finally {
      isLoading.value = false
    }
  }

  async function logout() {
    const s = session.value
    clearAuth()
    const logoutUrl = new URL(getEndSessionEndpoint())
    logoutUrl.searchParams.set('post_logout_redirect_uri', buildAppUrl(authConfig.postLogoutRedirectPath))
    if (s?.idToken) {
      logoutUrl.searchParams.set('id_token_hint', s.idToken)
    }
    logoutUrl.searchParams.set('client_id', authConfig.clientId)
    window.location.assign(logoutUrl.toString())
  }

  function handleAuthorizationFailure() {
    clearAuth()
  }

  function setSession(s: StoredAuthSession) {
    session.value = s
    user.value = s.currentUser
    error.value = null
    window.sessionStorage.setItem(SESSION_STORAGE_KEY, JSON.stringify(s))
    scheduleRefresh(s)
  }

  function clearAuth() {
    session.value = null
    user.value = null
    error.value = null
    cancelRefreshTimer()
    window.sessionStorage.removeItem(SESSION_STORAGE_KEY)
  }

  function readSession(): StoredAuthSession | null {
    const raw = window.sessionStorage.getItem(SESSION_STORAGE_KEY)
    if (!raw) return null
    try { return JSON.parse(raw) as StoredAuthSession }
    catch { window.sessionStorage.removeItem(SESSION_STORAGE_KEY); return null }
  }

  function storePendingRequest(req: PendingAuthRequest) {
    window.sessionStorage.setItem(PENDING_REQUEST_KEY, JSON.stringify(req))
  }

  function readPendingRequest(): PendingAuthRequest | null {
    const raw = window.sessionStorage.getItem(PENDING_REQUEST_KEY)
    if (!raw) return null
    try { return JSON.parse(raw) as PendingAuthRequest }
    catch { window.sessionStorage.removeItem(PENDING_REQUEST_KEY); return null }
  }

  function clearPendingRequest() {
    window.sessionStorage.removeItem(PENDING_REQUEST_KEY)
  }

  function scheduleRefresh(s: StoredAuthSession) {
    cancelRefreshTimer()
    if (!s.refreshToken) return
    const delay = Math.max(s.accessTokenExpiresAt - Date.now() - REFRESH_SKEW_MS, 5_000)
    refreshTimer = setTimeout(() => {
      refreshSession().catch(() => clearAuth())
    }, delay)
  }

  function cancelRefreshTimer() {
    if (refreshTimer !== null) {
      clearTimeout(refreshTimer)
      refreshTimer = null
    }
  }

  async function refreshSession(refreshTokenOverride?: string, returnUrlOverride?: string): Promise<StoredAuthSession> {
    const s = session.value
    const refreshToken = refreshTokenOverride ?? s?.refreshToken
    if (!refreshToken) throw new Error('No refresh token available')

    const body = new URLSearchParams()
    body.set('grant_type', 'refresh_token')
    body.set('client_id', authConfig.clientId)
    body.set('refresh_token', refreshToken)

    const response = await fetch(getTokenEndpoint(), {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: body.toString(),
    })

    if (!response.ok) throw new Error(`Refresh failed with status ${response.status}`)

    const tokenResponse = (await response.json()) as KeycloakTokenResponse
    const next = toStoredSession(tokenResponse, returnUrlOverride ?? s?.returnUrl ?? '/director/projects')
    setSession(next)
    return next
  }

  async function exchangeAuthorizationCode(code: string, codeVerifier: string): Promise<KeycloakTokenResponse> {
    const body = new URLSearchParams()
    body.set('grant_type', 'authorization_code')
    body.set('client_id', authConfig.clientId)
    body.set('code', code)
    body.set('redirect_uri', buildRedirectUri())
    body.set('code_verifier', codeVerifier)

    const response = await fetch(getTokenEndpoint(), {
      method: 'POST',
      headers: { 'Content-Type': 'application/x-www-form-urlencoded' },
      body: body.toString(),
    })

    if (!response.ok) {
      const text = await response.text()
      throw new Error(text || `Token exchange failed with status ${response.status}`)
    }

    return (await response.json()) as KeycloakTokenResponse
  }

  async function createPendingRequest(returnUrl: string): Promise<PendingAuthRequest> {
    return {
      codeVerifier: createRandomString(64),
      returnUrl,
      state: createRandomString(48),
      nonce: createRandomString(48),
    }
  }

  function toStoredSession(tokenResponse: KeycloakTokenResponse, returnUrl: string): StoredAuthSession {
    const idClaims = decodeJwt(tokenResponse.id_token)
    const accessClaims = decodeJwt(tokenResponse.access_token)
    const currentUser = toCurrentUser(idClaims, accessClaims)
    return {
      accessToken: tokenResponse.access_token,
      accessTokenExpiresAt: Date.now() + tokenResponse.expires_in * 1000,
      idToken: tokenResponse.id_token,
      idTokenExpiresAt: readJwtExpiry(idClaims),
      refreshToken: tokenResponse.refresh_token ?? null,
      refreshTokenExpiresAt: tokenResponse.refresh_expires_in ? Date.now() + tokenResponse.refresh_expires_in * 1000 : null,
      currentUser,
      returnUrl,
    }
  }

  function toCurrentUser(idClaims: Record<string, unknown>, accessClaims: Record<string, unknown>): AuthUser {
    const claims = { ...accessClaims, ...idClaims } as any
    const roles = extractRoles(claims)
    return {
      isAuthenticated: true,
      userId: claims.user_id ?? claims.sub ?? null,
      subjectId: claims.sub ?? null,
      userName: claims.preferred_username ?? claims.name ?? null,
      email: claims.email ?? null,
      roles,
    }
  }

  function validateNonce(token: string, expectedNonce: string) {
    const claims = decodeJwt(token)
    if (claims.nonce !== expectedNonce) {
      throw new Error('ID token nonce mismatch')
    }
  }

  function buildRedirectUri(): string {
    return `${window.location.origin}${authConfig.redirectPath}`
  }

  function buildAppUrl(path: string): string {
    return `${window.location.origin}${path}`
  }

  initFromStorage()

  return {
    user, isLoading, error, isAuthenticated,
    startLogin, handleCallback, logout, getAccessToken, handleAuthorizationFailure,
  }
})
