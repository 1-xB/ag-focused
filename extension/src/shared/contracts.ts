export interface ExtensionStatusResponse {
  active: boolean
  endsAt: string | null
  youtubeNoFeed: boolean
}

export interface ExtensionPairing {
  serverUrl: string
  clientName: string
  token: string
}

export interface ExtensionPreferences {
  hideComments: boolean
}

export interface CachedExtensionStatus {
  status: ExtensionStatusResponse
  checkedAt: number
}
