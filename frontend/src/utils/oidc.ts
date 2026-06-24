export interface JwtClaims {
  [key: string]: unknown
  sub?: string
  preferred_username?: string
  name?: string
  email?: string
  user_id?: string
  exp?: number
  nonce?: string
  realm_access?: {
    roles?: string[]
  }
  resource_access?: Record<string, { roles?: string[] }>
}

function base64UrlEncode(bytes: Uint8Array): string {
  let binary = ''
  for (const byte of bytes) {
    binary += String.fromCharCode(byte)
  }
  return btoa(binary)
    .replace(/\+/g, '-')
    .replace(/\//g, '_')
    .replace(/=+$/g, '')
}

function padBase64(value: string): string {
  const padding = value.length % 4
  if (padding === 0) return value
  return `${value}${'='.repeat(4 - padding)}`
}

export function createRandomString(length: number): string {
  const buffer = new Uint8Array(length)
  crypto.getRandomValues(buffer)
  return base64UrlEncode(buffer)
}

export async function createCodeChallenge(verifier: string): Promise<string> {
  const digest = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(verifier))
  return base64UrlEncode(new Uint8Array(digest))
}

export function decodeJwt(token: string): JwtClaims {
  const parts = token.split('.')
  if (parts.length < 2) throw new Error('Invalid JWT token')
  const payload = parts[1]
  const normalized = payload.replace(/-/g, '+').replace(/_/g, '/')
  const json = atob(padBase64(normalized))
  return JSON.parse(json) as JwtClaims
}

export function readJwtExpiry(claims: JwtClaims): number {
  const exp = claims.exp
  return typeof exp === 'number' ? exp * 1000 : Date.now()
}

export function extractRoles(claims: JwtClaims): string[] {
  const roles = new Set<string>()
  const realmRoles = claims.realm_access?.roles ?? []
  for (const role of realmRoles) {
    if (role) roles.add(role)
  }
  const resourceRoles = claims.resource_access ?? {}
  for (const client of Object.values(resourceRoles)) {
    for (const role of client.roles ?? []) {
      if (role) roles.add(role)
    }
  }
  return Array.from(roles)
}
