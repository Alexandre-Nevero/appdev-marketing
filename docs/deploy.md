# Deploying Cutlist for free

Two zero-cost targets: **Render Free** (Docker, FFmpeg included) and **Azure for Students** (App Service Linux F1). No credit card is needed for either.

Both hosts run the same opt-in cloud mode. This mode is the Accepted decision in [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md), which also records the container FFmpeg license inventory (Debian `ffmpeg` package, FFmpeg >= 6.0, GPLv2+/GPLv3+ depending on Debian build flags — not assumed LGPL-only). Non-secret defaults live in `Dockerfile`, so `render.yaml` only declares the `sync: false` secrets (`Owner__SeedUsername`/`Owner__SeedPassword`); set the settings below as environment variables on either host:

| Setting | Value | Why |
|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `Production` | Real hosting behavior |
| `Network__LoopbackOnly` | `false` | Turns off the owner-local loopback gate (otherwise every visitor gets 403) |
| `AllowedHosts` | `*` | Accepts the platform hostname (the local default still allows only localhost) |
| `Network__ForwardLimit` | `1` (default) | Trusts only one reverse-proxy hop for forwarded headers |
| `Network__KnownProxies` | platform proxy IPs | Forwarded headers are trusted only from these proxies (and loopback) |
| `Network__KnownNetworks` | platform proxy CIDRs | Forwarded headers are trusted only from these networks (and loopback) |
| `Storage__AutoMigrate` | `true` | Migrates the SQLite database at startup, and idempotently seeds the owner when `Owner__SeedUsername`/`Owner__SeedPassword` are set and no user exists — independent of `LoopbackOnly` |
| `Storage__Root` | `/tmp/cutlist-data` | Container-local disk; SQLite locking is unreliable on mounted network shares |
| `Storage__ReserveBytes` | `104857600` | 100 MiB free-space reserve instead of the 1 GiB default (Azure F1 has 1 GiB total) |
| `LocalTools__FfmpegPath` | `/usr/bin/ffmpeg` | Setup only checks configured paths, never `PATH` |
| `LocalTools__FfprobePath` | `/usr/bin/ffprobe` | Same |
| `Owner__SeedUsername` | optional | Creates the owner once at startup, only if none exists. Without it there is no account to sign in with. |
| `Owner__SeedPassword` | optional | Identity rules: 6+ chars with uppercase, lowercase, digit and symbol. Generate a unique one per deployment; it is never logged. |

> **Ephemeral disk:** `/tmp/cutlist-data` is container-local, so uploads and the database reset when the container restarts. `/demo` keeps working because its sample media is static in `wwwroot`. For durable data, run Cutlist locally (SQLite in `App_Data`).

> **Forwarded headers:** `Network__ForwardLimit` defaults to `1`. Forwarded headers are trusted only from loopback and from the proxies in `Network__KnownProxies`/`Network__KnownNetworks`. When both are unset, the platform proxy is not trusted: requests keep the proxy's address and plain `http` scheme, and the app logs a warning at startup. Set the platform's proxy addresses for correct `https` redirects and client addresses. (This replaces the dynamic platform proxy fallback described in [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md); a superseding decision record is pending.)

## Render Free (5 minutes)

1. Render Dashboard → **New +** → **Blueprint** → pick `Alexandre-Nevero/appdev-marketing` (`main`). Render reads `render.yaml` automatically (Dockerfile `./Dockerfile`, health check `/healthz`).
2. Render prompts for `Owner__SeedUsername` and `Owner__SeedPassword` during Blueprint creation (they are `sync: false`). Enter them there, or later in the service's **Environment** tab - without them you cannot sign in (there is no sign-up page).
3. Verify `https://<your-app>.onrender.com/healthz` returns `{"status":"ok"}`, then walk `/` → `/demo` → `/demo/source` → `/demo/plan` → `/demo/export`, and sign in at `/Account/SignIn` → `/Setup` should show FFmpeg ready.
4. **Presenting?** Open the URL ~2 minutes before, so the free instance is awake.

## Azure for Students (App Service Linux F1)

1. Activate **Azure for Students** with your school email at `azure.microsoft.com/free/students`.
2. Azure Portal → **Create a resource** → **Web App**: Publish **Code**, Runtime stack **.NET 10 (LTS)**, OS **Linux**, Plan **Free F1**.
3. **Settings → Environment variables** (Application Settings): add the table above (at minimum `Network__LoopbackOnly=false`, `AllowedHosts=*`, `Storage__AutoMigrate=true`, `Storage__Root=/tmp/cutlist-data`, `Storage__ReserveBytes=104857600`).
4. **Overview → Download publish profile** → GitHub repo → **Settings → Secrets and variables → Actions**:
   - Secret `AZURE_WEBAPP_PUBLISH_PROFILE`: the downloaded `.PublishSettings` XML contents
   - Variable `AZURE_WEBAPP_NAME`: your Azure Web App name
   > New App Services disable **SCM Basic Auth** by default, and a publish-profile deploy fails without it. Enable **Configuration → General settings → SCM Basic Auth Publishing Credentials** first (or switch the workflow to OIDC).
5. GitHub **Actions → Deploy to Azure App Service (Free F1) → Run workflow** (`workflow_dispatch`, so it never fails CI on forks). `deploy-azure.yml` runs `DeploymentConfigTests` before publishing.
6. Verify `https://<your-app>.azurewebsites.net/healthz`, `/`, and `/demo`.

> Azure F1 **Code** hosting does not preinstall FFmpeg, so `/Setup` reports it missing there. Use Render's Docker image, or publish this repo's `Dockerfile` as a container, if you need FFmpeg on Azure.
