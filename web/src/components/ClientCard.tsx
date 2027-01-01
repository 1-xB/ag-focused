import { useState } from 'react'
import type { BlockedService, Client, ClientProfile } from '../api'
import { errorMessage, type Copy, type Language } from '../i18n'

interface ClientCardProps {
  client: Client
  selected: boolean
  selectionDisabled: boolean
  profileDisabled: boolean
  catalog: BlockedService[]
  catalogLoading: boolean
  catalogError: unknown | null
  onRefreshCatalog: () => void
  language: Language
  copy: Copy
  onSelect: (name: string, selected: boolean) => void
  onSave: (name: string, profile: ClientProfile) => Promise<void>
}

const favoriteAliases = [
  ['youtube'],
  ['x', 'twitter', 'xformerlytwitter'],
  ['instagram'],
  ['tiktok'],
  ['reddit'],
  ['discord'],
  ['facebook'],
  ['whatsapp'],
  ['telegram', 'telegramweb'],
  ['twitch'],
  ['netflix'],
  ['spotify'],
  ['chatgpt'],
  ['linkedin'],
  ['snapchat'],
  ['steam'],
]

function normalizeService(value: string) {
  return value.toLocaleLowerCase().replace(/[^a-z0-9]/g, '')
}

function isFavorite(service: BlockedService) {
  return favoriteRank(service) !== -1
}

function favoriteRank(service: BlockedService) {
  const identifiers = [normalizeService(service.id), normalizeService(service.name)]
  return favoriteAliases.findIndex((aliases) =>
    aliases.some((alias) =>
      identifiers.some((identifier) =>
        identifier === alias || (alias.length > 1 && identifier.startsWith(alias)),
      ),
    ),
  )
}

function favoriteName(service: BlockedService, copy: Copy) {
  return favoriteRank(service) === 1 ? copy.favoriteX : service.name
}

function formatCount(count: number, language: Language, kind: 'service' | 'domain') {
  if (language === 'en') {
    return `${count} ${kind === 'service'
      ? count === 1 ? 'service' : 'services'
      : count === 1 ? 'domain' : 'domains'}`
  }

  const form = new Intl.PluralRules('pl').select(count)
  const label = kind === 'domain'
    ? form === 'one' ? 'domena' : form === 'few' ? 'domeny' : 'domen'
    : form === 'one' ? 'usługa' : form === 'few' ? 'usługi' : 'usług'
  return `${count} ${label}`
}

export function ClientCard({
  client,
  selected,
  selectionDisabled,
  profileDisabled,
  catalog,
  catalogLoading,
  catalogError,
  onRefreshCatalog,
  language,
  copy,
  onSelect,
  onSave,
}: ClientCardProps) {
  const [services, setServices] = useState(client.profile.services)
  const [domains, setDomains] = useState(client.profile.customDomains.join('\n'))
  const [youtubeNoFeed, setYoutubeNoFeed] = useState(client.profile.youtubeNoFeed)
  const [search, setSearch] = useState('')
  const [saving, setSaving] = useState(false)
  const [saved, setSaved] = useState(false)
  const [error, setError] = useState<unknown | null>(null)

  const otherServicesQuery = search.trim().toLocaleLowerCase()
  const favorites = catalog.filter(isFavorite).sort(
    (first, second) => favoriteRank(first) - favoriteRank(second),
  )
  const favoriteIds = new Set(favorites.map((service) => service.id))
  const allOtherServices = catalog.filter((service) => !favoriteIds.has(service.id))
  const otherServices = otherServicesQuery
    ? allOtherServices.filter((service) =>
      service.id.toLocaleLowerCase().includes(otherServicesQuery)
      || service.name.toLocaleLowerCase().includes(otherServicesQuery),
    )
    : allOtherServices
  const youtubeService = catalog.find((service) =>
    service.id.toLocaleLowerCase() === 'youtube',
  )
  const knownIds = new Set(catalog.map((service) => service.id))
  const unavailableServices = services.filter((service) => !knownIds.has(service))
  const youtubeIsFullyBlocked = services.some(
    (service) => service.toLocaleLowerCase() === 'youtube',
  )

  function toggleService(serviceId: string, checked: boolean) {
    setServices((previous) => checked
      ? [...previous.filter((service) => service !== serviceId), serviceId]
      : previous.filter((service) => service !== serviceId))
    if (serviceId.toLocaleLowerCase() === 'youtube' && checked) {
      setYoutubeNoFeed(false)
    }
    setSaved(false)
  }

  function toggleYoutubeNoFeed(checked: boolean) {
    setYoutubeNoFeed(checked)
    if (checked) {
      setServices((previous) =>
        previous.filter((service) => service.toLocaleLowerCase() !== 'youtube'),
      )
    }
    setSaved(false)
  }

  async function saveProfile() {
    setSaving(true)
    setSaved(false)
    setError(null)
    try {
      await onSave(client.name, {
        services,
        customDomains: domains
          .split(/\r?\n/)
          .map((item) => item.trim())
          .filter(Boolean),
        youtubeNoFeed,
      })
      setSaved(true)
    } catch (saveError) {
      setError(saveError)
    } finally {
      setSaving(false)
    }
  }

  function renderService(service: BlockedService, favorite = false) {
    const checked = services.includes(service.id)
    const isYoutube = service.id.toLocaleLowerCase() === 'youtube'
    return (
      <div className={`service-option ${favorite ? 'is-favorite' : ''} ${checked ? 'is-checked' : ''}`} key={service.id}>
        <label className="service-option-main">
          <input
            checked={checked}
            disabled={profileDisabled || saving || (isYoutube && youtubeNoFeed)}
            onChange={(event) => toggleService(service.id, event.target.checked)}
            type="checkbox"
          />
          <span className="service-checkbox" aria-hidden="true">✓</span>
          <span className="service-option-copy">
            <strong>{favorite ? favoriteName(service, copy) : service.name}</strong>
            <small>{service.id}</small>
          </span>
        </label>
        {isYoutube && (
          <label className="youtube-no-feed-option">
            <input
              checked={youtubeNoFeed}
              disabled={profileDisabled || saving}
              onChange={(event) => toggleYoutubeNoFeed(event.target.checked)}
              type="checkbox"
            />
            <span>{copy.youtubeNoFeed}</span>
          </label>
        )}
      </div>
    )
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
            <small>{client.identifiers.join(' · ') || copy.noPersistentClients}</small>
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
        <span>{formatCount(client.profile.services.length, language, 'service')}</span>
        <span className="meta-dot" aria-hidden="true" />
        <span>{formatCount(client.profile.customDomains.length, language, 'domain')}</span>
      </div>
      <p className="youtube-profile-summary">
        {client.profile.youtubeNoFeed
          ? copy.youtubeFeedOnly
          : youtubeIsFullyBlocked
            ? copy.youtubeFullBlock
            : copy.youtubeUnrestricted}
      </p>
      <details className="profile-details">
        <summary>{copy.editProfile} <span aria-hidden="true">⌄</span></summary>
        <div className="profile-form">
          <div className="service-picker">
            {unavailableServices.length > 0 && (
              <div className="unavailable-services">
                <span>{copy.unavailableService}</span>
                {unavailableServices.map((service) => (
                  <button
                    disabled={profileDisabled || saving}
                    key={service}
                    onClick={() => toggleService(service, false)}
                    type="button"
                  >
                    {service} ×
                  </button>
                ))}
              </div>
            )}
            {catalog.length === 0 ? (
              <div className="notice notice-warning service-catalog-error" role="status">
                <p>
                  {catalogLoading
                    ? copy.checkingConnection
                    : catalogError
                      ? errorMessage(catalogError, language)
                      : copy.serviceCatalogUnavailable}
                </p>
                <button disabled={catalogLoading} onClick={onRefreshCatalog} type="button">
                  {catalogLoading ? copy.checkingConnection : copy.retryCatalog}
                </button>
              </div>
            ) : (
              <>
                {catalogError && (
                  <div className="notice notice-warning service-catalog-error" role="status">
                    <p>{errorMessage(catalogError, language)}</p>
                    <button disabled={catalogLoading} onClick={onRefreshCatalog} type="button">
                      {catalogLoading ? copy.checkingConnection : copy.retryCatalog}
                    </button>
                  </div>
                )}
                {youtubeNoFeed && youtubeService && (
                  <p className="youtube-no-feed-help">{copy.youtubeNoFeedDescription}</p>
                )}
                <h3 className="service-picker-heading">{copy.blockedServices}</h3>
                {favorites.length > 0 && (
                  <section className="service-section">
                    <h3>{copy.favorites}</h3>
                    <div className="service-options">
                      {favorites.map((service) => renderService(service, true))}
                    </div>
                  </section>
                )}
                <details className="other-services-details">
                  <summary>
                    {copy.others} ({allOtherServices.length}) <span aria-hidden="true">⌄</span>
                  </summary>
                  <label className="field">
                    <span>{copy.searchOtherServices}</span>
                    <input
                      aria-label={copy.searchOtherServices}
                      disabled={profileDisabled || saving || catalogLoading}
                      onChange={(event) => setSearch(event.target.value)}
                      placeholder={catalogLoading ? copy.checkingConnection : copy.searchOtherServices}
                      type="search"
                      value={search}
                    />
                  </label>
                  {otherServices.length > 0 ? (
                    <div className="service-options">
                      {otherServices.map((service) => renderService(service))}
                    </div>
                  ) : (
                    <p className="service-empty">
                      {otherServicesQuery ? copy.noServices : copy.noOtherServices}
                    </p>
                  )}
                </details>
              </>
            )}
          </div>
          <label className="field">
            <span>{copy.customDomains}</span>
            <textarea
              disabled={profileDisabled || saving}
              onChange={(event) => {
                setDomains(event.target.value)
                setSaved(false)
              }}
              placeholder={copy.domainsPlaceholder}
              rows={3}
              value={domains}
            />
            <small>{copy.domainsHint}</small>
          </label>
          <div className="profile-save-row">
            {error !== null && <span className="field-error" role="alert">{errorMessage(error, language)}</span>}
            {saved && <span className="save-success">{copy.saved}</span>}
            <button
              className="button button-secondary button-small"
              disabled={profileDisabled || saving}
              onClick={() => void saveProfile()}
              type="button"
            >
              {saving ? copy.saving : copy.saveProfile}
            </button>
          </div>
        </div>
      </details>
    </article>
  )
}
