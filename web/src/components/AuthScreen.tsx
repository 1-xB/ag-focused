import { useState, type FormEvent } from 'react'

interface AuthScreenProps {
  mode: 'setup' | 'login'
  busy: boolean
  error: string | null
  onSubmit: (password: string) => Promise<void>
}

export function AuthScreen({ mode, busy, error, onSubmit }: AuthScreenProps) {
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
          <span className="eyebrow">{isSetup ? 'PIERWSZE URUCHOMIENIE' : 'WITAJ PONOWNIE'}</span>
          <h1>{isSetup ? 'Zacznij od skupienia.' : 'Zaloguj się'}</h1>
          <p>
            {isSetup
              ? 'Ustaw hasło administratora, aby zabezpieczyć panel.'
              : 'Zaloguj się, aby zarządzać swoimi sesjami.'}
          </p>
        </div>

        <form className="stack-form" onSubmit={handleSubmit}>
          <label className="field">
            <span>Hasło administratora</span>
            <input
              autoComplete={isSetup ? 'new-password' : 'current-password'}
              minLength={isSetup ? 12 : undefined}
              maxLength={256}
              onChange={(event) => setPassword(event.target.value)}
              required
              type="password"
              value={password}
            />
            {isSetup && <small>Użyj co najmniej 12 znaków.</small>}
          </label>
          {isSetup && (
            <label className="field">
              <span>Powtórz hasło</span>
              <input
                autoComplete="new-password"
                maxLength={256}
                onChange={(event) => setConfirmation(event.target.value)}
                required
                type="password"
                value={confirmation}
              />
              {confirmation.length > 0 && password !== confirmation && (
                <small className="field-error">Hasła nie są takie same.</small>
              )}
            </label>
          )}
          {error && <p className="notice notice-error" role="alert">{error}</p>}
          <button
            className="button button-primary button-wide"
            disabled={busy || (isSetup && password !== confirmation)}
            type="submit"
          >
            {busy ? 'Chwilę…' : isSetup ? 'Ustaw hasło' : 'Zaloguj się'}
            {!busy && <span aria-hidden="true">→</span>}
          </button>
        </form>
        <p className="auth-footnote">
          Dostęp do panelu jest lokalny dla Twojej sieci. Poza domem używaj VPN lub HTTPS.
        </p>
      </div>
    </main>
  )
}
