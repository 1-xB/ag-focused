# ag-focused

**ag-focused** runs timed focus sessions through AdGuard Home. During a session, it blocks selected services and domains only for chosen devices, then restores the changes made by the application.

**Version 0.1.1** · web panel · Docker Compose

Read this guide in [Polish](README.pl.md).

## Features

- One administrator account, configured on first launch.
- AdGuard Home Persistent Client profiles with a live service catalog, search, favorites, and custom domains.
- 25, 60, 120-minute sessions or a custom duration; only one active session at a time.
- A countdown based on the server-stored end time.
- Delayed, cancelable requests to end a session.
- Restoration of only ag-focused changes, with retries on failure.
- Recovery of active or unfinished sessions after a container restart.
- Settings and profiles stored in SQLite; the AdGuard password is encrypted with ASP.NET Core Data Protection.
- Language (Polish/English) and light/dark theme preferences saved locally in the browser.

## Release status

The panel includes a per-client YouTube “Block feed only” profile option, and the backend supports client-scoped extension tokens. The browser extension is still in development: its current settings page can save a pairing, but it does not display session status or hide YouTube elements yet. **Do not rely on this option to restrict YouTube until the extension is complete.**

## Requirements

- Docker Engine and Docker Compose v2.
- A running AdGuard Home instance with its API available.
- Devices added to AdGuard Home as **Persistent Clients**.

## Run with Docker Compose

From the repository directory:

```sh
cp .env.example .env
docker compose up --build -d
```

Open <http://127.0.0.1:8080>. On first launch, set an administrator password (12–256 characters).

Useful commands:

```sh
docker compose ps
docker compose logs -f ag-focused
docker compose restart ag-focused
docker compose down
```

SQLite and Data Protection keys are stored in separate Compose volumes, so recreating the container normally preserves configuration and sessions. **Do not remove the volumes** if you want to keep your data.

To completely reset a test installation:

```sh
docker compose down -v
docker compose up --build -d
```

`down -v` deletes the database, profiles, sessions, encryption keys, and administrator password. Do not use it if you want to preserve your data.

## Access from a phone or another device

By default, the panel binds to `127.0.0.1` and is not reachable from other devices. Use a VPN or an HTTPS reverse proxy for remote access. Do not expose the panel or port 8080 directly to the Internet.

If a reverse proxy terminates HTTPS, configure its trusted address with `ForwardedHeaders__KnownProxies__0`. This lets the application detect HTTPS correctly and set a secure cookie.

## First-time configuration

### 1. Prepare a device in AdGuard Home

Add the device as a **Persistent Client** and give it a stable identifier (for example, a static DHCP address). AdGuard Home must see the device address, not the router address.

### 2. Connect ag-focused to AdGuard Home

In the panel, enter:

- the AdGuard Home base URL, for example `http://192.168.1.2:3000` — without the `/control` suffix;
- the AdGuard Home administrator username and password.

Save the settings and test the connection. The password is stored on the server; it does not need to be entered again after saving. Reopen the form with **Edit**.

### 3. Configure a profile and start a session

Refresh the client list and expand the profile for a device. Choose services from the catalog fetched from AdGuard Home: favorites are shown immediately; expand **Others** to search the rest. Enter custom domains one per line, without a protocol.

The YouTube “Block feed only” option belongs to a specific client profile and is active only during a session that includes that profile. It cannot be combined with a full YouTube service block. The browser extension that applies this option on YouTube is not complete yet; see [Release status](#release-status).

Select the device, choose a session duration, and start focus mode. Device selections are stored only in the current browser; profiles are stored on the server.

## Sessions and change safety

The countdown uses the server-side `endsAt`, so refreshing the page or restarting the container does not reset it. When a session ends, the server restores its changes. If AdGuard Home is unavailable, the server retries and keeps the session in the restoring state until restoration succeeds.

Ending a session early requires a request, waiting for the configured delay, and confirmation. The request can be canceled. Settings and profiles cannot be edited while a session is active.

DNS services and rules may take time to apply due to DNS caching or open connections. Secure DNS/DoH, Android Private DNS, iCloud Private Relay, or a VPN may bypass AdGuard Home. Check the AdGuard Query Log to verify that requests come from the expected client.

## Troubleshooting

- **Cannot connect to AdGuard Home:** check the base URL, port, credentials, and API reachability from the container network; use **Check connection**.
- **A client is missing:** verify that it is a Persistent Client and that AdGuard Home sees its correct address.
- **A domain is still reachable:** check the Query Log, DNS cache, Secure DNS/DoH, and selected device.
- **A session reports an error or remains restoring:** inspect the container logs:

  ```sh
  docker compose logs --tail=100 ag-focused
  ```

  Do not publish logs containing passwords, tokens, or other secrets.

## Development

Requires the .NET 10 SDK and Node.js 22.

```sh
dotnet restore ag-focused.sln
dotnet test ag-focused.sln
npm --prefix web ci
npm --prefix web run lint
npm --prefix web run build
npm --prefix extension ci
npm --prefix extension run build
```

To run the API locally:

```sh
dotnet run --project src/AgFocused.Api
```

The API will be available at `http://localhost:5163`. Start the web development panel in a second terminal:

```sh
npm --prefix web run dev
```

Vite proxies `/api` requests to the API. Override the target with `AG_FOCUSED_API_URL`.

The extension build creates unpacked development targets at `extension/dist/chromium` and `extension/dist/firefox`. The extension does not yet include a popup or YouTube page behavior.

Automated tests use an AdGuard Home mock. Before using a real network, manually verify blocking for a selected client, preservation of manual changes, and container restart during a session. Do not test AdGuard unavailability on a server used by household members.

## API

Private endpoints require the administrator cookie:

- `GET/PUT /api/settings`
- `POST /api/adguard/test`
- `GET /api/clients`
- `GET /api/services`
- `PUT /api/clients/{name}/profile`
- `GET /api/status`
- `POST /api/focus/start`
- `POST /api/focus/stop-request`
- `POST /api/focus/stop-cancel`
- `POST /api/focus/stop-confirm`
- `POST /api/extension/token`
- `GET/DELETE /api/extension/token/{clientName}`

The extension token is returned once by the create/rotate endpoint and scoped to the requested client. `GET /api/extension/status` uses a Bearer token and does not require the administrator cookie.

Password setup and login: `GET /api/auth/status`, `POST /api/auth/setup`, `POST /api/auth/login`. API health: `GET /api/health`.
