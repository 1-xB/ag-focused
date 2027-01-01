interface ExtensionApiError {
  message?: string
}

interface ExtensionStorageArea {
  get(
    keys: string[],
    callback: (items: Record<string, unknown>) => void,
  ): void
  set(items: Record<string, unknown>, callback: () => void): void
  remove(keys: string[], callback: () => void): void
}

interface ExtensionPermissions {
  contains(
    details: { origins: string[] },
    callback: (contains: boolean) => void,
  ): void
  request(
    details: { origins: string[] },
    callback: (granted: boolean) => void,
  ): void
  remove(
    details: { origins: string[] },
    callback: (removed: boolean) => void,
  ): void
}

interface WebExtensionApi {
  storage: {
    local: ExtensionStorageArea
  }
  permissions: ExtensionPermissions
  runtime: {
    lastError?: ExtensionApiError
  }
}

declare const chrome: WebExtensionApi

function complete<T>(callback: (resolve: (value: T) => void, reject: (error: Error) => void) => void) {
  return new Promise<T>((resolve, reject) => callback(resolve, reject))
}

export const extensionApi = {
  getStoredValue(key: string) {
    return complete<unknown>((resolve, reject) => {
      chrome.storage.local.get([key], (items) => {
        const error = chrome.runtime.lastError
        if (error) {
          reject(new Error(error.message ?? 'Could not read extension storage.'))
          return
        }

        resolve(items[key])
      })
    })
  },
  setStoredValues(values: Record<string, unknown>) {
    return complete<void>((resolve, reject) => {
      chrome.storage.local.set(values, () => {
        const error = chrome.runtime.lastError
        if (error) {
          reject(new Error(error.message ?? 'Could not save extension storage.'))
          return
        }

        resolve()
      })
    })
  },
  removeStoredValue(key: string) {
    return complete<void>((resolve, reject) => {
      chrome.storage.local.remove([key], () => {
        const error = chrome.runtime.lastError
        if (error) {
          reject(new Error(error.message ?? 'Could not remove extension storage.'))
          return
        }

        resolve()
      })
    })
  },
  hasOriginPermission(origin: string) {
    return complete<boolean>((resolve, reject) => {
      chrome.permissions.contains({ origins: [origin] }, (contains) => {
        const error = chrome.runtime.lastError
        if (error) {
          reject(new Error(error.message ?? 'Could not check server permissions.'))
          return
        }

        resolve(contains)
      })
    })
  },
  requestOriginPermission(origin: string) {
    return complete<boolean>((resolve, reject) => {
      chrome.permissions.request({ origins: [origin] }, (granted) => {
        const error = chrome.runtime.lastError
        if (error) {
          reject(new Error(error.message ?? 'Could not request server permission.'))
          return
        }

        resolve(granted)
      })
    })
  },
  removeOriginPermission(origin: string) {
    return complete<boolean>((resolve, reject) => {
      chrome.permissions.remove({ origins: [origin] }, (removed) => {
        const error = chrome.runtime.lastError
        if (error) {
          reject(new Error(error.message ?? 'Could not remove server permission.'))
          return
        }

        resolve(removed)
      })
    })
  },
}
