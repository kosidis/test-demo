---
name: add-web-page
description: Use when adding a new page or server action to apps/web, or changing an existing one — the App Router route/action/API-client recipe and the ApiError-to-form-state mapping this repo uses.
---

# Adding or editing a web page / server action

## Add a new page

1. Route: `apps/web/src/app/<route>/page.tsx`. Nested/dynamic routes follow App Router folder conventions (e.g. `customers/[id]/edit/page.tsx`).
2. If the page needs a mutation, add a co-located `"use server"` actions file (e.g. `src/app/customers/actions.ts`) — don't inline server logic in the page component or call the API from a client component.
3. Add or extend a typed function in `src/lib/api/*.ts` (e.g. `customers.ts`, `auth.ts`) that calls `apiFetch` from `src/lib/api/http.ts`.
4. In the server action, catch `ApiError` and map it to form state — follow the `toFormState` pattern in `src/app/customers/actions.ts`:
   - `400` → per-field errors via `error.fieldErrors` (cross-reference `isKnownField` from `http.ts`) plus a form-level message for unknown fields.
   - `409` → a conflict message (check `error.type` for a specific conflict kind, e.g. `"urn:customer-service:customer-conflict"`).
   - `401` → `redirect("/login")`.
   - `404` → an optional caller-supplied not-found message.
5. Add reusable UI under `src/components/` if the page needs new UI.
6. Add a test under `src/__tests__/<feature>.test.tsx` using Jest + React Testing Library.
7. **Verify**: `cd apps/web && npm run lint && npm run typecheck && npm test`.

## Edit an existing page or action

- Changing an API client function's shape (`src/lib/api/*.ts`) — check every page/action that calls it and the corresponding `src/__tests__/*.test.ts(s)` mocks.
- Changing form fields — update `CustomerFormValues`/`CustomerFormState` in `src/lib/form-state.ts` if present, the `readValues`/`toRequest` mapping in the action, and `KNOWN_FIELDS` in `src/lib/api/http.ts` so server-side field errors map correctly.
- Changing a redirect target after a mutation — check `safeReturnPath`-style validation (see `deleteCustomerAction` in `src/app/customers/actions.ts`) if the target can come from user input, to avoid an open redirect.
- If the page depends on a new or changed API endpoint, make sure `apps/api`'s contract actually matches — see the `add-api-endpoint` skill; there's no shared type generation between the two.

## Auth gating

- `src/proxy.ts` already redirects to `/login` if the `session` cookie is simply absent, for any route not matching its `matcher` allowlist — new routes are covered automatically unless you add them to the allowlist exclusions.
- For a stronger check (session actually valid, specific role, or forcing a password-change flow), call `requireUser()` from `src/lib/auth/session.ts` at the top of the server component — pass `{ role: "Admin" }` or `{ allowPendingChange: true }` as needed.
