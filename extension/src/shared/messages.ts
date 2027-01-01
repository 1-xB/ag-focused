export const extensionMessageTypes = {
  getStatus: 'ag-focused:get-status',
  savePairing: 'ag-focused:save-pairing',
  refreshStatus: 'ag-focused:refresh-status',
} as const

export type ExtensionMessageType =
  (typeof extensionMessageTypes)[keyof typeof extensionMessageTypes]
