---
name: kotlin-android
description: Use when writing or changing code in apps/android — the Compose/Kotlin conventions, local TLS trust setup, and Gradle build this repo relies on.
---

# Kotlin / Android in this repo

Package `com.customerservice.app`, min SDK 26, target/compile SDK 36/37, Jetpack Compose, Kotlin serialization, Retrofit + OkHttp, coroutines. Gradle version catalog: `apps/android/gradle/libs.versions.toml`.

## Module layout

- `settings.gradle.kts` includes a single module, `:app`, by literal `include(":app")` — there is no directory-scanning auto-include, so adding a new app module means editing `settings.gradle.kts` directly.
- `data/net/` — Retrofit API interfaces (`AuthApi.kt`), interceptors (`AuthInterceptor`, `UnauthorizedInterceptor`), typed result wrapper (`ApiResult.kt`), a redacting logger (`RedactingLogger.kt`) that must never log tokens/passwords.
- `data/session/` — session persistence: `SessionStore.kt` (DataStore-backed), `SessionRepository.kt` (higher-level API), `TokenCipher.kt` (encrypts the stored token at rest).
- `ui/` — Compose screens and `ViewModel`s, one subpackage per feature (`ui/signin`, `ui/password`).
- `config/ApiConfig.kt` — resolves the API base URL per build type (see below).

## Local TLS trust

The debug build trusts a local dev CA baked into `app/src/debug/res/raw/dev_ca.pem`. That file is generated (not committed) by `apps/android/scripts/dev-tls.sh`, which also writes the matching cert/key pair to `dev-certs/` at the repo root (gitignored) for the emulator-facing TLS proxy. Run it once before building the debug variant:

```
apps/android/scripts/dev-tls.sh
```

Packaging `packageDebug` fails fast with a clear `GradleException` if `dev_ca.pem` is missing or empty (see the `checkDevCa` task in `app/build.gradle.kts`); running unit tests (`testDebugUnitTest`) still works without it via a generated empty placeholder.

`android.defaultConfig.buildConfigField("String", "API_BASE_URL", ...)` differs per build type: debug points at `https://10.0.2.2:8443` (the emulator's alias for the host loopback), release points at the production hostname. Don't hardcode a base URL elsewhere — read `BuildConfig.API_BASE_URL` via `ApiConfig.kt`.

## Build / test

```
cd apps/android
./gradlew assembleDebug
./gradlew test                 # JVM unit tests (JUnit, MockK, Turbine, Robolectric)
./gradlew connectedAndroidTest  # instrumented tests, needs a device/emulator
```

Unit tests mock network with `okhttp-mockwebserver`; Compose UI is tested with `androidx.compose.ui.test` + Robolectric (`testOptions.unitTests.isIncludeAndroidResources = true` is required for this, already set).

## Conventions

- Network errors surface as the sealed `ApiResult` type (`data/net/ApiResult.kt`) rather than throwing across the repository boundary — match this when adding a new API call.
- `AuthInterceptor` attaches the bearer token; `UnauthorizedInterceptor` reacts to a 401 by clearing the stored session — add new authenticated calls through the same OkHttp client rather than a one-off `Retrofit` instance.
- Tokens are encrypted at rest via `TokenCipher` before `SessionStore` persists them — never store a raw token in DataStore directly.
