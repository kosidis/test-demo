---
name: dev-setup
description: Use when setting up this repo from a fresh clone for the first time — prerequisites, env vars, local services, and one-time bootstrap steps across apps/api, apps/web, and apps/android.
---

# Zero-to-running on a fresh clone

## Prerequisites

| App | Toolchain |
|---|---|
| `apps/api` | .NET 10 SDK, Docker (or Podman) for SQL Server/Testcontainers |
| `apps/web` | Node 24, npm |
| `apps/android` | JDK 17, Android SDK (compileSdk 37, targetSdk 36), Gradle wrapper (bundled: `gradlew`) |

## One-time bootstrap

```
# .NET local tools (dotnet-ef, dotnet-stryker — versions pinned in dotnet-tools.json)
dotnet tool restore

# web dependencies
cd apps/web && npm ci && cd -

# Android dev TLS trust (only needed to build/run the debug Android app)
apps/android/scripts/dev-tls.sh
```

## Backing services

Only one: SQL Server, for `apps/api`. No compose file ships with the repo (despite a reference to one in `apps/web/README.md`) — start it directly:

```
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=Your_strong_Passw0rd" -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
```

Then apply migrations: `dotnet ef database update --project apps/api/src/CustomerService.Infrastructure --startup-project apps/api/src/CustomerService.Api` (see the `entity-framework` skill).

## Environment variables

| Variable | App | Required | Source |
|---|---|---|---|
| `ConnectionStrings:CustomerDb` | api | yes | `appsettings.json` / `appsettings.Development.json`, or `ConnectionStrings__CustomerDb` env var override |
| `Database:ApplyMigrationsOnStartup` | api | no | `appsettings.json`, default `false` |
| `Seed:DefaultAdminPassword` | api | no | `appsettings.json` — password for the seeded default admin user, meant to be changed on first login |
| `API_BASE_URL` | web | yes | set by you when running `npm run dev`/the container — points at the api's address |
| `SESSION_COOKIE_SECURE` | web | no | `"true"` in real environments; the Helm `values-dev.yaml` sets `sessionCookieSecure: "false"` for local port-forward HTTP access |

No `.env`/`.env.example` file exists; values above are read from `appsettings*.json` (API) or passed as process env vars (web).

## Seed data

The API seeds a single default admin user on first startup (`DefaultAdminSeeder`, `apps/api/src/CustomerService.Infrastructure/Identity/DefaultAdminSeeder.cs`) using `Seed:DefaultAdminPassword`. No other fixture/seed data exists — customer records start empty.

## Known issue to be aware of

`dev-cert/` (singular, tracked in git) holds a **committed private key pair** (`ca.key`, `server.key`) — the `.gitignore` only excludes `dev-certs/` (plural, the directory the dev-tls script writes to). Treat the key as already compromised; don't reuse it, and don't add new files under `dev-cert/`.

## Then

Follow the `run` skill to start the API, web app, and (optionally) the Android app in order.
