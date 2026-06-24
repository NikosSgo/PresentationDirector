function resolveAuthority(): string {
  if (import.meta.env.DEV) {
    return 'http://localhost:8080/realms/loosely-coupled-monolith'
  }
  const origin = typeof window !== 'undefined' ? window.location.origin : ''
  return `${origin}/realms/loosely-coupled-monolith`
}

export const authConfig = {
  authority: resolveAuthority(),
  clientId: 'director-spa',
  redirectPath: '/login/callback',
  postLogoutRedirectPath: '/login',
  scopes: ['openid', 'profile', 'email', 'roles'],
} as const

export function getAuthorizeEndpoint(): string {
  return `${authConfig.authority}/protocol/openid-connect/auth`
}

export function getTokenEndpoint(): string {
  return `${authConfig.authority}/protocol/openid-connect/token`
}

export function getEndSessionEndpoint(): string {
  return `${authConfig.authority}/protocol/openid-connect/logout`
}
