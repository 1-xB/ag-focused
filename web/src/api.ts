export interface AuthStatus {
  setupRequired: boolean
}

export interface Settings {
  adGuardUrl: string | null
  adGuardUsername: string | null
  adGuardPasswordConfigured: boolean
  unlockDelaySeconds: number
  unlockPromptText: string
}

export interface SettingsUpdate {
  adGuardUrl: string | null
  adGuardUsername: string | null
  adGuardPassword: string | null
  unlockDelaySeconds: number
  unlockPromptText: string
}

export interface ClientProfile {
  services: string[]
  customDomains: string[]
  youtubeNoFeed: boolean
}

export interface Client {
  name: string
  identifiers: string[]
  profile: ClientProfile
}

export interface ClientList {
  clients: Client[]
  lastSynchronizedAt: string | null
}

export interface BlockedService {
  id: string
  name: string
}

export type SessionStatus =
  | 'starting'
  | 'active'
  | 'restoring'
  | 'completed'
  | 'cancelled'
  | 'failed'

export interface FocusSession {
  id: string
  status: SessionStatus
  startedAt: string
  endsAt: string
  clientNames: string[]
  stopRequestedAt: string | null
  stopConfirmAvailableAt: string | null
  warning: string | null
}

export interface FocusStatus {
  session: FocusSession | null
}

export interface FocusSelection {
  clientName: string
  services: string[]
  customDomains: string[]
  youtubeNoFeed: boolean
}

export class ApiError extends Error {
  readonly status: number
  readonly confirmAvailableAt?: string

  constructor(
    message: string,
    status: number,
    confirmAvailableAt?: string,
  ) {
    super(message)
    this.name = 'ApiError'
    this.status = status
    this.confirmAvailableAt = confirmAvailableAt
  }
}

export async function request<T>(
  path: string,
  init: RequestInit = {},
): Promise<T> {
  const headers = new Headers(init.headers)
  if (init.body !== undefined) headers.set('Content-Type', 'application/json')

  let response: Response
  try {
    response = await fetch(path, {
      ...init,
      headers,
      credentials: 'include',
    })
  } catch {
    throw new ApiError('Nie można połączyć się z serwerem ag-focused.', 0)
  }

  if (!response.ok) {
    let message = `Żądanie nie powiodło się (${response.status}).`
    let confirmAvailableAt: string | undefined
    try {
      const problem = (await response.json()) as {
        detail?: string
        title?: string
        confirmAvailableAt?: string
      }
      message = problem.detail || problem.title || message
      confirmAvailableAt = problem.confirmAvailableAt
    } catch {
      message = response.statusText || message
    }

    throw new ApiError(message, response.status, confirmAvailableAt)
  }

  if (response.status === 204) return undefined as T
  return (await response.json()) as T
}

export const authApi = {
  status: () => request<AuthStatus>('/api/auth/status'),
  setup: (password: string) =>
    request<void>('/api/auth/setup', {
      method: 'POST',
      body: JSON.stringify({ password }),
    }),
  login: (password: string) =>
    request<void>('/api/auth/login', {
      method: 'POST',
      body: JSON.stringify({ password }),
    }),
  logout: () => request<void>('/api/auth/logout', { method: 'POST' }),
}

export const settingsApi = {
  get: () => request<Settings>('/api/settings'),
  save: (settings: SettingsUpdate) =>
    request<Settings>('/api/settings', {
      method: 'PUT',
      body: JSON.stringify(settings),
    }),
  testAdGuard: () => request<void>('/api/adguard/test', { method: 'POST' }),
}

export const clientsApi = {
  list: () => request<ClientList>('/api/clients'),
  saveProfile: (clientName: string, profile: ClientProfile) =>
    request<ClientProfile>(`/api/clients/${encodeURIComponent(clientName)}/profile`, {
      method: 'PUT',
      body: JSON.stringify({ clientName, ...profile }),
    }),
}

export const servicesApi = {
  list: () => request<BlockedService[]>('/api/services'),
}

export const focusApi = {
  status: () => request<FocusStatus>('/api/status'),
  start: (durationMinutes: number, clients: FocusSelection[]) =>
    request<FocusStatus>('/api/focus/start', {
      method: 'POST',
      body: JSON.stringify({ durationMinutes, clients }),
    }),
  requestStop: () =>
    request<FocusStatus>('/api/focus/stop-request', { method: 'POST' }),
  cancelStop: () =>
    request<FocusStatus>('/api/focus/stop-cancel', { method: 'POST' }),
  confirmStop: () => request<void>('/api/focus/stop-confirm', { method: 'POST' }),
}
