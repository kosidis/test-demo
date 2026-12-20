---
name: build
description: Use when asked to build any app in this repo, or before verifying a change compiles — the exact build command per app (apps/api, apps/web, apps/android).
---

# Building this repo

Three independent build systems, one per app — there is no single root-level build command.

## apps/api (.NET, Gradle-free — `dotnet build`)

```
dotnet build apps/api/CustomerService.slnx
```

Builds all four projects (`CustomerService.Domain`, `.Application`, `.Infrastructure`, `.Api`) and both test projects in dependency order. Container image: `apps/api/Dockerfile` (multi-stage, `dotnet publish` against `CustomerService.Api.csproj`).

## apps/web (npm)

```
cd apps/web
npm ci
npm run build
```

Produces the Next.js `output: "standalone"` build (see `next.config.ts`). Container image: `apps/web/Dockerfile` — note `API_BASE_URL` is deliberately **not** baked in at build time; the server reads it at request time so one image works across environments.

## apps/android (Gradle)

```
cd apps/android
./gradlew assembleDebug    # or assembleRelease
```

Run `apps/android/scripts/dev-tls.sh` first if building the debug variant and `app/src/debug/res/raw/dev_ca.pem` doesn't exist yet — see the `kotlin-android` skill.

## Which to build

Only build the app(s) whose code you actually changed; there's no cross-app build dependency (the three apps talk over HTTP, not shared binaries).
