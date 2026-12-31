import { useState } from 'react'
import type { Client, ClientProfile } from '../api'

interface ClientCardProps {
  client: Client
  selected: boolean
  selectionDisabled: boolean
  profileDisabled: boolean
  onSelect: (name: string, selected: boolean) => void
  onSave: (name: string, profile: ClientProfile) => Promise<void>
}

function linesToList(value: string) {
  return value
    .split(/\r?\n/)
    .map((item) => item.trim())
    .filter(Boolean)
}

export function ClientCard({
  client,
  selected,
  selectionDisabled,
  profileDisabled,
  onSelect,
  onSave,
}: ClientCardProps) {
  const [services, setServices] = useState(client.profile.services.join('\n'))
  const [domains, setDomains] = useState(client.profile.customDomains.join('\n'))
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)
  const [error, setError] = useState<string | null>(null)

  async function saveProfile() {
    setSaving(true)
    setSaved(false)
    setError(null)
    try {
      await onSave(client.name, {
        services: linesToList(services),
        customDomains: linesToList(domains),
      })
      setSaved(true)
    } catch (saveError) {
      setError(saveError instanceof Error ? saveError.message : 'Nie udało się zapisać profilu.')
    } finally {
      setSaving(false)
    }
  }

  return (
    <article className={`client-card ${selected ? 'is-selected' : ''}`}>
      <div className="client-card-head">
        <label className="client-select">
          <input
            checked={selected}
            disabled={selectionDisabled}
            onChange={(event) => onSelect(client.name, event.target.checked)}
            type="checkbox"
          />
          <span className="client-checkmark" aria-hidden="true">✓</span>
          <span className="client-title">
            <strong>{client.name}</strong>
            <small>{client.identifiers.join(' · ') || 'Brak identyfikatorów'}</small>
          </span>
        </label>
        <span className="device-glyph" aria-hidden="true">
          <svg viewBox="0 0 24 24" fill="none">
            <rect x="4" y="3" width="16" height="13" rx="2.5" />
            <path d="M2.5 20h19M9 16v4m6-4v4" />
          </svg>
        </span>
      </div>
      <div className="client-meta">
        <span>{client.profile.services.length} usług</span>
        <span className="meta-dot" aria-hidden="true" />
        <span>{client.profile.customDomains.length} domen</span>
      </div>
      <details className="profile-details">
        <summary>Edytuj profil <span aria-hidden="true">⌄</span></summary>
        <div className="profile-form">
          <label className="field">
            <span>Usługi do zablokowania</span>
            <textarea
              disabled={profileDisabled || saving}
              onChange={(event) => setServices(event.target.value)}
              placeholder={'youtube\ninstagram'}
              rows={3}
              value={services}
            />
            <small>Jeden identyfikator AdGuard Home w wierszu.</small>
          </label>
          <label className="field">
            <span>Własne domeny</span>
            <textarea
              disabled={profileDisabled || saving}
              onChange={(event) => setDomains(event.target.value)}
              placeholder={'reddit.com\nwykop.pl'}
              rows={3}
              value={domains}
            />
            <small>Podaj domeny bez protokołu, po jednej w wierszu.</small>
          </label>
          <div className="profile-save-row">
            {error && <span className="field-error" role="alert">{error}</span>}
            {saved && <span className="save-success">Zapisano ✓</span>}
            <button
              className="button button-secondary button-small"
              disabled={profileDisabled || saving}
              onClick={() => void saveProfile()}
              type="button"
            >
              {saving ? 'Zapisywanie…' : 'Zapisz profil'}
            </button>
          </div>
        </div>
      </details>
    </article>
  )
}
