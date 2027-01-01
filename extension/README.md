# Browser extension

The extension is being implemented in four stages:

1. Shared TypeScript foundation, separate Chromium and Firefox manifests, and build targets.
2. Options page for server configuration and pairing with a client-scoped read-only token. The settings page is now implemented.
3. Popup status, periodic refresh, and cached session expiry handling.
4. YouTube page controls, SPA navigation support, browser testing, and release packaging.

The current build can validate and save a pairing. It does not show session status or change YouTube yet.
Before pairing, an administrator must generate a read-only token for the target client through the authenticated `POST /api/extension/token` endpoint. The token is returned once and should be pasted into the options page.

## Build the unpacked browser targets

```sh
npm ci
npm run build
```

The build writes `dist/chromium` and `dist/firefox`. Load either directory as an unpacked extension in the corresponding browser.
