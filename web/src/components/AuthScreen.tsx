import { useState, type FormEvent } from 'react'
import type { Copy, Language, Theme } from '../i18n'

interface AuthScreenProps {
  mode: 'setup' | 'login'
  busy: boolean
  error: string | null
  copy: Copy
  language: Language
  theme: Theme
  onLanguageChange: (language: Language) => void
  onThemeChange: (theme: Theme) => void
  onSubmit: (password: string) => Promise<void>
}

export function AuthScreen({
  mode,
  busy,
  error,
  copy,
  language,
  theme,
  onLanguageChange,
  onThemeChange,
  onSubmit,
}: AuthScreenProps) {
  const [password, setPassword] = useState('')
  const [confirmation, setConfirmation] = useState('')
  const isSetup = mode === 'setup'

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault()
    if (isSetup && password !== confirmation) return
    await onSubmit(password)
  }

  return (
    <main className="auth-page">
      <div className="auth-preferences">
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
      <div className="auth-card">
        <a className="brand brand-auth" href="/" aria-label="ag-focused">
          <span className="brand-mark" aria-hidden="true">
            <svg viewBox="0 0 32 32" fill="none">
              <path d="M7 23.5 15.8 7l9.1 16.5H7Z" />
              <path d="M12.1 20.5h8.1M16 14.2v6.3" />
            </svg>
          </span>
          <span>ag-focused</span>
        </a>
        <div className="auth-heading">
          <span className="eyebrow">{isSetup ? copy.firstLaunch : copy.welcomeBack}</span>
          <h1>{isSetup ? copy.setupTitle : copy.loginTitle}</h1>
          <p>
            {isSetup
              ? copy.setupDescription
              : copy.loginDescription}
          </p>
        </div>

        <form className="stack-form" onSubmit={handleSubmit}>
          <label className="field">
            <span>{copy.adminPassword}</span>
            <input
              autoComplete={isSetup ? 'new-password' : 'current-password'}
              minLength={isSetup ? 12 : undefined}
              maxLength={256}
              onChange={(event) => setPassword(event.target.value)}
              required
              type="password"
              value={password}
            />
            {isSetup && <small>{copy.passwordHint}</small>}
          </label>
          {isSetup && (
            <label className="field">
              <span>{copy.confirmPassword}</span>
              <input
                autoComplete="new-password"
                maxLength={256}
                onChange={(event) => setConfirmation(event.target.value)}
                required
                type="password"
                value={confirmation}
              />
              {confirmation.length > 0 && password !== confirmation && (
                <small className="field-error">{copy.passwordsMismatch}</small>
              )}
            </label>
          )}
          {error && <p className="notice notice-error" role="alert">{error}</p>}
          <button
            className="button button-primary button-wide"
            disabled={busy || (isSetup && password !== confirmation)}
            type="submit"
          >
            {busy ? copy.working : isSetup ? copy.setPassword : copy.login}
            {!busy && <span aria-hidden="true">→</span>}
          </button>
        </form>
        <p className="auth-footnote">
          {copy.authFootnote}
        </p>
      </div>
    </main>
  )
}
