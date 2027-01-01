import { useState, type FormEvent } from 'react'
import type { Settings, SettingsUpdate } from '../api'
import { errorMessage, type Copy, type Language } from '../i18n'

interface SettingsPanelProps {
  settings: Settings
  disabled: boolean
  copy: Copy
  language: Language
  onSave: (settings: SettingsUpdate) => Promise<Settings>
  onTest: () => Promise<void>
}

export function SettingsPanel({
  settings,
  disabled,
  copy,
  language,
  onSave,
  onTest,
}: SettingsPanelProps) {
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
  const [feedbackError, setFeedbackError] = useState<unknown | null>(null)
  const [failed, setFailed] = useState(false)
  const isConfigured = Boolean(settings.adGuardUrl && settings.adGuardPasswordConfigured)

  async function save(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    setBusy(true)
    setFeedback(null)
    setFeedbackError(null)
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
      setFeedback(copy.settingsSavedFeedback)
      setExpanded(!saved.adGuardUrl || !saved.adGuardPasswordConfigured)
    } catch (error) {
      setFailed(true)
      setFeedbackError(error)
    } finally {
      setBusy(false)
    }
  }

  async function testConnection() {
    setBusy(true)
    setFeedback(null)
    setFeedbackError(null)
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
      setFeedback(copy.connectionWorks)
      setExpanded(false)
    } catch (error) {
      setFailed(true)
      setFeedbackError(error)
    } finally {
      setBusy(false)
    }
  }

  async function testSavedConnection() {
    setBusy(true)
    setFeedback(null)
    setFeedbackError(null)
    setFailed(false)
    try {
      await onTest()
      setFeedback(copy.connectionWorks)
    } catch (error) {
      setFailed(true)
      setFeedbackError(error)
    } finally {
      setBusy(false)
    }
  }

  return (
    <section className="panel settings-panel" aria-labelledby="settings-title">
      <div className="section-heading">
        <div>
          <span className="eyebrow">{copy.settingsEyebrow}</span>
          <h2 id="settings-title">AdGuard Home</h2>
        </div>
        <div className="settings-title-actions">
          <span className="settings-lock" title={disabled ? copy.settingsLockedHint : undefined}>
            {disabled ? copy.settingsLocked : isConfigured ? copy.configured : copy.settingsRequired}
          </span>
          {expanded && isConfigured && (
            <button
              className="button button-quiet button-small"
              disabled={busy}
              onClick={() => setExpanded(false)}
              type="button"
            >
              {copy.collapse}
            </button>
          )}
        </div>
      </div>
      {!expanded ? (
        <div className="settings-summary">
          <p>{settings.adGuardUrl}</p>
          {disabled && (
            <p className="inline-hint">{copy.settingsLockedHint}</p>
          )}
          <div className="settings-summary-actions">
            <button
              className="button button-secondary button-small"
              disabled={busy}
              onClick={() => void testSavedConnection()}
              type="button"
            >
              {busy ? copy.checkingConnection : copy.checkConnection}
            </button>
            <button
              className="button button-quiet button-small"
              disabled={disabled || busy}
              onClick={() => setExpanded(true)}
              type="button"
            >
              {copy.edit}
            </button>
          </div>
        </div>
      ) : (
        <>
          {disabled && (
            <p className="inline-hint">{copy.settingsLockedHint}</p>
          )}
          <form className="settings-form" onSubmit={save}>
            <fieldset disabled={disabled || busy}>
              <label className="field">
                <span>{copy.serverAddress}</span>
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
                  <span>{copy.username}</span>
                  <input
                    autoComplete="username"
                    onChange={(event) => setUsername(event.target.value)}
                    value={username}
                  />
                </label>
                <label className="field">
                  <span>{copy.adGuardPassword}</span>
                  <input
                    autoComplete="new-password"
                    onChange={(event) => {
                      setPassword(event.target.value)
                      if (event.target.value) setClearPassword(false)
                    }}
                    placeholder={settings.adGuardPasswordConfigured ? copy.savedPassword : copy.enterPassword}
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
                  <span>{copy.clearPassword}</span>
                </label>
              )}
              <div className="field-row">
                <label className="field">
                  <span>{copy.stopDelay}</span>
                  <input
                    min="0"
                    onChange={(event) => setDelay(event.target.value)}
                    required
                    type="number"
                    value={delay}
                  />
                </label>
                <label className="field">
                  <span>{copy.stopPrompt}</span>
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
                  {copy.saveAndTest}
                </button>
                <button className="button button-primary" type="submit">{copy.saveSettings}</button>
              </div>
            </fieldset>
          </form>
          <p className="security-note">
            {copy.encryptedPasswordNote}
          </p>
        </>
      )}
      {(feedback || feedbackError !== null) && (
        <p className={`inline-feedback ${failed ? 'is-error' : ''}`} role="status">
          <span aria-hidden="true">{failed ? '!' : '✓'}</span>
          {feedbackError !== null ? errorMessage(feedbackError, language) : feedback}
        </p>
      )}
    </section>
  )
}
