import './options.css'
import { extensionApi } from './shared/browser-api'
import type { ExtensionPairing, ExtensionStatusResponse } from './shared/contracts'

const pairingStorageKey = 'ag-focused-pairing'
function requireElement<T extends Element>(selector: string) {
  const element = document.querySelector<T>(selector)
  if (!element) {
    throw new Error(`The extension options page is missing ${selector}.`)
  }
  return element
}

const form = requireElement<HTMLFormElement>('#pairing-form')
const serverUrlInput = requireElement<HTMLInputElement>('#server-url')
const clientNameInput = requireElement<HTMLInputElement>('#client-name')
const tokenInput = requireElement<HTMLInputElement>('#extension-token')
const pairButton = requireElement<HTMLButtonElement>('#pair-button')
const removeButton = requireElement<HTMLButtonElement>('#remove-button')
const feedback = requireElement<HTMLParagraphElement>('#feedback')

function isPairing(value: unknown): value is ExtensionPairing {
  if (typeof value !== 'object' || value === null) return false
  const pairing = value as Record<string, unknown>
  return typeof pairing.serverUrl === 'string'
    && typeof pairing.clientName === 'string'
    && typeof pairing.token === 'string'
}

function isStatusResponse(value: unknown): value is ExtensionStatusResponse {
  if (typeof value !== 'object' || value === null) return false
  const status = value as Record<string, unknown>
  return typeof status.active === 'boolean'
    && (status.endsAt === null || typeof status.endsAt === 'string')
    && typeof status.youtubeNoFeed === 'boolean'
}

function parseServerUrl(value: string) {
  let url: URL
  try {
    url = new URL(value.trim())
  } catch {
    throw new Error('Wpisz poprawny adres serwera, np. http://192.168.0.123:8080.')
  }

  if (
    (url.protocol !== 'http:' && url.protocol !== 'https:')
    || url.username
    || url.password
    || url.search
    || url.hash
  ) {
    throw new Error('Adres serwera musi używać HTTP lub HTTPS i nie może zawierać danych logowania.')
  }

  return {
    baseUrl: url.toString().replace(/\/+$/, ''),
    originPermission: `${url.protocol}//${url.hostname}/*`,
  }
}

function getOriginPermission(serverUrl: string) {
  try {
    return parseServerUrl(serverUrl).originPermission
  } catch {
    return null
  }
}

async function checkPairing(serverUrl: string, token: string) {
  const response = await fetch(`${serverUrl}/api/extension/status`, {
    headers: {
      Authorization: `Bearer ${token}`,
    },
    cache: 'no-store',
    credentials: 'omit',
    redirect: 'error',
    signal: AbortSignal.timeout(10_000),
  })

  if (response.status === 401) {
    throw new Error('Token jest nieprawidłowy lub został unieważniony.')
  }
  if (!response.ok) {
    throw new Error(`Serwer zwrócił HTTP ${response.status} podczas sprawdzania tokenu.`)
  }

  const status: unknown = await response.json()
  if (!isStatusResponse(status)) {
    throw new Error('Serwer zwrócił nieprawidłowy format statusu rozszerzenia.')
  }
}

function showFeedback(message: string, isError = false) {
  feedback.textContent = message
  feedback.classList.toggle('is-error', isError)
}

async function loadSavedPairing() {
  const saved = await extensionApi.getStoredValue(pairingStorageKey)
  if (!isPairing(saved)) return

  serverUrlInput.value = parseServerUrl(saved.serverUrl).baseUrl
  clientNameInput.value = saved.clientName
  tokenInput.value = saved.token
  showFeedback('Rozszerzenie ma zapisane parowanie.')
}

form.addEventListener('submit', (event) => {
  event.preventDefault()
  void savePairing()
})

async function savePairing() {
  const clientName = clientNameInput.value.trim()
  const token = tokenInput.value.trim()
  if (!clientName || !token) {
    showFeedback('Podaj nazwę klienta i token.', true)
    return
  }

  let server: ReturnType<typeof parseServerUrl>
  try {
    server = parseServerUrl(serverUrlInput.value)
  } catch (error) {
    showFeedback(error instanceof Error ? error.message : 'Adres serwera jest nieprawidłowy.', true)
    return
  }

  pairButton.disabled = true
  removeButton.disabled = true
  showFeedback('Proszę czekać — sprawdzam token.')

  let previousPairing: ExtensionPairing | null = null
  let previousOriginPermission: string | null = null
  let permissionAdded = false
  let pairingSaved = false

  try {
    const previousPromise = extensionApi.getStoredValue(pairingStorageKey)
    const hadPermissionPromise = extensionApi.hasOriginPermission(server.originPermission)
    const requestPermissionPromise = extensionApi.requestOriginPermission(server.originPermission)
    const [previousResult, permissionResult, grantResult] = await Promise.allSettled([
      previousPromise,
      hadPermissionPromise,
      requestPermissionPromise,
    ])
    if (permissionResult.status === 'fulfilled' && grantResult.status === 'fulfilled') {
      permissionAdded = grantResult.value && !permissionResult.value
    }
    if (previousResult.status === 'rejected') throw previousResult.reason
    if (permissionResult.status === 'rejected') throw permissionResult.reason
    if (grantResult.status === 'rejected') throw grantResult.reason

    previousPairing = isPairing(previousResult.value) ? previousResult.value : null
    previousOriginPermission = previousPairing
      ? getOriginPermission(previousPairing.serverUrl)
      : null
    if (!grantResult.value) {
      showFeedback('Nie przyznano dostępu do serwera. Parowanie nie zostało zapisane.', true)
      return
    }

    await checkPairing(server.baseUrl, token)
    const pairing: ExtensionPairing = {
      serverUrl: server.baseUrl,
      clientName,
      token,
    }
    await extensionApi.setStoredValues({ [pairingStorageKey]: pairing })
    pairingSaved = true

    if (previousOriginPermission && previousOriginPermission !== server.originPermission) {
      await extensionApi.removeOriginPermission(previousOriginPermission)
    }
    showFeedback('Token potwierdzony. Parowanie zostało zapisane.')
  } catch (error) {
    if (pairingSaved) {
      showFeedback('Parowanie zapisano, ale nie udało się usunąć dostępu do poprzedniego serwera.', true)
      return
    }

    if (permissionAdded && previousOriginPermission !== server.originPermission) {
      try {
        await extensionApi.removeOriginPermission(server.originPermission)
      } catch (cleanupError) {
        const detail = cleanupError instanceof Error
          ? cleanupError.message
          : 'Nie udało się usunąć dodatkowego dostępu do serwera.'
        showFeedback(`${error instanceof Error ? error.message : 'Nie udało się sparować rozszerzenia.'} ${detail}`, true)
        return
      }
    }
    showFeedback(
      error instanceof Error ? error.message : 'Nie udało się sprawdzić tokenu.',
      true,
    )
  } finally {
    pairButton.disabled = false
    removeButton.disabled = false
  }
}

removeButton.addEventListener('click', () => {
  void removePairing()
})

async function removePairing() {
  removeButton.disabled = true
  pairButton.disabled = true
  try {
    const saved = await extensionApi.getStoredValue(pairingStorageKey)
    if (isPairing(saved)) {
      const originPermission = getOriginPermission(saved.serverUrl)
      if (originPermission) {
        await extensionApi.removeOriginPermission(originPermission)
      }
    }
    await extensionApi.removeStoredValue(pairingStorageKey)

    form.reset()
    showFeedback('Parowanie i dostęp do serwera zostały usunięte.')
  } catch (error) {
    showFeedback(
      error instanceof Error ? error.message : 'Nie udało się usunąć parowania.',
      true,
    )
  } finally {
    removeButton.disabled = false
    pairButton.disabled = false
  }
}

void loadSavedPairing().catch((error: unknown) => {
  showFeedback(
    error instanceof Error ? error.message : 'Nie udało się odczytać ustawień rozszerzenia.',
    true,
  )
})
