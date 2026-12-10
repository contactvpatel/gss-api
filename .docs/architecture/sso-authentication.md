# SSOv2 authentication

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Configuration and deployment](#configuration-and-deployment)
- [Session endpoints](#session-endpoints)
- [Refresh cookie](#refresh-cookie)
- [Protected requests](#protected-requests)
- [Errors](#errors)

## Overview

GSS uses WSO2 Authorization Code with PKCE for sign-in and WSO2 introspection for bearer authentication. The `v1` in the URLs versions the GSS HTTP API.

## Configuration and deployment

Set `SsoV2Service:Url`, `Issuer`, `ClientId`, `ClientSecret` and `RedirectUri` before starting the API. The URL is the WSO2 service base. Use the exact token issuer and redirect URI registered for GSS. Set environment variables with `SsoV2Service__` followed by the setting name. Keep the client secret in Vault or the ignored local `.env`.

The UI uses the same issuer, public client ID, and redirect URI. Deploy the API and UI together after registering the client for Authorization Code with S256 PKCE and refresh. Host applications supplying bearer tokens to embedded surveys must obtain SSOv2 tokens for the configured GSS client.

## Session endpoints

All endpoints use the standard response envelope. Token responses contain `token`, `expiresIn` and any `idToken`, `scope` or `tokenType` provided by WSO2. `expiresIn` is in seconds. The refresh token is never in the body: it is set as an HttpOnly cookie (see [Refresh cookie](#refresh-cookie)).

| Endpoint | Request | WSO2 operation |
| --- | --- | --- |
| `POST /api/v1/sso/token` | `X-Authorization-Code`, `X-Code-Verifier`, empty body | Authorization-code grant at `oauth2/token` |
| `POST /api/v1/sso/renew-token` | Current bearer access token; the refresh cookie, or JSON `{ refreshToken }` from a client without it | Refresh grant at `oauth2/token` |
| `POST /api/v1/sso/logout` | Bearer token, empty body | Access-token revocation at `oauth2/revoke` |

Code exchange is anonymous and rate-limited. Renewal reads the access token from the header and permits expired SSOv2 tokens. WSO2 checks the opaque refresh token and may omit a replacement when rotation is disabled. GSS keeps the supplied refresh token in that case. A successful code exchange includes an ID token for the registered client.

Logout is anonymous, so a missing, refused or expired token gets the action's own 401 rather than the authentication challenge. It revokes only a token the handler validated, and clears the caller's cache entries.

The OAuth client sends form-urlencoded requests with the client ID and secret in the Basic header. The client does not retry POSTs. Codes, verifiers, tokens, credentials, and upstream response bodies must stay out of request logs. Token response endpoints send `Cache-Control: no-store`.

## Refresh cookie

Code exchange and every renewal set the refresh token as the `__Secure-gss-refresh` cookie (`HttpOnly; Secure; SameSite=Strict`, no expiry, so it ends with the browser session), so script never reads it. Its path is `SsoV2Service:RefreshCookiePath` (default `/api/v1/sso`), which must be the public path of the SSO endpoints as the browser calls them: deployed environments publish the API through the BAPS API gateway as `https://api.{environment}.bapsapps.org/gss/`, so set `SsoV2Service__RefreshCookiePath=/gss/api/v1/sso` there; otherwise the browser never sends the cookie and every renewal fails. Locally the UI's dev-server proxy calls `/api`, so the default applies. Renewal uses a body `refreshToken` when one is sent, else the cookie. The cookie alone renews nothing: the `Authorization` header is still required, which another site cannot add without a preflight. Logout deletes the cookie whenever the request has a bearer header, whether or not the token is still valid, and leaves it otherwise, so a form posted from another site cannot sign the user out.

The UI and the API must be **same-site** (same scheme and registrable domain, or one origin behind a proxy). When they are different origins, list the UI origin in `ApiPipeline:Cors:AllowedOrigins`, with `AllowCredentials: true`. ApiPipeline.NET's Development allow-all policy sends no credentials, so run the local UI through its dev-server proxy.

## Protected requests

The ASP.NET Core `SSOv2` scheme is the default. The handler requires a compact signed JWT with the configured issuer, future expiry, and numeric `pid`. It sends the access token to `oauth2/introspect` unless a verdict is cached. Authentication succeeds only when WSO2 reports `active: true` and the configured `client_id`. The handler places the bearer in `HttpContext.Items` and maps the verified person ID to `ClaimTypes.NameIdentifier`. ASM permissions and MIS position checks use that authenticated context.

`SsoV2Service` owns the versioned token-validation cache. Valid verdicts last until the token expires. Refusals are cached for five seconds or the token's remaining lifetime, whichever is shorter. Dependency failures are never cached. Renewal evicts the previous access token's validation and permission entries on success or caller cancellation. A revocation attempt evicts the listed token entries and the authenticated person's cached MIS positions, including when a response is lost.

## Errors

- Missing exchange headers return 400. An explicit `invalid_grant` from the token endpoint returns 401.
- A locally invalid bearer or an inactive or wrong-client token returns 401 on a protected route. Permission denial returns 403.
- Non-success introspection responses and unusable payloads return 503 on protected routes. Internal authentication errors return 500. These responses leave the browser session eligible for retry.
- Dependency failures during the session endpoints use the API's 502, 503, or 504 error contract.

## Related Documentation

- [API request pipeline](api-pipeline.md)
- [ASM authorization](asm-authorization.md)
- [HTTP resilience](resilience.md)
