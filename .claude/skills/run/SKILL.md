---
name: run
description: Use when asked to run or start any app in this repo locally — apps/api, apps/web, or apps/android — and the order/env vars needed to see the real system working end to end.
---

# Running this repo locally

There's no docker-compose file and no root-level "run everything" script — start each piece yourself, in this order.

## 1. Database (required by apps/api)

No compose file exists despite `apps/web/README.md` mentioning one; start SQL Server directly:

```
docker run -e "ACCEPT_EULA=Y" -e "MSSQL_SA_PASSWORD=Your_strong_Passw0rd" -p 1433:1433 -d mcr.microsoft.com/mssql/server:2022-latest
```

The password must match `ConnectionStrings:CustomerDb` in `apps/api/src/CustomerService.Api/appsettings.json`, or override it with the `ConnectionStrings__CustomerDb` environment variable.

## 2. API

```
dotnet tool restore   # once per clone — installs dotnet-ef
dotnet ef database update --project apps/api/src/CustomerService.Infrastructure --startup-project apps/api/src/CustomerService.Api
dotnet run --project apps/api/src/CustomerService.Api
```

Listens on `http://localhost:5062` / `https://localhost:7070` (`launchSettings.json`). `/health`, `/health/live`, `/health/ready` are anonymous probes.

Alternative: set `Database:ApplyMigrationsOnStartup=true` to skip the manual `dotnet ef database update` step — the API migrates and seeds the default admin on boot.

## 3. Web

```
cd apps/web
npm ci
API_BASE_URL=http://localhost:5062 npm run dev
```

Serves `http://localhost:3000`. Sign in with the seeded default admin (password from `Seed:DefaultAdminPassword` in `appsettings.json`, meant to be changed on first login).

## 4. Android (optional, needs the dev TLS setup)

```
apps/android/scripts/dev-tls.sh   # once, generates the local dev CA/cert
cd apps/android
./gradlew installDebug             # or run from Android Studio
```

The debug build talks to `https://10.0.2.2:8443` (the emulator's alias for the host) — point the dev-tls proxy / API there, not at `localhost`.

## Unrelated: `infra/`

`infra/setup.sh` stands up a local kind cluster + LiteLLM for shared team AI model access. It has nothing to do with running `apps/api`/`apps/web`/`apps/android` — don't use it to "run the app."
