import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  ApiError,
  authApi,
  clientsApi,
  focusApi,
  settingsApi,
  type Client,
  type FocusSession,
  type FocusStatus,
  type Settings,
  type SettingsUpdate,
} from './api'
import { AuthScreen } from './components/AuthScreen'
import { ClientCard } from './components/ClientCard'
import { SettingsPanel } from './components/SettingsPanel'
import './App.css'

type Screen = 'checking' | 'setup' | 'login' | 'offline' | 'app'
type DurationChoice = '25' | '60' | '120' | 'custom'

const selectedClientsStorageKey = 'ag-focused.selected-clients'

function readSelectedClientNames() {
  try {
    const stored = window.localStorage.getItem(selectedClientsStorageKey)
    if (stored === null) return new Set<string>()

    const names: unknown = JSON.parse(stored)
    if (Array.isArray(names) && names.every((name) => typeof name === 'string')) {
      return new Set(names)
    }

    console.warn('Stored selected-client preference has an invalid format.')
  } catch (error) {
    console.warn('Could not read selected-client preference.', error)
  }

  return new Set<string>()
}

function retainKnownClientNames(names: Set<string>, clients: Client[]) {
  const knownNames = new Set(clients.map((client) => client.name))
  return new Set([...names].filter((name) => knownNames.has(name)))
}

function formatClock(milliseconds: number) {
  const totalSeconds = Math.max(0, Math.ceil(milliseconds / 1000))
  const hours = Math.floor(totalSeconds / 3600)
  const minutes = Math.floor((totalSeconds % 3600) / 60)
  const seconds = totalSeconds % 60
  return [hours, minutes, seconds].map((part) => String(part).padStart(2, '0')).join(':')
}

function formatDate(value: string | null) {
  if (!value) return 'Jeszcze nie synchronizowano'
  return new Intl.DateTimeFormat('pl-PL', {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(new Date(value))
}

function Brand() {
  return (
    <a className="brand" href="/" aria-label="ag-focused — strona główna">
      <span className="brand-mark" aria-hidden="true">
        <svg viewBox="0 0 32 32" fill="none">
          <path d="M7 23.5 15.8 7l9.1 16.5H7Z" />
          <path d="M12.1 20.5h8.1M16 14.2v6.3" />
        </svg>
      </span>
      <span>ag-focused</span>
    </a>
  )
}

function App() {
  const [screen, setScreen] = useState<Screen>('checking')
  const [settings, setSettings] = useState<Settings | null>(null)
  const [clients, setClients] = useState<Client[]>([])
  const [lastSynchronizedAt, setLastSynchronizedAt] = useState<string | null>(null)
  const [session, setSession] = useState<FocusSession | null>(null)
  const [selectedNames, setSelectedNames] = useState<Set<string>>(readSelectedClientNames)
  const [durationChoice, setDurationChoice] = useState<DurationChoice>('25')
  const [customMinutes, setCustomMinutes] = useState('45')
  const [now, setNow] = useState(0)
  const [busy, setBusy] = useState(false)
  const [clientBusy, setClientBusy] = useState(false)
  const [clientError, setClientError] = useState<string | null>(null)
  const [authError, setAuthError] = useState<string | null>(null)
  const [globalError, setGlobalError] = useState<string | null>(null)

  const loadDashboard = useCallback(async () => {
    const loadedSettings = await settingsApi.get()
    setSettings(loadedSettings)
    setScreen('app')
    setGlobalError(null)

    const [clientResult, statusResult] = await Promise.allSettled([
      clientsApi.list(),
      focusApi.status(),
    ])
    if (clientResult.status === 'fulfilled') {
      setClients(clientResult.value.clients)
      setSelectedNames((previous) =>
        retainKnownClientNames(previous, clientResult.value.clients),
      )
      setLastSynchronizedAt(clientResult.value.lastSynchronizedAt)
      setClientError(null)
    } else {
      setClientError(errorMessage(clientResult.reason))
    }

    if (statusResult.status === 'fulfilled') {
      setSession(statusResult.value.session)
      setNow(Date.now())
    } else {
      setGlobalError(errorMessage(statusResult.reason))
    }
  }, [])

  const initialize = useCallback(async () => {
    try {
      const authStatus = await authApi.status()
      if (authStatus.setupRequired) {
        setScreen('setup')
        return
      }

      try {
        await loadDashboard()
      } catch (error) {
        if (error instanceof ApiError && error.status === 401) {
          setScreen('login')
        } else {
          setScreen('offline')
          setGlobalError(errorMessage(error))
        }
      }
    } catch (error) {
      setScreen('offline')
      setGlobalError(errorMessage(error))
    }
  }, [loadDashboard])

  useEffect(() => {
    void Promise.resolve().then(initialize)
  }, [initialize])

  useEffect(() => {
    const clock = window.setInterval(() => setNow(Date.now()), 1000)
    return () => window.clearInterval(clock)
  }, [])

  useEffect(() => {
    try {
      window.localStorage.setItem(
        selectedClientsStorageKey,
        JSON.stringify([...selectedNames]),
      )
    } catch (error) {
      console.warn('Could not save selected-client preference.', error)
    }
  }, [selectedNames])

  useEffect(() => {
    if (screen !== 'app') return
    const polling = window.setInterval(() => {
      void focusApi.status()
        .then((status) => {
          setSession(status.session)
          setNow(Date.now())
        })
        .catch((error: unknown) => {
          if (error instanceof ApiError && error.status === 401) {
            setScreen('login')
          } else {
            setGlobalError(errorMessage(error))
          }
        })
    }, 5000)
    return () => window.clearInterval(polling)
  }, [screen])

  const selectedClients = useMemo(
    () => clients.filter((client) => selectedNames.has(client.name)),
    [clients, selectedNames],
  )
  const durationMinutes =
    durationChoice === 'custom' ? Number(customMinutes) : Number(durationChoice)
  const validDuration = Number.isInteger(durationMinutes) && durationMinutes > 0
  const serviceCount = selectedClients.reduce(
    (total, client) => total + client.profile.services.length,
    0,
  )
  const domainCount = selectedClients.reduce(
    (total, client) => total + client.profile.customDomains.length,
    0,
  )

  async function authenticate(password: string) {
    setBusy(true)
    setAuthError(null)
    try {
      if (screen === 'setup') await authApi.setup(password)
      await authApi.login(password)
      await loadDashboard()
    } catch (error) {
      setAuthError(errorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  async function refreshClients() {
    setClientBusy(true)
    setClientError(null)
    try {
      const result = await clientsApi.list()
      setClients(result.clients)
      setLastSynchronizedAt(result.lastSynchronizedAt)
      setSelectedNames((previous) => retainKnownClientNames(previous, result.clients))
    } catch (error) {
      setClientError(errorMessage(error))
    } finally {
      setClientBusy(false)
    }
  }

  async function refreshStatus() {
    try {
      const status = await focusApi.status()
      setSession(status.session)
      setGlobalError(null)
    } catch (error) {
      setGlobalError(errorMessage(error))
    }
  }

  async function startSession() {
    setBusy(true)
    setGlobalError(null)
    try {
      const started = await focusApi.start(
        durationMinutes,
        selectedClients.map((client) => ({
          clientName: client.name,
          services: client.profile.services,
          customDomains: client.profile.customDomains,
        })),
      )
      setSession(started.session)
      setNow(Date.now())
    } catch (error) {
      setGlobalError(errorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  async function withSessionAction(action: () => Promise<FocusStatus>) {
    setBusy(true)
    setGlobalError(null)
    try {
      const result = await action()
      setSession(result.session)
      setNow(Date.now())
    } catch (error) {
      setGlobalError(errorMessage(error))
      await refreshStatus()
    } finally {
      setBusy(false)
    }
  }

  async function confirmStop() {
    setBusy(true)
    setGlobalError(null)
    try {
      await focusApi.confirmStop()
      setSession(null)
    } catch (error) {
      setGlobalError(errorMessage(error))
      await refreshStatus()
    } finally {
      setBusy(false)
    }
  }

  async function saveSettings(update: SettingsUpdate) {
    const saved = await settingsApi.save(update)
    setSettings(saved)
    return saved
  }

  async function saveProfile(
    clientName: string,
    profile: { services: string[]; customDomains: string[] },
  ) {
    const saved = await clientsApi.saveProfile(clientName, profile)
    setClients((current) => current.map((client) =>
      client.name === clientName ? { ...client, profile: saved } : client,
    ))
  }

  async function logout() {
    setBusy(true)
    try {
      await authApi.logout()
      setSession(null)
      setSettings(null)
      setClients([])
      setScreen('login')
    } catch (error) {
      setGlobalError(errorMessage(error))
    } finally {
      setBusy(false)
    }
  }

  if (screen === 'checking') {
    return (
      <main className="checking-screen">
        <span className="loader" />
        <p>Łączenie z ag-focused…</p>
      </main>
    )
  }

  if (screen === 'offline') {
    return (
      <main className="checking-screen">
        <Brand />
        <div className="offline-card">
          <span className="eyebrow">BRAK POŁĄCZENIA</span>
          <h1>Nie udało się połączyć z panelem.</h1>
          <p>{globalError}</p>
          <button
            className="button button-primary"
            onClick={() => {
              setScreen('checking')
              setGlobalError(null)
              void initialize()
            }}
            type="button"
          >
            Spróbuj ponownie
          </button>
        </div>
      </main>
    )
  }

  if (screen === 'setup' || screen === 'login') {
    return (
      <AuthScreen
        busy={busy}
        error={authError}
        mode={screen}
        onSubmit={authenticate}
      />
    )
  }

  const remainingMs = session ? Date.parse(session.endsAt) - now : 0
  const totalMs = session
    ? Date.parse(session.endsAt) - Date.parse(session.startedAt)
    : 1
  const progress = session
    ? Math.max(0, Math.min(100, 100 - (remainingMs / Math.max(1, totalMs)) * 100))
    : 0
  const confirmRemainingMs = session?.stopConfirmAvailableAt
    ? Date.parse(session.stopConfirmAvailableAt) - now
    : 0
  const canStart = Boolean(
    settings?.adGuardUrl
    && settings.adGuardPasswordConfigured
    && selectedClients.length > 0
    && validDuration
    && !session
    && !busy,
  )

  return (
    <div className="app-shell">
      <header className="topbar">
        <Brand />
        <div className="topbar-right">
          <span className="connection-indicator">
            <span className="connection-dot" />
            Panel lokalny
          </span>
          <button className="logout-button" disabled={busy} onClick={() => void logout()} type="button">
            <span aria-hidden="true">↗</span>
            Wyloguj
          </button>
        </div>
      </header>

      <main className="dashboard">
        <section className="welcome-row">
          <div>
            <span className="eyebrow">TWOJA PRZESTRZEŃ SKUPIENIA</span>
            <h1>Więcej uwagi.<br className="desktop-break" /> Mniej rozproszeń.</h1>
            <p>Wybierz urządzenia i zacznij sesję na własnych zasadach.</p>
          </div>
          <div className="today-card">
            <span className="today-icon" aria-hidden="true">◷</span>
            <div>
              <span className="today-label">ADGUARD HOME</span>
              <strong>{settings?.adGuardUrl ? 'Konfiguracja zapisana' : 'Wymaga konfiguracji'}</strong>
            </div>
          </div>
        </section>

        {globalError && (
          <div className="notice notice-error global-notice" role="alert">
            <span aria-hidden="true">!</span>
            <p>{globalError}</p>
            <button aria-label="Zamknij komunikat" onClick={() => setGlobalError(null)} type="button">×</button>
          </div>
        )}

        <div className="dashboard-grid">
          <div className="main-column">
            {session ? (
              <section className={`session-panel ${session.status === 'restoring' ? 'is-restoring' : ''}`}>
                <div className="session-panel-top">
                  <div className="session-live">
                    <span className={`session-dot ${session.status === 'restoring' ? 'dot-warning' : ''}`} />
                    {session.status === 'restoring'
                      ? 'Przywracanie blokad'
                      : session.status === 'starting'
                        ? 'Uruchamianie sesji'
                        : 'Sesja w toku'}
                  </div>
                  <span className="session-started">
                    Start {new Intl.DateTimeFormat('pl-PL', { timeStyle: 'short' }).format(new Date(session.startedAt))}
                  </span>
                </div>
                <div className="session-main">
                  <div>
                    <span className="eyebrow">POZOSTAŁO CZASU</span>
                    <div className="timer-value" aria-live="polite">
                      {session.status === 'restoring'
                        ? '— — : — — : — —'
                        : formatClock(remainingMs)}
                    </div>
                    <p className="session-end-time">
                      {remainingMs <= 0 && session.status === 'active'
                        ? 'Czas minął. Serwer kończy sesję.'
                        : `Koniec ${new Intl.DateTimeFormat('pl-PL', { timeStyle: 'short' }).format(new Date(session.endsAt))}`}
                    </p>
                  </div>
                  <div className="timer-orbit" aria-hidden="true">
                    <svg viewBox="0 0 120 120">
                      <circle className="orbit-track" cx="60" cy="60" r="52" />
                      <circle
                        className="orbit-progress"
                        cx="60"
                        cy="60"
                        r="52"
                        style={{ strokeDashoffset: `${327 - (327 * progress) / 100}px` }}
                      />
                    </svg>
                    <span>{Math.max(0, Math.ceil(remainingMs / 60_000))}<small>MIN</small></span>
                  </div>
                </div>
                <div className="progress-track">
                  <span style={{ width: `${progress}%` }} />
                </div>
                <div className="session-devices">
                  <span>W skupieniu</span>
                  {session.clientNames.map((name) => (
                    <span className="device-chip" key={name}>{name}</span>
                  ))}
                </div>
                {session.warning && (
                  <p className="notice notice-warning" role="status">
                    <span aria-hidden="true">!</span>{session.warning}
                  </p>
                )}
                {session.status === 'active' && (
                  session.stopRequestedAt ? (
                    <div className="stop-confirm-box">
                      <div>
                        <strong>{settings?.unlockPromptText}</strong>
                        <p>
                          {confirmRemainingMs > 0
                            ? `Potwierdzenie będzie dostępne za ${formatClock(confirmRemainingMs)}.`
                            : 'Możesz teraz potwierdzić zakończenie sesji.'}
                        </p>
                      </div>
                      <div className="stop-actions">
                        <button
                          className="button button-quiet"
                          disabled={busy}
                          onClick={() => void withSessionAction(focusApi.cancelStop)}
                          type="button"
                        >
                          Wróć do skupienia
                        </button>
                        <button
                          className="button button-danger"
                          disabled={busy || confirmRemainingMs > 0}
                          onClick={() => void confirmStop()}
                          type="button"
                        >
                          Zakończ sesję
                        </button>
                      </div>
                    </div>
                  ) : (
                    <div className="session-footer">
                      <span>Przerwanie wymaga krótkiego potwierdzenia.</span>
                      <button
                        className="button button-quiet"
                        disabled={busy}
                        onClick={() => void withSessionAction(focusApi.requestStop)}
                        type="button"
                      >
                        Poproś o zakończenie
                      </button>
                    </div>
                  )
                )}
              </section>
            ) : (
              <section className="panel start-panel">
                <div className="section-heading start-heading">
                  <div>
                    <span className="eyebrow">NOWA SESJA</span>
                    <h2>Ustaw swój rytm</h2>
                  </div>
                  <span className="sparkle" aria-hidden="true">✳</span>
                </div>
                <div className="duration-picker" role="group" aria-label="Czas sesji">
                  {(['25', '60', '120', 'custom'] as const).map((choice) => (
                    <button
                      aria-pressed={durationChoice === choice}
                      className={`duration-option ${durationChoice === choice ? 'is-active' : ''}`}
                      key={choice}
                      onClick={() => setDurationChoice(choice)}
                      type="button"
                    >
                      {choice === 'custom' ? 'Własny' : `${choice} min`}
                    </button>
                  ))}
                </div>
                {durationChoice === 'custom' && (
                  <label className="custom-duration field">
                    <span>Własny czas (minuty)</span>
                    <input
                      min="1"
                      onChange={(event) => setCustomMinutes(event.target.value)}
                      type="number"
                      value={customMinutes}
                    />
                  </label>
                )}
                <div className="focus-summary">
                  <div className="summary-item">
                    <span className="summary-icon" aria-hidden="true">⌘</span>
                    <div><strong>{selectedClients.length}</strong><small>urządzeń</small></div>
                  </div>
                  <div className="summary-divider" />
                  <div className="summary-item">
                    <span className="summary-icon" aria-hidden="true">◈</span>
                    <div><strong>{serviceCount + domainCount}</strong><small>blokad</small></div>
                  </div>
                  <button
                    className="button button-primary start-button"
                    disabled={!canStart}
                    onClick={() => void startSession()}
                    type="button"
                  >
                    {busy ? 'Uruchamianie…' : 'Rozpocznij skupienie'}
                    {!busy && <span aria-hidden="true">→</span>}
                  </button>
                </div>
                {!settings?.adGuardUrl || !settings.adGuardPasswordConfigured ? (
                  <p className="inline-hint">
                    Skonfiguruj adres, login i hasło AdGuard Home, aby uruchomić sesję.
                  </p>
                ) : selectedClients.length === 0 ? (
                  <p className="inline-hint">Wybierz przynajmniej jedno urządzenie poniżej.</p>
                ) : null}
              </section>
            )}

            <section className="panel devices-panel">
              <div className="section-heading devices-heading">
                <div>
                  <span className="eyebrow">TWOJE URZĄDZENIA</span>
                  <h2>Wybierz, gdzie się skupić</h2>
                </div>
                <button
                  className="icon-button"
                  disabled={clientBusy}
                  onClick={() => void refreshClients()}
                  title="Odśwież listę klientów"
                  type="button"
                >
                  <span aria-hidden="true">{clientBusy ? '…' : '↻'}</span>
                </button>
              </div>
              <p className="sync-label">Ostatnia synchronizacja: {formatDate(lastSynchronizedAt)}</p>
              {clientError && (
                <div className="notice notice-warning" role="status">
                  <span aria-hidden="true">!</span>
                  <p>{clientError}</p>
                  <button onClick={() => void refreshClients()} type="button">Spróbuj ponownie</button>
                </div>
              )}
              {clients.length === 0 && !clientError ? (
                <div className="empty-devices">
                  <span aria-hidden="true">⌁</span>
                  <strong>Brak trwałych klientów</strong>
                  <p>Dodaj urządzenia jako Persistent Clients w AdGuard Home, a potem odśwież listę.</p>
                  <button className="button button-secondary" onClick={() => void refreshClients()} type="button">
                    Odśwież klientów
                  </button>
                </div>
              ) : (
                <div className="client-list">
                  {clients.map((client) => (
                    <ClientCard
                      client={client}
                      key={`${client.name}:${JSON.stringify(client.profile)}`}
                      onSave={saveProfile}
                      onSelect={(name, selected) => setSelectedNames((previous) => {
                        const next = new Set(previous)
                        if (selected) next.add(name)
                        else next.delete(name)
                        return next
                      })}
                      profileDisabled={Boolean(session)}
                      selected={selectedNames.has(client.name)}
                      selectionDisabled={Boolean(session)}
                    />
                  ))}
                </div>
              )}
            </section>
          </div>

          <aside className="side-column">
            {settings ? (
              <SettingsPanel
                disabled={Boolean(session)}
                onSave={saveSettings}
                onTest={() => settingsApi.testAdGuard()}
                settings={settings}
              />
            ) : (
              <section className="panel settings-placeholder">
                <span className="loader" />
                <p>Wczytywanie ustawień…</p>
              </section>
            )}
            <section className="tip-card">
              <span className="tip-mark" aria-hidden="true">✳</span>
              <div>
                <span className="eyebrow">MAŁA PODPOWIEDŹ</span>
                <p>Blokady DNS mogą zacząć działać po wygaśnięciu pamięci podręcznej urządzenia.</p>
              </div>
            </section>
            <div className="privacy-caption">
              <span aria-hidden="true">♧</span>
              Zmiany dotyczą tylko wybranych urządzeń.
            </div>
          </aside>
        </div>
      </main>
      <footer className="app-footer">
        <Brand />
        <span>Spokojna głowa, jeden krok naraz.</span>
      </footer>
    </div>
  )
}

function errorMessage(error: unknown) {
  return error instanceof Error ? error.message : 'Wystąpił nieoczekiwany błąd.'
}

export default App
