# Survey Share Links Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

**Status: proposed, not built.** Every route, table, type and setting this document introduces is a design for review, and none exists yet. Statements about existing code are marked *existing* and were checked against branch `vpatel/gssv2` on 2026-12-11.

A share link lets GSS collect answers itself, without EMS or ERS hosting the survey. A survey manager creates one or more links for a published survey. Each link is an unguessable URL, `https://<gss-ui>/f/{token}`, which can also be printed as a QR code. A link has one of two access modes:

- **Signed-in (`Sso`)**: the respondent signs in with BAPS SSO first. GSS knows the MIS person from the access token, keeps one response per person, and lets the person change it while the survey stays published.
- **Public (`Public`)**: anyone holding the link answers without signing in, after a CAPTCHA. Each opening of the form gives one new, unnamed response.

Links write one new table, `dbo.SurveyShareLink`. Each link has its own `ApplicationId` GUID, which every response collected through it carries, so no second table is needed to know which link produced a response. Answers are saved into the legacy `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` tables through the *existing* launch building blocks (`dbo.SurveyLaunch`, `SurveyLaunchService`), so results, browse and export show them with no change. This closes gaps B1, B2, B3 and B5, and parts of H1, H3, H4 and H7, in [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md).

## Data Model

```mermaid
erDiagram
    Survey ||--o{ SurveyShareLink : "shared through"
    SurveyShareLink ||--o{ SurveyLaunch : "opened as"
    SurveyShareLink ||--o{ SurveyResponse : "collected (same ApplicationId)"
    SurveyResponse ||--o{ SurveyResponseAnswer : "holds"
```

### New: `dbo.SurveyShareLink`

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyShareLinkId` | `int` identity, clustered PK | |
| `SurveyId` | `int` not null, FK `dbo.Survey` | Indexed. |
| `ApplicationId` | `uniqueidentifier` not null | A new random GUID per link, set by the server and never changed. Unique index. Written into `dbo.SurveyLaunch.ApplicationId` and `dbo.SurveyResponse.ApplicationId`, so it marks every launch and response of the link. Not a secret: it never appears in a URL. |
| `TokenHash` | `binary(32)` not null | SHA-256 of the token's 16 raw bytes. Unique index; every respondent request is found through it. |
| `TokenCipher` | `varbinary(64)` not null | The token encrypted with AES-256-GCM: 12-byte random nonce, 16-byte ciphertext, 16-byte tag. Decrypted only to show the link to managers. |
| `TokenKeyVersion` | `tinyint` not null | Which `ShareLinks:TokenKeys` entry encrypted `TokenCipher`. |
| `AccessMode` | `nvarchar(10)` not null, CHECK `Sso`/`Public` | Fixed when the link is created. To change it, create a new link. |
| `Label` | `nvarchar(100)` not null | For example "Hall entrance poster". Shown to managers only. |
| `OpensAt`, `ClosesAt` | `datetime2(3)` null | UTC. They bound new responses (H1). |
| `MaxResponses` | `int` null | Cap on this link's responses (H7). Null means no cap: the link takes responses until it closes, is revoked, or the survey is unpublished. When set, at least 1. Edits by signed-in respondents who already answered never count against it. |
| `IsActive` | `bit` not null | False means revoked: nothing opens through the link any more. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | | `EntityBase` audit columns. |

#### Token storage

The token is never stored in plain text. The database alone, whether a backup, a restored copy, a replica, or the legacy GSS web app that shares it, cannot open any link.

- **Token.** 16 bytes (128 bits) from `RandomNumberGenerator`, written as 22 base64url characters without padding. 128 bits cannot be guessed, least of all behind rate limits. It is also shorter than 256 bits, so the printed QR code is smaller and scans more reliably.
- **Lookup.** The API decodes the 22 characters (anything else is 404 without a query), hashes the 16 bytes with SHA-256 and seeks `TokenHash`. No salt or slow hash is needed: the input is random, not a password, so it cannot be brute-forced. There is no string comparison and no collation question.
- **Re-display.** Managers need the URL again to reprint a QR code, so the token is also kept encrypted with AES-256-GCM (`AesGcm`).
  - The key is `ShareLinks:TokenKeys:{version}` (Base64 of 32 bytes), supplied only through environment variables (`ShareLinks__TokenKeys__1`). Locally it comes from the git-ignored `.env`, see [local-secrets.md](../guides/local-secrets.md). A tracked file never holds a key.
  - `ShareLinks:TokenKeyVersion` names the key new links use.
  - The associated data is the link ID and key version, so a cipher copied onto another row fails to decrypt.
  - Only the manager routes decrypt. Respondent routes only hash.
- **Startup validation.** A missing current key, a key that is not 32 bytes, or a version without a key fails startup naming the key (`IValidatableObject`, as the *existing* `src/GSS.Util/Models/LegacySurveyEntryOptions.cs` checks its AES key).
- **Key rotation.**
  1. Add the new version and make it current.
  2. A background pass re-encrypts every row with the current key. The token and every printed QR code stay the same.
  3. Remove the old key once no row uses its version.

  A row whose key is gone still opens for respondents (the hash is enough). Only its URL can no longer be shown to managers; revoke it and make a new link.

### Changed: `dbo.SurveyLaunch` (*existing*, `GSS-014`)

- Widen `CK_SurveyLaunch_Source` to accept `PublicLink` and `SsoLink`. Add both constants to `SurveyLaunchSources` (`src/GSS.Core/Models/SurveyLaunchRecord.cs`).
- No new column. A link launch stores the link's GUID in the *existing* `ApplicationId` column, and a save finds its link through the unique index on `dbo.SurveyShareLink.ApplicationId`.

The change is expand-only, so old pods keep working during a rolling deploy.

### Changed: `dbo.SurveyResponse` (one index)

The columns of `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` are not altered: the legacy GSS web app shares them. One index is added, because the *existing* indexes (`IX_SurveyResponse_SurveyId_IsDeleted`, `IX_SurveyResponse_SurveyId_EventId_IsDeleted`) cover neither `ApplicationId` nor `CreatedBy`:

```sql
CREATE NONCLUSTERED INDEX [IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy]
    ON [dbo].[SurveyResponse] ([SurveyId], [ApplicationId], [CreatedBy])
    WHERE [IsDeleted] = 0;
```

Every link query seeks it:

- **"My response"** (signed-in): `SurveyId = @s AND ApplicationId IN (the survey's signed-in link GUIDs) AND CreatedBy = @pid`. A survey has few links, so this is a handful of seeks.
- **Per-link count and cap**: `SurveyId = @s AND ApplicationId = @link`.

Earlier migrations (GSS-007, GSS-008) added indexes to legacy tables the same way. The legacy web app pays only the index upkeep on its own inserts.

A link response is written as follows:

| Column | Value |
| --- | --- |
| `ApplicationId` | The link's `ApplicationId`. It is never configured as a completion callback, so no host is ever called. There is no foreign key: the column also holds host application GUIDs. |
| `EventId`, `SurveyOccurrenceId`, `GeoLevelId`, `EntityId`, `DepartmentId`, `RoleId`, `PositionId` | null |
| `PersonId` | Signed-in: the MIS person (null when anonymous). Public: null. |
| `CreatedBy`, `LastUpdatedBy` | Signed-in: the MIS person. Public: `0`, which `SurveyRespondents.RespondentId` already reads as "unknown" (`src/GSS.Business/Helpers/SurveyRespondents.cs`). |

### Migration

Use one script, `yyyyMMdd-HHmmss-GSS-0NN-Survey-Share-Links.sql` (illustrative name; the ticket number is not yet assigned). Make it idempotent, add its hash to `KnownScripts`, and follow [dbup-migrations.md](../guides/dbup-migrations.md).

## Endpoints

All routes are under `api/v1`. `{token}` has a route constraint of exactly 22 base64url characters; `{launchKey}` is `guid`; `{linkId}` and `{assetId}` are `int:min(1)`.

### Managing links

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `GET surveys/{id}/share-links` | `SUR` View | 200, links with URL (token decrypted for this response only) and response count | 404 |
| `POST surveys/{id}/share-links` (`[Idempotent]`) | `SUR` Create | 201 | 400, 404, 409 (survey not published, or a question type the mode can't serve) |
| `PUT surveys/{id}/share-links/{linkId}` | `SUR` Update | 200 (label, dates, cap, active) | 400, 404 |
| `DELETE surveys/{id}/share-links/{linkId}` | `SUR` Delete | 204 (soft delete) | 404 |

### Opening a link (any visitor)

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `GET share-links/{token}` | none, anonymous, rate-limited | 200: survey name, `accessMode`, `state` (`Open`, `NotYetOpen`, `Closed`, `Full`) and the CAPTCHA site key for public links. No questions. | 404 (unknown, revoked, deleted, or survey not published) |

### Public links

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `POST share-links/{token}/public-launches` | none, anonymous, rate-limited, CAPTCHA | 200 `{ launchKey, expiresAt }` | 400 (CAPTCHA failed), 404 (unknown, or a signed-in link), 409 (`state` not `Open`), 503 (CAPTCHA service down) |
| `GET share-links/public-launches/{launchKey}/form` | none | 200, the survey to answer (*existing* `SurveyLaunchFormDto`) | 404 |
| `PUT share-links/public-launches/{launchKey}/response` | none, rate-limited | 200 `{ surveyResponseId }` | 400, 404, 409 (already submitted, closed or full) |
| `GET share-links/public-launches/{launchKey}/assets/{assetId}` | none | 200 image, 304 | 404 |

### Signed-in links

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `POST share-links/{token}/launches` | signed in only, no ASM module | 200 `{ launchKey, expiresAt, hasResponse }` | 401, 404 (unknown, or a public link), 409 (`state` not `Open` and the person has no response yet) |
| `GET share-links/launches/{launchKey}/form` | signed in, same person | 200, with the person's saved answers | 401, 404 |
| `PUT share-links/launches/{launchKey}/response` | signed in, same person | 200 `{ surveyResponseId }` | 400, 401, 404, 409 (survey unpublished, or closed/full for a new response) |
| `GET share-links/launches/{launchKey}/assets/{assetId}` | signed in, same person | 200 image, 304 | 401, 404 |

Each access mode gets its own controller, as the *existing* legacy entry does (`src/GSS.Api/Controllers/LegacySurveyEntryController.cs`). A launch is served only through the routes of its own source, which `SurveyLaunchAccess(Source, UserId)` already enforces. A public route never reads a signed-in launch, and the reverse also holds.

Launch creation is not `[Idempotent]`. The public route calls the CAPTCHA verifier, and an external HTTP call never runs inside a Unit of Work. A repeated signed-in call only makes another short-lived launch for the same response.

## Business Rules

### Decisions

| Question | Decision |
| --- | --- |
| Who may answer a signed-in link? | Any person with a valid SSO session. There is no department, position or ASM check. |
| One response per person? | Yes, per survey across all its signed-in links (per-person lock). |
| Where are link responses stored? | In the legacy response tables only, marked by the link's own `ApplicationId`. There is no separate link-response table. |
| Can a person edit after submitting? | Yes, while the survey stays published (`Survey.IsActive`). Once it is unpublished, the person can neither open nor save. |
| CAPTCHA on public links? | Yes, accepted, with the CSP change it needs. |
| MIS drop-down questions | Open; see [MIS Drop-Down Questions](#mis-drop-down-questions) and the recommendation there. |

### Order of checks

Every call through a token or launch checks, in order:
1. The link exists, is not deleted and is active.
2. The survey is published.
3. The access mode matches the route.

New responses (launch creation for a person without a response, and every public launch) also check `OpensAt`/`ClosesAt` and `MaxResponses`. Each failure answers as listed in [Endpoints](#endpoints).

The *existing* render read does not check that a survey is published, because Preview draws drafts. The link services must check `Survey.IsActive` themselves on every call.

### Creating and changing links

- The survey must be published, or the request is 409.
- `ClosesAt` must be later than `OpensAt` when both are set. `MaxResponses` must be at least 1.
- The token is generated by the server, never accepted from a request, and never changes. Creating a link stores its hash and its cipher, never the token itself (see [Token storage](#token-storage)). To replace a token, revoke the link and create a new one.
- The token appears only in the manager responses (create and list) and in the link itself. It is never logged.
- The survey's questions must suit the mode (see [MIS Drop-Down Questions](#mis-drop-down-questions)). This is checked again when a launch is created, because questions can change after the link is made.

### Signed-in links

- **Identity.** The person is the access token's `pid` (*existing*: the SSO handler maps it to `ClaimTypes.NameIdentifier`). Nothing in the URL or body names a person.
- **Launch.** The launch is written with `Source = SsoLink`, `UserId` and `PersonId` set to that person, `Mode = Respond`, and the link's `ApplicationId`. Its lifetime is two hours (configurable).
- **Lookup.** The person's response is the active `dbo.SurveyResponse` row of the survey with `CreatedBy` = the person and `ApplicationId` = any of the survey's signed-in links. If there are several, the lowest `SurveyResponseId` wins.
  - It matches on `CreatedBy`, not `PersonId`, because an anonymous response stores a null `PersonId` (*existing* rule in `SurveyLaunchService`) while `CreatedBy` always names the person. The lookup therefore works on anonymous surveys too.
  - Public responses have `CreatedBy = 0` and never match.
  - The *existing* `SurveyResponseLookup` is not used: it loads a response only when an event or occurrence is set (`NamesAResponse`), so with it every save would add a duplicate.
- **Save.** The save holds a transaction-owned application lock named `share-link-response:{surveyId}:{personId}` around the lookup and the write. The first save inserts the response with the link's `ApplicationId`. Later saves, through the same link or another signed-in link of the survey, update that response's answers and keep its original `ApplicationId`, so it stays counted under the link that first collected it.
- **No database uniqueness.** One response per person is guaranteed by the lock, because only this feature writes rows with a link's `ApplicationId`. There is no unique index: the legacy table holds other applications' rows, and link GUIDs are not known when the migration runs.
- **No callback log.** A link's `ApplicationId` never has a completion callback. The save skips the *existing* "no callback configured" log (EventId 3215) for link sources, which would otherwise be written on every save.
- **Closing.** `ClosesAt`, `MaxResponses` and a revoked link stop new responses only. A person who already answered may still change the answers through any active link while the survey is published.

### Public links

- **CAPTCHA.** Launch creation verifies the token server-side once per opening. The recommended provider is Cloudflare Turnstile.
  - The browser widget token goes in the request body.
  - gss-api posts it to the provider's `siteverify` endpoint with the secret and the client IP, through a typed HTTP client in Infrastructure (`HttpServiceBase`, `[ExternalHttpsUrl]`, HttpResilience.NET; never inside a Unit of Work).
  - The secret comes from an environment variable (`Captcha__SecretKey`), never a tracked file.
  - If the provider is unreachable, the API fails closed with 503.
- **One response per opening.** A public launch accepts exactly one save. The save inserts the response with the link's `ApplicationId`, then marks the launch used. A second save on that launch is 409. Without this, one solved CAPTCHA could post unlimited responses.
- **No response lock.** A public save always inserts and never looks anything up, so it takes no per-survey lock. The *existing* lock name for a response without an event or occurrence is the same for every save of a survey, which would queue a crowd scanning one QR code behind one lock. The exception is a link with `MaxResponses`: those saves take a per-link lock (`share-link-cap:{linkId}`) to count and insert atomically.
- **Lifetime.** A public launch lives 30 minutes (configurable). The *existing* cleanup in `src/GSS.Api/HostedServices/SurveyCompletionOutboxHostedService.cs` deletes expired launches.
- **Rate limiting.** Add two policies, `share-link-open` and `share-link-save`, partitioned per client IP, and list them in `ApiPipeline:RateLimiting:Policies` (`ConfigurationFileTests`). Starting values: 30 and 10 per minute. Tune them after watching real events: a venue on one NAT address shares one IP partition.

### Anonymity

The *existing* survey setting `SurveyAnonymousTypeId` (Yes, No, Optional) decides only whether managers see who answered. It does not decide whether sign-in is needed. The two settings combine as follows:

| Link mode | Anonymity | Stored person | Managers see |
| --- | --- | --- | --- |
| Signed-in | No | `PersonId` and `CreatedBy` | Name |
| Signed-in | Optional | `PersonId` null when the respondent ticks anonymous; `CreatedBy` always set | Name, or no one |
| Signed-in | Yes | `PersonId` null; `CreatedBy` set | No one |
| Public | any | null, `CreatedBy = 0` | No one |

Anonymity hides the name from managers in results, browse and export. It is not anonymity from the database: `CreatedBy` (*existing* behavior of launches) still names the person, and the "my response" lookup relies on it. The anonymous checkbox text must say "your name is not shown to the survey's managers", not "anonymous".

### MIS Drop-Down Questions

Five question types do not carry their own answer options. Their choices are computed from MIS when the form opens, by the *existing* `src/GSS.Business/Services/SurveyExternalOptionsService.cs`, which mirrors the old MVC form:

| Question type | Choices | Depends on |
| --- | --- | --- |
| Region Drop Down | Regions the respondent's position looks after: assigned at region level, or the regions under an assigned division | The respondent's MIS **position** (`PositionId`) |
| Center Drop Down | Centers (and Hari Mandirs) the position looks after, including those under its regions | Position |
| Zone Drop Down | Zones (Parasabhas) the position looks after, including those under its regions and centers | Position |
| KathaSevak Drop Down | Names and MIS person IDs of people holding the configured `SurveyDropDowns:KathaSevakRoleName` role at those centers | Position and its departments |
| Pujya Saint Name Drop Down | The MIS person list `SurveyDropDowns:PujyaSaintListCode`, the same for everyone, cached 12 hours | Nothing about the respondent |

They exist for karyakar reporting: "which of *my* centers is this report about". EMS and ERS launches carry a position; share links do not:
- A **public** respondent has no identity at all.
- A **signed-in** respondent is known only as a person. A person may hold several positions or none, and the respondent route deliberately skips position selection.

With no position, the code returns an empty list for the first four types (`BuildAsync` returns `[]` when the position has no assigned entities). The question renders as an empty drop-down. If it is required, the form can never be submitted.

Risks if allowed as-is:
- **Broken form** (all modes): Region, Center, Zone and KathaSevak always render empty.
- **Data exposure** (public): Pujya Saint Name returns real names and MIS person IDs to anyone with the link, with no sign-in. It is cached, so it adds no MIS load, but it publishes an MIS list to the internet. KathaSevak would publish names and person IDs of volunteers, if a position were ever supplied.
- **MIS load** is small: without a position nothing but the cached saint list is fetched.

Recommendation:

| Question type | Signed-in link | Public link |
| --- | --- | --- |
| Region, Center, Zone, KathaSevak | Refuse (409 naming the questions) | Refuse |
| Pujya Saint Name | Allow | Refuse, unless the owners confirm the list may be public |

Region, Center and Zone could later work on signed-in links by asking the person to pick a position. That reintroduces MIS position lookups for every respondent, so leave it out until a survey needs it. A survey meant for a QR code should use ordinary drop-downs with fixed options instead.

## Authorization and Department Scoping

- Managing links uses module `SUR` (`ModuleCode.Surveys`) with the survey's department in the caller's scope. A survey outside the scope answers 404, as every survey-scoped controller does (`SurveyScopedControllerBase`).
- Respondent routes have no ASM check and no department scope.
  - Signed-in routes need only the SSO bearer, through the *existing* authentication fallback, with no `[AsmAuthorize]` and no `[RequiresCallerHeaders]`.
  - Public routes are `[AllowAnonymous]`.
- In gss-ui, the `/f/:token` route sits outside the shell with no `positionGuard`.
- **The SSO callback must change.** Today the callback page always loads ASM access after sign-in. A person without a GSS position is sent to `/access-denied?reason=no-access` (*existing*, `gss-ui/src/app/features/auth/callback/sso-callback.page.ts`). When the return URL is a respondent route (`/f/...`), the callback must skip loading access and go straight back. Without this change, most members can never open a signed-in link.

## Request and Response Examples

Illustrative values.

Create a signed-in link:

```http
POST /api/v1/surveys/12/share-links
Idempotency-Key: 6f1d2c1e-share-link-1
Content-Type: application/json

{ "accessMode": "Sso", "label": "Sabha hall QR", "opensAt": null, "closesAt": "2027-01-31T18:00:00Z", "maxResponses": null }
```

```json
{
  "succeeded": true,
  "message": "Share link created successfully",
  "data": {
    "shareLinkId": 7,
    "accessMode": "Sso",
    "label": "Sabha hall QR",
    "url": "https://gss.example.org/f/q3Vx9yQm1b0r8Z2kD4nW7t",
    "closesAt": "2027-01-31T18:00:00Z",
    "maxResponses": null,
    "responseCount": 0,
    "isActive": true
  },
  "errors": null
}
```

Open a public link:

```http
POST /api/v1/share-links/q3Vx9yQm1b0r8Z2kD4nW7t/public-launches
Content-Type: application/json

{ "captchaToken": "0.Zx…" }
```

```json
{ "succeeded": true, "message": "Survey opened successfully", "data": { "launchKey": "3b0c…", "expiresAt": "2026-12-11T10:30:00Z" }, "errors": null }
```

## Code Map

Proposed files are named relative to each project. Existing files to reuse are listed with full paths.

| Layer | Proposed | Reuse (*existing*) |
| --- | --- | --- |
| Core | `Entities/SurveyShareLink.cs`; `Interfaces/ISurveyShareLinkRepository.cs`; `Interfaces/Services/ICaptchaVerifier.cs` | `src/GSS.Core/Models/SurveyLaunchRecord.cs` (add sources), `src/GSS.Core/Models/SurveyResponseRecord.cs` |
| Util | `Models/ShareLinkOptions.cs` (`TokenKeys`, `TokenKeyVersion`, launch lifetimes; validated at startup) | `src/GSS.Util/Models/LegacySurveyEntryOptions.cs` (AES key validation pattern) |
| Business | `Services/SurveyShareLinkService.cs` (manage), `Services/ShareLinkLaunchService.cs` (open, lookup, save), `Helpers/ShareLinkTokens.cs` (generate, parse, hash), `Services/ShareLinkTokenProtector.cs` (AES-GCM encrypt and decrypt, key versions, re-encryption pass), DTOs and validators | `src/GSS.Business/Services/SurveyLaunchService.cs` (form, answer checks, save), `src/GSS.Business/Services/SurveyExternalOptionsService.cs`, `src/GSS.Business/Models/SurveyLaunchAccess.cs` |
| Infrastructure | `Repositories/SurveyShareLinkRepository.cs`, `Services/External/TurnstileCaptchaVerifier.cs`, migration script | `src/GSS.Infrastructure/Repositories/SurveyLaunchRepository.cs`, `src/GSS.Infrastructure/Repositories/SurveyResponseRepository.cs` (add the "my response" lookup and the per-link count) |
| Api | `Controllers/SurveyShareLinkController.cs` (manage), `Controllers/PublicShareLinkController.cs`, `Controllers/SignedInShareLinkController.cs`, rate-limit policies, `ShareLinks` and `Captcha` options | `src/GSS.Api/Controllers/LegacySurveyEntryController.cs` (pattern), `src/GSS.Api/appsettings.json` |
| gss-ui | `/f/:token` page; a Share step in the survey wizard (links, QR as PNG/SVG, copy, revoke); `_redirects` entry `/f/* /index.html 200`; a `/f/*` block in `_headers` | `gss-ui/src/app/features/surveys/hosted/hosted-survey.component.ts`, `gss-ui/src/app/features/surveys/data/survey-launch.model.ts` |

gss-ui `_headers` block for `/f/*`:
- `Cache-Control: no-store`.
- `Referrer-Policy: no-referrer`.
- A CSP that adds the CAPTCHA origin (`https://challenges.cloudflare.com`) to `script-src` and `frame-src`.

The global CSP sets `require-trusted-types-for 'script'`. Spike Turnstile under it before committing to the provider.

There is no QR library in gss-ui today. Add one that renders on the client, so the token never goes to a third-party QR service.

## Testing

Planned tests:

- **Unit (`GSS.UnitTests`)**:
  - Link service rules: published survey, dates, cap, question types per mode.
  - Tokens: 16 bytes from `RandomNumberGenerator`; a token that is not 22 base64url characters is 404 without a query; the stored hash is SHA-256 of the raw bytes; no token or token hash appears in a log message.
  - Token protector: encrypt then decrypt round-trips; a cipher moved to another link ID or key version fails; a rotation pass leaves the token unchanged; options validation fails for a missing current key or a key that is not 32 bytes.
  - Launch service: mode and route mismatch answers 404; signed-in lookup by person; public launch consumed after one save; anonymity table above.
  - CAPTCHA failure and outage mapping.
  - Controllers: route constraints, `[AllowAnonymous]` only on public routes.
- **Integration (`GSS.IntegrationTests`)**:
  - Repository and migration.
  - Two concurrent first saves by one person: one response, the second save updates it.
  - "My response" is found on an anonymous survey (`PersonId` null, `CreatedBy` set), through a second signed-in link of the same survey, and never matches a public response or a host app's response.
  - An edit through another link keeps the response's original `ApplicationId`; per-link counts count it once.
  - The new `dbo.SurveyResponse` index is used by the lookup and the count (no scan of the survey's rows).
  - Cap under concurrent public saves.
  - A response written through a link appears in results, browse and export.
  - Unpublishing blocks a signed-in edit.
  - `SchemaDesignIntegrationTests` passes for the new table (no heap, every foreign key indexed, `datetime2`).
- **Architecture**:
  - `MigrationScriptTests.KnownScripts` entry.
  - `ConfigurationFileTests` for the new rate-limit policies.
  - `RouteConstraintTests`.
- **gss-ui**:
  - Callback skips loading access for `/f/...`.
  - The `/f/:token` page for each `state` and each mode.
  - Share step and QR output.

## Known Limits

- **Token-key custody.** Token storage protects links from a database-only leak. Anyone holding both the database and `ShareLinks:TokenKeys` can recover every token. Losing every key keeps links working but stops managers from seeing their URLs. Keep the keys in the deployment's secret store, with a backup.
- **Links are never hard-deleted.** Responses point at their link only through `ApplicationId`, with no foreign key. Deleting a link row would turn its responses into unattributed rows and drop them from the signed-in lookup, letting the person answer again. Deletion stays a soft delete.
- **One response per person rests on the lock.** A row written outside this feature (manual SQL, the legacy web app) with a link's `ApplicationId` could break it. The lookup then takes the lowest `SurveyResponseId`.
- **`ApplicationId` has two meanings.** It already names the host application that opened a response. It now also names the share link. Reports or data dumps that group by `ApplicationId` will show one group per link.
- **Token in logs.** The token travels in the URL path. Static-host access logs, API request logs and OpenTelemetry `url.path` will record it unless redacted. Confirm what ApiPipeline.NET and OpenTelemetry.NET record, and add redaction for `share-links/{token}` before go-live.
- **A public link is public.** Once printed, anyone can answer. CAPTCHA, rate limits, caps and dates limit abuse; they do not stop a determined person from submitting many times by solving many CAPTCHAs.
- **No duplicate control on public links.** There is no reliable one-per-person rule without identity. A cookie hint is easy to clear and is not proposed.
- **CAPTCHA provider.** Choosing Turnstile adds a third-party dependency to every public opening, and an outage closes public forms (fail closed). The trusted-types compatibility still needs a spike.
- **MIS drop-downs.** The recommended refusal is not yet confirmed by the survey owners; see [MIS Drop-Down Questions](#mis-drop-down-questions).
- **Assignment types.** Link responses carry no event or occurrence, so they never count towards EMS event status or Karyakar Report occurrence due dates. Confirm whether links should be allowed only for assignment type `Others`, or for every type.
- **Public responses on a named survey.** A public link on a survey whose anonymity is No still produces nameless responses. The manager UI should label them "Public link".
- **No prefill or hidden fields (B7), no autosave or drafts (H5, I2), no email receipt (I1).** Signed-in edits cover "fix my answers" only while the survey is published.
- **Rate-limit partitions are per pod and per IP.** A crowd behind one NAT shares one partition. Values need tuning against real events.

## References

- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md): gaps B1–B5, H1, H3, H4, H7
- [survey-host-embedding.md](../architecture/survey-host-embedding.md): launch building blocks and host launches
- [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md): the anonymous legacy entry this design does not reuse
- [sso-authentication.md](../architecture/sso-authentication.md): SSO session, `pid`
- [asm-authorization.md](../architecture/asm-authorization.md): module checks for managing links
- [idempotency-analysis.md](../architecture/idempotency-analysis.md): `[Idempotent]` on link creation
- [survey-responses-feature.md](survey-responses-feature.md): anonymity in browse
- [survey-render-feature.md](survey-render-feature.md): the render read behind the form
- [dbup-migrations.md](../guides/dbup-migrations.md)
- [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)
- [Cloudflare Turnstile server-side validation](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/)
