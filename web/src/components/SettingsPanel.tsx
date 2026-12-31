import { useState, type FormEvent } from 'react'
import type { Settings, SettingsUpdate } from '../api'

interface SettingsPanelProps {
  settings: Settings
  disabled: boolean
  onSave: (settings: SettingsUpdate) => Promise<Settings>
  onTest: () => Promise<void>
}

export function SettingsPanel({ settings, disabled, onSave, onTest }: SettingsPanelProps) {
  const [url, setUrl] = useState(settings.adGuardUrl ?? '')
  const [username, setUsername] = useState(settings.adGuardUsername ?? '')
  const [password, setPassword] = useState('')
  const [clearPassword, setClearPassword] = useState(false)
  const [delay, setDelay] = useState(String(settings.unlockDelaySeconds))
  const [prompt, setPrompt] = useState(settings.unlockPromptText)
  const [expanded, setExpanded] = useState(
    !settings.adGuardUrl || !settings.adGuardPasswordConfigured,
  )
  const [busy, setBusy] = useState(false)
  const [feedback, setFeedback] = useState<string | null>(null)
  const [failed, setFailed] = useState(false)
  const isConfigured = Boolean(settings.adGuardUrl && settings.adGuardPasswordConfigured)

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setFeedback(null)
    setFailed(false)
    try {
      const saved = await onSave({
        adGuardUrl: url.trim() || null,
        adGuardUsername: username.trim() || null,
        adGuardPassword: clearPassword ? '' : password || null,
        unlockDelaySeconds: Number(delay),
        unlockPromptText: prompt,
      })
      setPassword('')
      setClearPassword(false)
      setFeedback('Ustawienia zapisane.')
      setExpanded(!saved.adGuardUrl || !saved.adGuardPasswordConfigured)
    } catch (error) {
      setFailed(true)
      setFeedback(error instanceof Error ? error.message : 'Nie udało się zapisać ustawień.')
    } finally {
      setBusy(false)
    }
  }

  async function testConnection() {
    setBusy(true)
    setFeedback(null)
    setFailed(false)
    try {
      await onSave({
        adGuardUrl: url.trim() || null,
        adGuardUsername: username.trim() || null,
        adGuardPassword: clearPassword ? '' : password || null,
        unlockDelaySeconds: Number(delay),
        unlockPromptText: prompt,
      })
      setPassword('')
      setClearPassword(false)
      await onTest()
      setFeedback('Połączenie z AdGuard Home działa.')
      setExpanded(false)
    } catch (error) {
      setFailed(true)
      setFeedback(error instanceof Error ? error.message : 'Test połączenia nie powiódł się.')
    } finally {
      setBusy(false)
    }
  }

  async function testSavedConnection() {
    setBusy(true)
    setFeedback(null)
    setFailed(false)
    try {
      await onTest()
      setFeedback('Połączenie z AdGuard Home działa.')
    } catch (error) {
      setFailed(true)
      setFeedback(error instanceof Error ? error.message : 'Test połączenia nie powiódł się.')
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel settings-panel" aria-labelledby="settings-title">
      <div className="section-heading">
        <div>
          <span className="eyebrow">KONFIGURACJA</span>
          <h2 id="settings-title">AdGuard Home</h2>
        </div>
        <div className="settings-title-actions">
          <span className="settings-lock" title={disabled ? 'Zablokowane podczas sesji' : undefined}>
            {disabled ? 'Zablokowane' : isConfigured ? 'Skonfigurowane' : 'Wymaga konfiguracji'}
          </span>
          {expanded && isConfigured && (
            <button
              className="button button-quiet button-small"
              disabled={busy}
              onClick={() => setExpanded(false)}
              type="button"
            >
              Zwiń
            </button>
          )}
        </div>
      </div>
      {!expanded ? (
        <div className="settings-summary">
          <p>{settings.adGuardUrl}</p>
          {disabled && (
            <p className="inline-hint">Ustawienia można zmieniać po zakończeniu sesji.</p>
          )}
          <div className="settings-summary-actions">
            <button
              className="button button-secondary button-small"
              disabled={busy}
              onClick={() => void testSavedConnection()}
              type="button"
            >
              {busy ? 'Sprawdzanie…' : 'Sprawdź połączenie'}
            </button>
            <button
              className="button button-quiet button-small"
              disabled={disabled || busy}
              onClick={() => setExpanded(true)}
              type="button"
            >
              Edytuj
            </button>
          </div>
        </div>
      ) : (
        <>
          {disabled && (
            <p className="inline-hint">Ustawienia można zmieniać po zakończeniu sesji.</p>
          )}
          <form className="settings-form" onSubmit={save}>
            <fieldset disabled={disabled || busy}>
              <label className="field">
                <span>Adres serwera</span>
                <input
                  autoComplete="url"
                  placeholder="http://adguard.local:3000"
                  onChange={(event) => setUrl(event.target.value)}
                  type="url"
                  value={url}
                />
              </label>
              <div className="field-row">
                <label className="field">
                  <span>Login</span>
                  <input
                    autoComplete="username"
                    onChange={(event) => setUsername(event.target.value)}
                    value={username}
                  />
                </label>
                <label className="field">
                  <span>Hasło AdGuard</span>
                  <input
                    autoComplete="new-password"
                    onChange={(event) => {
                      setPassword(event.target.value)
                      if (event.target.value) setClearPassword(false)
                    }}
                    placeholder={settings.adGuardPasswordConfigured ? 'Zapisane hasło' : 'Wpisz hasło'}
                    type="password"
                    value={password}
                  />
                </label>
              </div>
              {settings.adGuardPasswordConfigured && (
                <label className="checkline clear-password">
                  <input
                    checked={clearPassword}
                    onChange={(event) => setClearPassword(event.target.checked)}
                    type="checkbox"
                  />
                  <span>Usuń zapisane hasło</span>
                </label>
              )}
              <div className="field-row">
                <label className="field">
                  <span>Opóźnienie przerwania (sekundy)</span>
                  <input
                    min="0"
                    onChange={(event) => setDelay(event.target.value)}
                    required
                    type="number"
                    value={delay}
                  />
                </label>
                <label className="field">
                  <span>Pytanie przed przerwaniem</span>
                  <input
                    maxLength={200}
                    onChange={(event) => setPrompt(event.target.value)}
                    required
                    value={prompt}
                  />
                </label>
              </div>
              <div className="settings-actions">
                <button className="button button-secondary" onClick={testConnection} type="button">
                  <span className="button-symbol" aria-hidden="true">↗</span>
                  Zapisz i testuj
                </button>
                <button className="button button-primary" type="submit">Zapisz ustawienia</button>
              </div>
            </fieldset>
          </form>
          <p className="security-note">
            Hasło jest szyfrowane po stronie serwera i nie wraca do przeglądarki.
          </p>
        </>
      )}
      {feedback && (
        <p className={`inline-feedback ${failed ? 'is-error' : ''}`} role="status">
          <span aria-hidden="true">{failed ? '!' : '✓'}</span>
          {feedback}
        </p>
      )}
    </section>
  )
}
