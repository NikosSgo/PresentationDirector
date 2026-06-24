import { apiClient } from './apiClient'

export interface LoginUrlResponse {
  url: string
}

export interface TokenResponse {
  access_token: string
}

export const authService = {
  getLoginUrl(): Promise<LoginUrlResponse> {
    return apiClient.get<LoginUrlResponse>('/auth/login')
  },

  handleCallback(code: string, state: string): Promise<TokenResponse> {
    return apiClient.post<TokenResponse>('/auth/login/callback', { code, state })
  },
}
