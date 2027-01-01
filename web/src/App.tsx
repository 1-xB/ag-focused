import { useCallback, useEffect, useMemo, useState } from 'react'
import {
  ApiError,
  authApi,
  clientsApi,
  focusApi,
  servicesApi,
  settingsApi,
  type BlockedService,
  type Client,
  type ClientProfile,
  type FocusSession,
  type FocusStatus,
  type Settings,
  type SettingsUpdate,
} from './api'
import { AuthScreen } from './components/AuthScreen'
import { ClientCard } from './components/ClientCard'
import { SettingsPanel } from './components/SettingsPanel'
import { errorMessage, getCopy, type Language, type Theme } from './i18n'
import './App.css'

type Screen = 'checking' | 'setup' | 'login' | 'offline' | 'app'
type DurationChoice = '25' | '60' | '120' | 'custom'

const selectedClientsStorageKey = 'ag-focused.selected-clients'
const languageStorageKey = 'ag-focused.language'
const themeStorageKey = 'ag-focused.theme'

function readLanguage(): Language {
  try {
    return window.localStorage.getItem(languageStorageKey) === 'en' ? 'en' : 'pl'
  } catch (error) {
    console.warn('Could not read language preference.', error)
    return 'pl'
  }
}

function readTheme(): Theme {
  try {
    return window.localStorage.getItem(themeStorageKey) === 'dark' ? 'dark' : 'light'
  } catch (error) {
    console.warn('Could not read theme preference.', error)
    return 'light'
  }
}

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

function formatDate(value: string | null, language: Language, fallback: string) {
  if (!value) return fallback
  return new Intl.DateTimeFormat(language === 'pl' ? 'pl-PL' : 'en-US', {
    dateStyle: 'medium',
    timeStyle: 'short',
  }).format(new Date(value))
}

function Brand({ label }: { label: string }) {
  return (
    <a className="brand" href="/" aria-label={label}>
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

function Preferences({
  language,
  theme,
  copy,
  onLanguageChange,
  onThemeChange,
}: {
  language: Language
  theme: Theme
  copy: ReturnType<typeof getCopy>
  onLanguageChange: (language: Language) => void
  onThemeChange: (theme: Theme) => void
}) {
  return (
    <div className="display-preferences">
      <label>
        <span>{copy.language}</span>
        <select
          aria-label={copy.language}
          onChange={(event) => onLanguageChange(event.target.value as Language)}
          value={language}
        >
          <option value="pl">Polski</option>
          <option value="en">English</option>
        </select>
      </label>
      <button
        aria-label={theme === 'light' ? copy.useDarkTheme : copy.useLightTheme}
        className="theme-toggle"
        onClick={() => onThemeChange(theme === 'light' ? 'dark' : 'light')}
        type="button"
      >
        {theme === 'light' ? copy.darkTheme : copy.lightTheme}
      </button>
    </div>
  )
}

function App() {
  const [language, setLanguage] = useState<Language>(readLanguage)
  const [theme, setTheme] = useState<Theme>(readTheme)
  const copy = getCopy(language)
  const [screen, setScreen] = useState<Screen>('checking')
  const [settings, setSettings] = useState<Settings | null>(null)
  const [clients, setClients] = useState<Client[]>([])
  const [catalog, setCatalog] = useState<BlockedService[]>([])
  const [catalogLoading, setCatalogLoading] = useState(false)
  const [catalogError, setCatalogError] = useState<unknown | null>(null)
  const [lastSynchronizedAt, setLastSynchronizedAt] = useState<string | null>(null)
  const [session, setSession] = useState<FocusSession | null>(null)
  const [selectedNames, setSelectedNames] = useState<Set<string>>(readSelectedClientNames)
  const [durationChoice, setDurationChoice] = useState<DurationChoice>('25')
  const [customMinutes, setCustomMinutes] = useState('45')
  const [now, setNow] = useState(0)
  const [busy, setBusy] = useState(false)
  const [clientBusy, setClientBusy] = useState(false)
  const [clientError, setClientError] = useState<unknown | null>(null)
  const [authError, setAuthError] = useState<unknown | null>(null)
  const [globalError, setGlobalError] = useState<unknown | null>(null)

  useEffect(() => {
    document.documentElement.lang = language
    try {
      window.localStorage.setItem(languageStorageKey, language)
    } catch (error) {
      console.warn('Could not save language preference.', error)
    }
  }, [language])

  useEffect(() => {
    document.documentElement.dataset.theme = theme
    try {
      window.localStorage.setItem(themeStorageKey, theme)
    } catch (error) {
      console.warn('Could not save theme preference.', error)
    }
  }, [theme])

  const loadDashboard = useCallback(async () => {
    const loadedSettings = await settingsApi.get()
    setSettings(loadedSettings)
    setScreen('app')
    setGlobalError(null)
    setCatalogLoading(true)

    const [clientResult, statusResult, catalogResult] = await Promise.allSettled([
      clientsApi.list(),
      focusApi.status(),
      servicesApi.list(),
    ])
    if (clientResult.status === 'fulfilled') {
      setClients(clientResult.value.clients)
      setSelectedNames((previous) =>
        retainKnownClientNames(previous, clientResult.value.clients),
      )
      setLastSynchronizedAt(clientResult.value.lastSynchronizedAt)
      setClientError(null)
    } else {
      setClientError(clientResult.reason)
    }

    if (statusResult.status === 'fulfilled') {
      setSession(statusResult.value.session)
      setNow(Date.now())
    } else {
      setGlobalError(statusResult.reason)
    }
    if (catalogResult.status === 'fulfilled') {
      setCatalog(catalogResult.value)
      setCatalogError(null)
    } else {
      setCatalogError(catalogResult.reason)
    }
    setCatalogLoading(false)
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
          setGlobalError(error)
        }
      }
    } catch (error) {
      setScreen('offline')
      setGlobalError(error)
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
            setGlobalError(error)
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
    (total, client) =>
      total + client.profile.services.length + Number(client.profile.youtubeNoFeed),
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
      setAuthError(error)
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
      setClientError(error)
    } finally {
      setClientBusy(false)
    }
  }

  async function refreshServiceCatalog() {
    setCatalogLoading(true)
    setCatalogError(null)
    try {
      setCatalog(await servicesApi.list())
    } catch (error) {
      setCatalogError(error)
    } finally {
      setCatalogLoading(false)
    }
  }

  async function refreshStatus() {
    try {
      const status = await focusApi.status()
      setSession(status.session)
      setGlobalError(null)
    } catch (error) {
      setGlobalError(error)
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
          youtubeNoFeed: client.profile.youtubeNoFeed,
        })),
      )
      setSession(started.session)
      setNow(Date.now())
    } catch (error) {
      setGlobalError(error)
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
      setGlobalError(error)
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
      setGlobalError(error)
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

  async function saveProfile(clientName: string, profile: ClientProfile) {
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
      setGlobalError(error)
    } finally {
      setBusy(false)
    }
  }

  if (screen === 'checking') {
    return (
      <main className="checking-screen">
        <span className="loader" />
        <p>{copy.appLoading}</p>
      </main>
    )
  }

  if (screen === 'offline') {
    return (
      <main className="checking-screen">
        <Brand label={copy.brandHome} />
        <div className="offline-card">
          <span className="eyebrow">{copy.offlineEyebrow}</span>
          <h1>{copy.offlineTitle}</h1>
          <p>{globalError ? errorMessage(globalError, language) : ''}</p>
          <button
            className="button button-primary"
            onClick={() => {
              setScreen('checking')
              setGlobalError(null)
              void initialize()
            }}
            type="button"
          >
            {copy.retry}
          </button>
        </div>
      </main>
    )
  }

  if (screen === 'setup' || screen === 'login') {
    return (
      <AuthScreen
        busy={busy}
        error={authError === null ? null : errorMessage(authError, language)}
        copy={copy}
        language={language}
        mode={screen}
        onLanguageChange={setLanguage}
        onThemeChange={setTheme}
        onSubmit={authenticate}
        theme={theme}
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
        <Brand label={copy.brandHome} />
        <div className="topbar-right">
          <span className="connection-indicator">
            <span className="connection-dot" />
            {copy.localPanel}
          </span>
          <Preferences
            copy={copy}
            language={language}
            onLanguageChange={setLanguage}
            onThemeChange={setTheme}
            theme={theme}
          />
          <button className="logout-button" disabled={busy} onClick={() => void logout()} type="button">
            <span aria-hidden="true">↗</span>
            {copy.logout}
          </button>
        </div>
      </header>

      <main className="dashboard">
        <section className="welcome-row">
          <div>
            <span className="eyebrow">{copy.welcomeEyebrow}</span>
            <h1>{copy.welcomeTitle}<br className="desktop-break" /> {copy.welcomeTitleSecond}</h1>
            <p>{copy.welcomeDescription}</p>
          </div>
          <div className="today-card">
            <span className="today-icon" aria-hidden="true">◷</span>
            <div>
              <span className="today-label">{copy.adGuard}</span>
              <strong>{settings?.adGuardUrl ? copy.settingsSaved : copy.settingsRequired}</strong>
            </div>
          </div>
        </section>

        {globalError !== null && (
          <div className="notice notice-error global-notice" role="alert">
            <span aria-hidden="true">!</span>
            <p>{errorMessage(globalError, language)}</p>
            <button aria-label={copy.closeNotice} onClick={() => setGlobalError(null)} type="button">×</button>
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
                      ? copy.restoring
                      : session.status === 'starting'
                        ? copy.startingSession
                        : copy.sessionActive}
                  </div>
                  <span className="session-started">
                    {copy.startedAt} {new Intl.DateTimeFormat(language === 'pl' ? 'pl-PL' : 'en-US', { timeStyle: 'short' }).format(new Date(session.startedAt))}
                  </span>
                </div>
                <div className="session-main">
                  <div>
                    <span className="eyebrow">{copy.timeRemaining}</span>
                    <div className="timer-value" aria-live="polite">
                      {session.status === 'restoring'
                        ? '— — : — — : — —'
                        : formatClock(remainingMs)}
                    </div>
                    <p className="session-end-time">
                      {remainingMs <= 0 && session.status === 'active'
                        ? copy.timeExpired
                        : `${copy.endsAt} ${new Intl.DateTimeFormat(language === 'pl' ? 'pl-PL' : 'en-US', { timeStyle: 'short' }).format(new Date(session.endsAt))}`}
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
                  <span>{copy.focusedDevices}</span>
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
                            ? copy.confirmationAvailableIn.replace('{time}', formatClock(confirmRemainingMs))
                            : copy.confirmationAvailableNow}
                        </p>
                      </div>
                      <div className="stop-actions">
                        <button
                          className="button button-quiet"
                          disabled={busy}
                          onClick={() => void withSessionAction(focusApi.cancelStop)}
                          type="button"
                        >
                          {copy.returnToFocus}
                        </button>
                        <button
                          className="button button-danger"
                          disabled={busy || confirmRemainingMs > 0}
                          onClick={() => void confirmStop()}
                          type="button"
                        >
                          {copy.endSession}
                        </button>
                      </div>
                    </div>
                  ) : (
                    <div className="session-footer">
                      <span>{copy.stopNotice}</span>
                      <button
                        className="button button-quiet"
                        disabled={busy}
                        onClick={() => void withSessionAction(focusApi.requestStop)}
                        type="button"
                      >
                        {copy.requestStop}
                      </button>
                    </div>
                  )
                )}
              </section>
            ) : (
              <section className="panel start-panel">
                <div className="section-heading start-heading">
                  <div>
                    <span className="eyebrow">{copy.newSession}</span>
                    <h2>{copy.setYourRhythm}</h2>
                  </div>
                  <span className="sparkle" aria-hidden="true">✳</span>
                </div>
                <div className="duration-picker" role="group" aria-label={copy.duration}>
                  {(['25', '60', '120', 'custom'] as const).map((choice) => (
                    <button
                      aria-pressed={durationChoice === choice}
                      className={`duration-option ${durationChoice === choice ? 'is-active' : ''}`}
                      key={choice}
                      onClick={() => setDurationChoice(choice)}
                      type="button"
                    >
                      {choice === 'custom' ? copy.custom : `${choice} min`}
                    </button>
                  ))}
                </div>
                {durationChoice === 'custom' && (
                  <label className="custom-duration field">
                    <span>{copy.customMinutes}</span>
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
                    <div><strong>{selectedClients.length}</strong><small>{copy.devices}</small></div>
                  </div>
                  <div className="summary-divider" />
                  <div className="summary-item">
                    <span className="summary-icon" aria-hidden="true">◈</span>
                    <div><strong>{serviceCount + domainCount}</strong><small>{copy.restrictions}</small></div>
                  </div>
                  <button
                    className="button button-primary start-button"
                    disabled={!canStart}
                    onClick={() => void startSession()}
                    type="button"
                  >
                    {busy ? copy.starting : copy.startFocus}
                    {!busy && <span aria-hidden="true">→</span>}
                  </button>
                </div>
                {!settings?.adGuardUrl || !settings.adGuardPasswordConfigured ? (
                  <p className="inline-hint">
                    {copy.configureAdGuardHint}
                  </p>
                ) : selectedClients.length === 0 ? (
                  <p className="inline-hint">{copy.chooseDeviceHint}</p>
                ) : null}
              </section>
            )}

            <section className="panel devices-panel">
              <div className="section-heading devices-heading">
                <div>
                  <span className="eyebrow">{copy.yourDevices}</span>
                  <h2>{copy.chooseWhere}</h2>
                </div>
                <button
                  className="icon-button"
                  disabled={clientBusy}
                  onClick={() => void refreshClients()}
                  title={copy.refreshClients}
                  type="button"
                >
                  <span aria-hidden="true">{clientBusy ? '…' : '↻'}</span>
                </button>
              </div>
              <p className="sync-label">{copy.lastSync}: {formatDate(lastSynchronizedAt, language, copy.neverSynced)}</p>
              {clientError !== null && (
                <div className="notice notice-warning" role="status">
                  <span aria-hidden="true">!</span>
                  <p>{errorMessage(clientError, language)}</p>
                  <button onClick={() => void refreshClients()} type="button">{copy.retry}</button>
                </div>
              )}
              {clients.length === 0 && !clientError ? (
                <div className="empty-devices">
                  <span aria-hidden="true">⌁</span>
                  <strong>{copy.noPersistentClients}</strong>
                  <p>{copy.addPersistentClients}</p>
                  <button className="button button-secondary" onClick={() => void refreshClients()} type="button">
                    {copy.refreshClients}
                  </button>
                </div>
              ) : (
                <div className="client-list">
                  {clients.map((client) => (
                    <ClientCard
                      client={client}
                      catalog={catalog}
                      catalogError={catalogError}
                      catalogLoading={catalogLoading}
                      copy={copy}
                      key={`${client.name}:${JSON.stringify(client.profile)}`}
                      language={language}
                      onSave={saveProfile}
                      onRefreshCatalog={() => void refreshServiceCatalog()}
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
                copy={copy}
                language={language}
                onSave={saveSettings}
                onTest={() => settingsApi.testAdGuard()}
                settings={settings}
              />
            ) : (
              <section className="panel settings-placeholder">
                <span className="loader" />
                <p>{copy.appLoading}</p>
              </section>
            )}
            <section className="tip-card">
              <span className="tip-mark" aria-hidden="true">✳</span>
              <div>
                <span className="eyebrow">{copy.tipEyebrow}</span>
                <p>{copy.tip}</p>
              </div>
            </section>
            <div className="privacy-caption">
              <span aria-hidden="true">♧</span>
              {copy.privacy}
            </div>
          </aside>
        </div>
      </main>
      <footer className="app-footer">
        <Brand label={copy.brandHome} />
        <span>{copy.footerTagline}</span>
      </footer>
    </div>
  )
}

export default App
