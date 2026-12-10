# SSOv2 authentication

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [End-to-end flow](#end-to-end-flow)
- [Configuration and deployment](#configuration-and-deployment)
- [Session endpoints](#session-endpoints)
- [Refresh cookie](#refresh-cookie)
- [Protected requests](#protected-requests)
- [UI workflow](#ui-workflow)
- [Tokens and storage](#tokens-and-storage)
- [Failure handling](#failure-handling)
- [Errors](#errors)
- [Embedded surveys](#embedded-surveys)
- [Troubleshooting](#troubleshooting)
- [Related Documentation](#related-documentation)

---

## Overview

GSS signs users in with WSO2 Authorization Code with PKCE and authenticates every API call by WSO2 token introspection. The browser (`gss-ui`, Angular) drives the redirect; `gss-api` holds the OAuth client secret, exchanges and renews tokens, and keeps the refresh token in an HttpOnly cookie that no script can read. The `v1` in the URLs versions the GSS HTTP API, not SSO.

Roles:

| Party | Owns |
| --- | --- |
| WSO2 (SSOv2) | Login page, authorization code, access/ID/refresh tokens, introspection, revocation |
| `gss-ui` | PKCE verifier and state, redirect to WSO2, access token (tab `sessionStorage`), cross-tab coordination, idle timeout, position choice |
| `gss-api` | Client secret, code exchange, renewal, revocation, bearer validation, refresh cookie, MIS positions and ASM permissions |

## End-to-end flow

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser (gss-ui)
    participant W as WSO2 SSOv2
    participant A as gss-api

    Note over B: /login: create state + PKCE verifier, S256 challenge
    B->>W: GET /oauth2/authorize (response_type=code, client_id, redirect_uri, scope, state, code_challenge)
    W-->>B: Login page, then redirect to /auth/callback?code=...&state=...
    Note over B: Callback params stripped before Angular boots, then state must match
    B->>A: POST /api/v1/sso/token (X-Authorization-Code, X-Code-Verifier)
    A->>W: POST oauth2/token grant_type=authorization_code (Basic client auth)
    W-->>A: access, ID, refresh tokens
    A-->>B: 200 {token, expiresIn, idToken} + Set-Cookie __Secure-gss-refresh
    B->>A: GET /api/v1/mis/person-positions, GET /api/v1/asm (Bearer)
    A->>W: POST oauth2/introspect (cached per token)
    A-->>B: positions + module permissions
    Note over B: One position: auto-select. Several: picker. None: access denied
    B->>A: API calls (Bearer + x-app-* position headers)
    A-->>B: 401 (token expired)
    B->>A: POST /api/v1/sso/renew-token (expired Bearer + refresh cookie)
    A->>W: POST oauth2/token grant_type=refresh_token
    A-->>B: new token + rotated cookie, request retried
    B->>A: POST /api/v1/sso/logout (Bearer)
    A->>W: POST oauth2/revoke
    A-->>B: 200 + cookie deleted
```

## Configuration and deployment

API settings (`SsoV2Service` section; environment variables use `SsoV2Service__<Name>`):

| Setting | Purpose |
| --- | --- |
| `Url` | WSO2 base URL. HTTPS, no loopback or private IP, checked at startup |
| `Issuer` | Exact `iss` of access and ID tokens |
| `ClientId` / `ClientSecret` | The GSS confidential client. Keep the secret in Vault or the ignored local `.env` |
| `RedirectUri` | The registered UI callback. HTTPS, or HTTP on loopback for local development |
| `RefreshCookiePath` | Public path of the SSO endpoints as the browser calls them (default `/api/v1/sso`) |
| `Endpoint:Token` / `Introspect` / `Revoke` | Relative WSO2 paths (`oauth2/token`, `oauth2/introspect`, `oauth2/revoke`) |

A missing or malformed value fails startup naming the key.

UI settings (build-time `environment.ts`, public by design; Jenkins replaces them per environment):

| Setting | Must match |
| --- | --- |
| `sso.url` | WSO2 base URL |
| `sso.issuer` | API `Issuer` |
| `sso.clientId` | API `ClientId` (public identifier, no secret in the browser) |
| `sso.scope` | `openid profile email` |
| `sso.redirectUri` | API `RedirectUri` and the URI registered in WSO2, verbatim |
| `apiBaseUrl` | Public URL of the API `/api` root |

Register the client in WSO2 for Authorization Code with S256 PKCE and the refresh grant. WSO2 must put a numeric MIS `pid` in the access token and return an ID token on code exchange. Deploy the API and UI together; sessions from before a client change need a new sign-in.

| Environment | `apiBaseUrl` | API `RefreshCookiePath` |
| --- | --- | --- |
| Local (dev-server proxy) | `/api` | `/api/v1/sso` (default) |
| QA, UAT, Production (BAPS API gateway) | `https://api.{environment}.bapsapps.org/gss/api` | `/gss/api/v1/sso` |
| Cloudflare proxy on the UI origin | `/api` | `/api/v1/sso` (default) |

The cookie path must equal the path the browser sees. If it is wrong the cookie is never sent and every renewal fails.

## Session endpoints

All endpoints use the standard response envelope. Token responses contain `token`, `expiresIn` (seconds) and any `idToken`, `scope` or `tokenType` WSO2 provided. The refresh token is never in the body (see [Refresh cookie](#refresh-cookie)). Token responses send `Cache-Control: no-store`.

| Endpoint | Request | WSO2 operation | Rate limit |
| --- | --- | --- | --- |
| `POST /api/v1/sso/token` | `X-Authorization-Code`, `X-Code-Verifier`, empty body. Anonymous | `oauth2/token`, authorization-code grant with `redirect_uri` | `strict` (10/min per pod) |
| `POST /api/v1/sso/renew-token` | Current bearer access token (may be expired); the refresh cookie, or JSON `{ refreshToken }` from a client without cookies. Anonymous | `oauth2/token`, refresh grant | `renew` (10/min per pod, keyed per bearer-token hash) |
| `POST /api/v1/sso/logout` | Bearer token, empty body. Anonymous | `oauth2/revoke` | `strict` |

How each behaves:

- **Exchange.** Missing headers return 400. An explicit `invalid_grant` from WSO2 returns 401 (`Authorization code refused`). The API validates the answer before trusting it: bearer-typed, positive `expiresIn`, access token signed by the configured issuer with a future expiry and numeric `pid`, and an ID token for the configured client (audience, `azp`, subject, expiry). A bad payload is a 502.
- **Renewal.** The access token comes from the header and may be expired, because authentication would reject an expired one. The API requires a structurally valid token from the configured issuer before it spends an SSO call. WSO2 checks the opaque refresh token; when rotation is off WSO2 omits a replacement and GSS keeps the supplied one. Any refusal (missing or malformed access token, missing or expired refresh token, `invalid_grant`) is a 401 `Token renewal failed`, and the client must sign in again. On success the previous access token's cached validation and permission entries are evicted. If the caller cancels mid-call they are evicted anyway, because WSO2 may have renewed.
- **Logout.** Anonymous, so a missing, refused or expired token gets the action's own 401 rather than the authentication challenge. It revokes only a token the authentication handler validated, and evicts that token's cached entries and the person's cached MIS positions, including when the revocation response is lost.

The OAuth client sends form-urlencoded requests with the client ID and secret in the Basic header and never retries POSTs. Codes, verifiers, tokens, credentials and upstream response bodies stay out of logs.

## Refresh cookie

Exchange and every renewal set the refresh token as `__Secure-gss-refresh`:

| Attribute | Value | Why |
| --- | --- | --- |
| `HttpOnly` | yes | Script, including injected script, cannot read it |
| `Secure` | yes | HTTPS only (the `__Secure-` prefix enforces it) |
| `SameSite` | `Strict` | Not sent on cross-site requests |
| `Path` | `SsoV2Service:RefreshCookiePath` | Sent only to the SSO endpoints, not on every API call |
| Expiry | none | Ends with the browser session |

Renewal uses a body `refreshToken` when one is sent, else the cookie. The cookie alone renews nothing: the `Authorization` header is still required, and another site cannot add it without a preflight. Logout deletes the cookie whenever the request has a bearer header, whether or not the token is still valid, and leaves it otherwise, so a form posted from another site cannot sign the user out.

The UI and API must be same-site (same scheme and registrable domain, or one origin behind a proxy). When they are different origins, list the UI origin in `ApiPipeline:Cors:AllowedOrigins`; CORS `AllowCredentials` is on for the configured origins. ApiPipeline.NET's Development allow-all policy sends no credentials, so run the local UI through its dev-server proxy (`proxy.conf.json` sends `/api` to `https://localhost:7109`).

## Protected requests

The `SSOv2` scheme (`SsoAuthenticationHandler`) is the default, with a fallback policy that requires authentication on every endpoint not marked `[AllowAnonymous]`.

1. Read `Authorization: Bearer <token>`. No header means no result (401 on a protected route).
2. Local checks, so garbage never costs an SSO call: compact signed JWT, configured issuer, future `exp`, numeric `pid`.
3. Introspect through `SsoV2Service`, which caches the verdict by token. Success needs `active: true` and `client_id` equal to the configured client.
4. Place the bearer in `HttpContext.Items` (`HttpContextItemKeys.UserToken`) and map `pid` to `ClaimTypes.NameIdentifier`. The token is never a claim.
5. ASM permissions and MIS position checks then run against that context using the four `x-app-*` caller headers (see [ASM authorization](asm-authorization.md)).

Validation cache: a valid verdict lasts until the token expires; a refusal is cached for five seconds or the token's remaining lifetime, whichever is shorter; dependency failures are never cached; `FailSafe` is off for authentication data. Concurrent first requests with one token share one introspection call.

## UI workflow

Code lives in `gss-ui/src/app/core/auth/` and `features/auth/`.

### 1. Start sign-in (`/login`)

`AuthService.beginSignIn` refuses insecure contexts (needs HTTPS or localhost). It creates a 32-byte `state` and a 96-byte PKCE verifier (base64url), derives the S256 challenge with Web Crypto, and stores `{state, verifier, returnUrl}` in this tab's `sessionStorage` (the intent expires after 30 minutes and is consumed once). The return URL is passed through `safeReturnUrl`, which allows only same-origin absolute paths (open-redirect guard). The browser is then sent to `{sso.url}/oauth2/authorize` with `response_type=code`, `client_id`, `redirect_uri`, `scope`, `prompt=login`, `state` and the challenge. A page restored from the back-forward cache resets the busy button.

### 2. Callback (`/auth/callback`)

Before Angular boots, `captureSsoCallback` reads `code`, `state` and error fields, strips every OAuth parameter from the address bar with `history.replaceState`, and holds them in memory for one read. Repeated or error parameters mark the callback as failed. The hosting `_headers` set `Referrer-Policy: no-referrer` on this route and `Cache-Control: no-store`; exclude the callback query from access logs.

`SsoCallbackPage` then runs three visible steps:

1. **Signing in.** `acceptCallback` consumes the stored intent, requires an exact `state` match, rejects an OAuth error or a code with non-printable characters, and calls `POST /v1/sso/token` with the code and verifier as headers (credentials included, 30 s timeout). A reload or bookmark of the callback with nothing captured goes to `/` or `/login`.
2. **Loading access.** `AccessService.load` runs `GET /v1/mis/person-positions` and `GET /v1/asm` in parallel, once per person (single-flight). Only positions that have an ASM permission entry with the same `positionId` and `roleId` are usable.
3. **Opening.** No usable position goes to `/access-denied?reason=no-access`. Otherwise a position is restored without asking if possible (this tab's choice, else the person's last-used one, else the only one); if not, `/select-position` opens with a searchable picker that preselects the last used. Then the browser goes to the safe return URL with `replaceUrl`, so Back never returns to a spent callback.

Failure screens offer "sign in again" (an SSO error, a mismatched state, or a payload the browser rejects) or "retry" (positions could not load).

### 3. Session creation

`sessionFromTokens` checks the response before the UI adopts it: non-empty token, positive `expiresIn`, `Bearer` type, issuer equal to `sso.issuer`, numeric `pid`, unexpired `exp`. The expiry is the earlier of the JWT `exp` and now plus `expiresIn`. When an ID token is present it must have the right issuer, audience, `azp` and expiry. The display profile (`sub`, `given_name`, `family_name`, `name`) comes from the ID token and the MIS person ID from the access token. The UI does not verify signatures; the API does. A renewal must keep the same subject and person ID.

### 4. Protected requests

`authInterceptor` adds `Authorization: Bearer` to calls under `apiBaseUrl` only. Requests that need a position opt in to `callerHeadersInterceptor`, which adds `x-app-position-id`, `x-app-role-id`, `x-app-division-id` and `x-app-department-id`. Calls made before a position is chosen (positions, permissions, SSO) carry none. Route guards (`authGuard`, `positionGuard`, `requirePermission`) hide pages the position cannot reach; the API stays authoritative.

### 5. Renewal

On a 401 the interceptor calls `AuthService.refresh()`:

- **Single flight.** Concurrent 401s share one refresh and replay the same outcome.
- **Cross-tab lock.** The refresh runs under the Web Lock `{app}-{env}-ssov2-refresh`, because WSO2 can rotate the refresh token and two tabs must not race one. A tab that waited re-checks: if another tab already broadcast a newer token it uses that and skips the call.
- **Call.** `POST /v1/sso/renew-token` with the current (possibly expired) bearer, empty body `{}` and credentials. The refresh cookie travels automatically.
- **Result.** The new session is stored, broadcast to other tabs over `BroadcastChannel`, and the failed request is retried once with the new token. A second 401 ends the session.
- **Stale guard.** A session generation counter makes a refresh that began before a logout or sign-in end with `SessionEndedError`, so it cannot revive or clear a newer session.

The embedded-survey hand-over also renews a token within 60 seconds of expiry before passing it on.

### 6. Reload, new tabs and idle timeout

- **Reload.** `initializeApp` calls `restoreSession` before routing. A stored token still valid for more than 60 seconds is reused; an expired or nearly expired one is renewed with the cookie. During a callback no network is attempted, so a live local session is kept until the code is exchanged.
- **New tab.** No stored session means the tab broadcasts `session-request`; an open tab answers `session-offer` with its session, or after one second the tab is treated as signed out. Positions stay per tab (`sessionStorage`), the last-used position per person is shared (`localStorage`).
- **Idle timeout.** `InactivityService` signs out after `inactivityTimeoutMinutes` (15 by default) without activity in any tab (shared through `localStorage`), with a warning dialog 60 seconds earlier. "Stay signed in" or activity in another tab resets it. Sign-out uses reason `inactive`.

### 7. Logout

`AuthService.logout` clears this tab at once (and bumps the generation), then under the same Web Lock waits for any refresh and calls `POST /v1/sso/logout` with the newest access token, including one another tab renewed during the logout. The API revokes it and deletes the cookie. The UI then clears again, broadcasts `logout` so every tab follows, runs session cleanup (loaded positions, permissions, design images, stored department names) and navigates to `/login`, closing open confirm prompts and skipping unsaved-changes guards. A failed revocation still signs the user out locally; the UI warns only when the server was unreachable.

### Cross-tab messages

| Message | Meaning |
| --- | --- |
| `session` | A tab signed in or renewed; others adopt the access token. A different person replaces the session and clears the previous person's data |
| `logout` | A tab signed out; others clear and go to `/login` (a tab already there keeps its `returnUrl` and reason) |
| `session-request` / `session-offer` | A new tab asks open tabs for their session |

## Tokens and storage

| Item | Where | Lifetime |
| --- | --- | --- |
| Access token and derived profile | Tab `sessionStorage` (`{app}-{env}-ssov2-session`) | Tab; renewed near expiry |
| PKCE verifier, state, return URL | Tab `sessionStorage` (`...ssov2-intent`) | Consumed once, 30 minutes at most |
| Refresh token | `__Secure-gss-refresh` HttpOnly cookie | Browser session; never visible to script, body or storage |
| Selected position | Tab `sessionStorage` | Tab |
| Last-used position per person, theme, locale | `localStorage` | Kept at sign-out (preferences only) |
| Client secret | `gss-api` only | Never in the browser |

No token is ever in `localStorage` or in a URL. Every storage key is namespaced `{app}-{environment}-{name}`. All storage access tolerates blocked storage: the session then lives in memory until reload.

## Failure handling

The UI classifies every renewal or logout failure the same way:

| Outcome | Statuses | UI action |
| --- | --- | --- |
| Transient | 0 (network), 408, 429, 5xx, timeout | Keep the session. Toast once. Login page offers "try again" after a failed startup restore |
| Rejected | any other 4xx, unusable payload | Clear the session, go to `/login?reason=session-expired` with the original `returnUrl` |
| Stale | `SessionEndedError` | Ignore: the session it belonged to is gone |

GET requests that fail with 0 (online), 502, 503 or 504 are retried twice with jittered backoff; POSTs, including the session calls, are never retried. Only the first of several parallel failures redirects.

## Errors

- Missing exchange headers return 400. An explicit `invalid_grant` from the token endpoint returns 401.
- A locally invalid bearer or an inactive or wrong-client token returns 401 on a protected route, with `WWW-Authenticate: Bearer`. Permission denial returns 403.
- Non-success introspection responses and unusable payloads return 503 on protected routes (with `Retry-After` when known). Internal authentication errors return 500 with no 401 and no challenge. These leave the browser session eligible for retry.
- Dependency failures during the session endpoints use the API's 502, 503 or 504 contract.
- Every error uses the `Response<ApiError>` envelope; `errorId` is the request's correlation id.

## Embedded surveys

A host page embeds a survey in a frame and sends its own SSOv2 access token and position (`gss:init`). `embedCredentialsInterceptor` sends those on the frame's API calls instead of the app's session and turns off the app's own refresh and sign-in: a refused token is the host's to renew, never a reason to show the login page. The credentials are kept in memory only. Host tokens must be SSOv2 tokens for the configured GSS client.

## Troubleshooting

| Symptom | Likely cause |
| --- | --- |
| Every renewal returns 401 right after sign-in | `RefreshCookiePath` does not match the public path of `/api/v1/sso` (the browser never sends the cookie), or the UI and API are not same-site |
| Sign-in loops back to `/login` with `sign-in-failed` | Insecure context, blocked `sessionStorage`, or `state` mismatch (second tab, expired 30-minute intent) |
| Exchange returns 401 `Authorization code refused` | Redirect URI differs from the one registered, wrong verifier, code reused or expired |
| 502 on exchange | WSO2 answered with an unusable token payload: check issuer, ID token audience and that `pid` is numeric |
| Protected routes return 503 | WSO2 introspection is down or unreachable; sessions are kept |
| Protected routes return 401 with a valid session | `Issuer` or `ClientId` differs between UI and API, or the token was issued for another client |
| 429 on renewal | More than 10 renewals a minute from one token on one pod |
| Cookie rejected by the browser | Not HTTPS (`Secure`), or the API is on a different site without CORS credentials |

## Related Documentation

- [API request pipeline](api-pipeline.md)
- [ASM authorization](asm-authorization.md)
- [HTTP resilience](resilience.md)
- [Error contract](error-contract.md)
- UI: `gss-ui/docs/api-contract.md` (section 3, sign-in and session lifecycle), `gss-ui/docs/deployment.md` (build-time environment, hosting headers, access-log hygiene) and `gss-ui/docs/superpowers/specs/2026-11-06-sso-sign-in-design.md`
