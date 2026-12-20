---
name: nextjs
description: Use when writing or changing code in apps/web — the Next.js 16 App Router conventions, server-only API access pattern, and session handling this repo relies on.
---

# Next.js in this repo

Next.js 16 (App Router), React 19, Tailwind CSS 4, TypeScript. Package manager: npm (`apps/web/package-lock.json`).

**`apps/web/AGENTS.md` is auto-written by `next dev` and warns that Next.js 16 has breaking changes vs. older training data.** Read `node_modules/next/dist/docs/` before relying on remembered Next.js APIs or conventions — don't assume pre-16 patterns (e.g. old middleware/routing conventions) still apply.

## Server-only API access — never call the backend from the browser

- All HTTP calls to `apps/api` go through `apiFetch` in `src/lib/api/http.ts`, which is marked `import "server-only"`. Typed wrappers live in `src/lib/api/{auth,customers}.ts`.
- `apiFetch` reads the bearer token via `getSessionToken()` (`src/lib/auth/session.ts`, cookie name `SESSION_COOKIE = "session"`) and throws a typed `ApiError` (status, title, detail, `fieldErrors`) on any non-2xx response.
- Mutations are Next.js Server Actions (`"use server"` at the top of the file, e.g. `src/app/customers/actions.ts`), never client-side `fetch`. A Server Action catches `ApiError` and converts it to a `CustomerFormState`/redirect — see `toFormState` in `actions.ts` for the 400 (field errors) / 409 (conflict) / 401 (redirect to `/login`) / 404 pattern.
- `src/proxy.ts` does a lightweight unauthenticated cookie-presence check before `src/app/**` loads (redirects to `/login` if the `session` cookie is missing) — it does NOT validate the token; the API is still the source of truth for whether a session is real. It intentionally re-declares `SESSION_COOKIE` instead of importing it from `session.ts`, because that module is `server-only` and pulls in `next/headers`, which the proxy must not load.

## Adding a page or server action

1. Route: `src/app/<route>/page.tsx` (App Router — folders are routes, `page.tsx` is the entry).
2. Co-locate a `"use server"` actions file for mutations (e.g. `src/app/customers/actions.ts`), not inline handlers in the page.
3. Add/extend a typed function in `src/lib/api/*.ts` for the actual backend call.
4. Reusable UI goes in `src/components/`.
5. `requireUser()` (`src/lib/auth/session.ts`) gates a page behind sign-in and an optional role/mustChangePassword check — call it at the top of a server component for anything that needs auth beyond the proxy's cookie check.

## Build / test / run

```
cd apps/web
npm ci
npm run dev            # http://localhost:3000, needs API_BASE_URL set
npm run build           # output: "standalone" (see next.config.ts)
npm run lint             # ESLint (eslint.config.mjs)
npm run typecheck        # tsc --noEmit
npm test                 # Jest + React Testing Library (jest.config.ts)
npm run test:coverage    # Jest with the 80% global coverage gate
```

Coverage excludes only `src/app/layout.tsx` and `src/app/customers/loading.tsx` (static boilerplate). Tests live in `src/__tests__/`, named `<feature>.test.ts(x)`.

## Env vars

- `API_BASE_URL` (required) — base URL of `apps/api`, read at request time (not build time), so one build image works across environments.
- `SESSION_COOKIE_SECURE` — `"true"` sets the `Secure` flag on the session cookie; leave unset/`"false"` for local HTTP dev.

## Docker

`apps/web/Dockerfile` is a 3-stage build (`deps` → `build` → `runtime`) producing the Next.js `standalone` output, running as a fixed non-root UID/GID 1001 (so the Helm chart's `securityContext` can match it), listening on port 3000.
