# Deploying Cutlist to Azure

Cutlist runs on Microsoft SQL Server ([ADR-0003](adr/ADR-0003-course-required-stack.md)), so the hosted copy runs on **Azure for Students**: **Azure App Service** (Linux, Free F1) for the app and **Azure SQL Database** for the data. Azure for Students needs a school email, not a credit card.

The hosted copy runs the opt-in cloud mode from [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md), which also records the container FFmpeg license inventory (Debian `ffmpeg` package, FFmpeg >= 6.0, GPLv2+/GPLv3+ depending on Debian build flags — not assumed LGPL-only). Set the settings below on the App Service:

| Setting | Value | Why |
|---|---|---|
| `ConnectionStrings:RoughCut` (App Service **Connection strings**, type **SQLAzure**) | the Azure SQL ADO.NET connection string | The database. Without it the app looks for a local SQL Server Express instance, which App Service does not have. |
| `ASPNETCORE_ENVIRONMENT` | `Production` | Real hosting behavior |
| `Network__LoopbackOnly` | `false` | Turns off the owner-local loopback gate (otherwise every visitor gets 403) |
| `AllowedHosts` | `*` | Accepts the platform hostname (the local default still allows only localhost) |
| `Network__ForwardLimit` | `1` (default) | Trusts only one reverse-proxy hop for forwarded headers |
| `Network__KnownProxies` | platform proxy IPs | Forwarded headers are trusted only from these proxies (and loopback) |
| `Network__KnownNetworks` | platform proxy CIDRs | Forwarded headers are trusted only from these networks (and loopback) |
| `Storage__AutoMigrate` | `true` | Applies the SQL Server migrations at startup, and idempotently seeds the owner when `Owner__SeedUsername`/`Owner__SeedPassword` are set and no user exists — independent of `LoopbackOnly` |
| `Storage__Root` | `/tmp/cutlist-data` | Container-local disk for uploads and exports |
| `Storage__ReserveBytes` | `104857600` | 100 MiB free-space reserve instead of the 1 GiB default (Azure F1 has 1 GiB total) |
| `LocalTools__FfmpegPath` | `/usr/bin/ffmpeg` | Setup only checks configured paths, never `PATH` (container deployment only; see the note at the end) |
| `LocalTools__FfprobePath` | `/usr/bin/ffprobe` | Same |
| `Owner__SeedUsername` | optional | Creates the owner once at startup, only if none exists. Without it there is no account to sign in with. |
| `Owner__SeedPassword` | optional | Identity rules: 6+ chars with uppercase, lowercase, digit and symbol. Generate a unique one per deployment; it is never logged. |

Keep the connection string and the owner password in App Service settings only. Never commit them.

> **What survives a restart:** the database is Azure SQL, so accounts, projects and plans survive. Uploaded and exported files sit on `/tmp/cutlist-data`, which resets when the app restarts. `/demo` keeps working because its sample media is static in `wwwroot`.

> **Forwarded headers:** `Network__ForwardLimit` defaults to `1`. Forwarded headers are trusted only from loopback and from the proxies in `Network__KnownProxies`/`Network__KnownNetworks`. When both are unset, the platform proxy is not trusted: requests keep the proxy's address and plain `http` scheme, and the app logs a warning at startup. Set the platform's proxy addresses for correct `https` redirects and client addresses. (This replaces the dynamic platform proxy fallback described in [ADR-0002](adr/ADR-0002-opt-in-cloud-hosting.md); a superseding decision record is pending.)

## 1. Create the database (Azure SQL Database)

1. Activate **Azure for Students** with your school email at `azure.microsoft.com/free/students`.
2. Azure Portal → **Create a resource** → **SQL Database**. Create a new logical server in the same region you will use for the app, and choose the **free offer** if the portal shows "Apply offer" (check its current monthly limits there).
3. **Networking:** allow Azure services and resources to access this server, so App Service can connect.
4. **Connection strings → ADO.NET:** copy the string, fill in the password, change `Connection Timeout=30` to `Connection Timeout=120`, and append `ConnectRetryCount=10;ConnectRetryInterval=10;`. This is the value for `ConnectionStrings:RoughCut`.
   > The free-offer database is serverless and pauses when idle. While it resumes, logins fail with error 40613 ("database is not currently available"). SqlClient's own retry parameters do not cover this error on a first connection, so the startup migration (`DatabaseWake` in `src/RoughCut.Web/Hosting`) retries resume errors every 5 seconds for up to about 2.5 minutes. That stays inside App Service's 230-second container start limit. The longer timeout and retry parameters still help with requests that hit a briefly unavailable database later.

## 2. Create the app (App Service, Linux F1)

1. **Create a resource** → **Web App**: Publish **Code**, Runtime stack **.NET 10 (LTS)**, OS **Linux**, Plan **Free F1**.
2. **Settings → Environment variables:**
   - **Connection strings:** add `RoughCut`, type **SQLAzure**, with the connection string from step 1.
   - **App settings:** add the table above (at minimum `Network__LoopbackOnly=false`, `AllowedHosts=*`, `Storage__AutoMigrate=true`, `Storage__Root=/tmp/cutlist-data`, `Storage__ReserveBytes=104857600`, and the owner seed pair).

## 3. Deploy from GitHub

1. **Overview → Download publish profile** → GitHub repo → **Settings → Secrets and variables → Actions**:
   - Secret `AZURE_WEBAPP_PUBLISH_PROFILE`: the downloaded `.PublishSettings` XML contents
   - Variable `AZURE_WEBAPP_NAME`: your Azure Web App name
   > New App Services disable **SCM Basic Auth** by default, and a publish-profile deploy fails without it. Enable **Configuration → General settings → SCM Basic Auth Publishing Credentials** first (or switch the workflow to OIDC).
2. GitHub **Actions → Deploy to Azure App Service (Free F1) → Run workflow** (`workflow_dispatch`). `deploy-azure.yml` starts a throwaway SQL Server container, runs the NUnit `DeploymentConfigTests` against it, then publishes.
3. Verify `https://<your-app>.azurewebsites.net/healthz` returns `{"status":"ok"}`, then walk `/` → `/demo` → `/demo/source` → `/demo/plan` → `/demo/export`, and sign in at `/Account/SignIn`.
4. **Presenting?** Open the URL a couple of minutes before: a Free F1 app sleeps when idle and takes a moment to wake.

> Azure F1 **Code** hosting does not preinstall FFmpeg, so `/Setup` reports it missing there. To have FFmpeg on Azure, publish this repo's `Dockerfile` as a container instead (App Service for Containers); its image installs FFmpeg and sets the `LocalTools__*` paths.
