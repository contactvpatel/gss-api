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

**Status: built in gss-api (migrations `GSS-024` and `GSS-025`); the gss-ui pages are built in the separate gss-ui repository (branch `feat/survey-share-links`).** Facts below were verified against branch `worktree-survey-share-links` on 2026-12-11 and against gss-ui at the commit that built the pages. gss-ui paths are relative to its `src/app/`, except `public/`. Not yet exercised: a live run of the two against each other, the print preview of the QR dialog, and a real Turnstile widget with a production site key (see the gss-ui README for its manual checks).

A share link lets GSS collect answers itself, without EMS or ERS hosting the survey. A survey manager creates one or more links for a published survey. Each link is an unguessable URL, `https://<gss-ui>/f/{token}`, which can also be printed as a QR code. A link has one of two access modes:

- **Signed-in (`Sso`)**: the respondent signs in with BAPS SSO first. GSS knows the MIS person from the access token, keeps one response per person, and lets the person change it while the survey stays published.
- **Public (`Public`)**: anyone holding the link answers without signing in, after a CAPTCHA. Each opening of the form gives one new, unnamed response.

Links add one new table, `dbo.SurveyShareLink`. Each link has its own `ApplicationId` GUID, which every response collected through it carries, so no second table is needed to know which link produced a response. Answers are saved into the legacy `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` tables through the launch building blocks (`dbo.SurveyLaunch`, `SurveyLaunchService`), so results, browse and export show them with no change. This closes gaps B1, B2, B3 and B5, and parts of H1, H3, H4 and H7, in [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md).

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
| `OpensAt`, `ClosesAt` | `datetime2(3)` null | UTC. They bound new responses (H1). `ClosesAt` must be later than `OpensAt` when both are set. |
| `MaxResponses` | `int` null | Cap on this link's responses (H7). Null means no cap: the link takes responses until it closes, is revoked, or the survey is unpublished. When set, at least 1. Edits by signed-in respondents who already answered never count against it; the count is the link's active responses (`ApplicationId` = the link). |
| `IsActive` | `bit` not null | False means revoked: nothing opens through the link any more, and a launch already made through it stops working (every call re-checks the link). |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | | `EntityBase` audit columns. |

#### Token storage

The token is never stored in plain text. The database alone, whether a backup, a restored copy, a replica, or the legacy GSS web app that shares it, cannot open any link.

- **Token.** 16 bytes (128 bits) from `RandomNumberGenerator`, written as 22 base64url characters without padding. 128 bits cannot be guessed, least of all behind rate limits. It is also shorter than 256 bits, so the printed QR code is smaller and scans more reliably.
- **Lookup.** The API decodes the 22 characters (anything else is 404 without a query), hashes the 16 bytes with SHA-256 and seeks `TokenHash`. No salt or slow hash is needed: the input is random, not a password, so it cannot be brute-forced. There is no string comparison and no collation question.
- **Re-display.** Managers need the URL again to reprint a QR code, so the token is also kept encrypted with AES-256-GCM (`AesGcm`).
  - The key is `ShareLinks:TokenKeys:{version}` (Base64 of 32 bytes), supplied only through environment variables (`ShareLinks__TokenKeys__1`). Locally it comes from the git-ignored `.env`, see [local-secrets.md](../guides/local-secrets.md). A tracked file never holds a key.
  - `ShareLinks:TokenKeyVersion` names the key new links use. It must be at least 1: version 0 is what a new link's placeholder cipher carries until the same transaction replaces it.
  - The associated data is the link ID and key version, so a cipher copied onto another row fails to decrypt.
  - Only the manager routes decrypt. Respondent routes only hash.
- **Startup validation.** A missing current key, a key that is not 32 bytes, or a version without a key fails startup naming the key (`IValidatableObject`, as the `src/GSS.Util/Models/LegacySurveyEntryOptions.cs` checks its AES key).
- **Key rotation.**
  1. Add the new version and make it current.
  2. `ShareLinkTokenRotationHostedService` (`src/GSS.Api/HostedServices`) re-encrypts every row on an older key version (`TokenKeyVersion < current`; versions only grow, so a row on a newer version belongs to a pod still rolling out) with the current key. It runs once after startup (`ApplicationStarted`, so migrations are done) and then every `ShareLinks:TokenRotationInterval` (default 1 hour, validated between 1 minute and 1 day), on every pod. It reads rows in batches of 100 by link ID (a cursor, so a row it cannot open is not read again), opens each with its stored version, protects it again with the current key and writes the new cipher and version, guarded by `AND [TokenKeyVersion] = <the version it read>`: a pod that rotated the row first makes this write a no-op, which is not an error and not counted. The token and every printed QR code stay the same. The write leaves the audit columns alone: the pass has no signed-in user and re-encrypting is not an edit.
  3. Remove the old key once no row uses its version (`SELECT COUNT(*) FROM dbo.SurveyShareLink WHERE TokenKeyVersion < <current>` is zero; deleted rows are not rotated, so they may still name an old version and no longer matter).

  A failed pass is logged at Error and retried by the next one; the loop never stops the host. A row whose key is already gone is skipped, and every pass (the first one runs at startup) logs one Warning per such key version with the number of rows (event 2213), never one per row and never the token; a row whose key is configured but whose cipher is invalid is logged per row (event 2212) with the link ID and version only. It still opens for respondents (the hash is enough). Only its URL can no longer be shown to managers; revoke it and make a new link.

### Changed: `dbo.SurveyLaunch` (from `GSS-014`)

- `CK_SurveyLaunch_Source` is widened to accept `PublicLink` and `SsoLink`. Both constants are in `SurveyLaunchSources` (`src/GSS.Core/Models/SurveyLaunchRecord.cs`).
- New column `ConsumedAt datetime2(3) NULL`: when a public launch saved its one response, null until then. Old pods list explicit columns and ignore it.
- A link launch stores the link's GUID in the existing `ApplicationId` column, and a save finds its link through the unique index on `dbo.SurveyShareLink.ApplicationId`.

The change is expand-only, so old pods keep working during a rolling deploy.

### Changed: `dbo.SurveyResponse` (one index, migration `GSS-025`)

The columns of `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` are not altered: the legacy GSS web app shares them. One index is added, because the existing indexes (`IX_SurveyResponse_SurveyId_IsDeleted`, `IX_SurveyResponse_SurveyId_EventId_IsDeleted`) cover neither `ApplicationId` nor `CreatedBy`:

```sql
CREATE NONCLUSTERED INDEX [IX_SurveyResponse_SurveyId_ApplicationId_CreatedBy]
    ON [dbo].[SurveyResponse] ([SurveyId], [ApplicationId], [CreatedBy])
    WHERE [IsDeleted] = 0
    WITH (ONLINE = ON, RESUMABLE = ON);   -- only where the edition allows it, see below
```

`dbo.SurveyResponse` is a legacy table that already holds data in production, so the index is built by its own `-NoTransaction` script (`20261211-110000-GSS-025-SurveyResponse-ShareLink-Index-NoTransaction.sql`, guarded `IF NOT EXISTS`), not inside `GSS-024`. The script builds it `ONLINE = ON, RESUMABLE = ON` on Enterprise, Developer (SQL Server 2019 and later) and Azure SQL, as dynamic SQL because SQL Server checks the edition when a statement compiles; on Standard, Express and older servers (the Compose and local containers are Express) it falls back to a plain offline build. `GSS-024` first built this index offline. It had not been released, so the index was removed from `GSS-024` and its recorded hash in `KnownScripts` changed (the one allowed edit of an applied script); a database that already ran the old `GSS-024` keeps its index and `GSS-025` sees it and does nothing.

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

Two scripts. `20261211-100000-GSS-024-Survey-Share-Links.sql` creates the table and its indexes (unique `TokenHash`, unique `ApplicationId`, `SurveyId`, and a filtered `TokenKeyVersion` index for the rotation pass), widens the source check, and adds `ConsumedAt`; `GSS-025` adds the `dbo.SurveyResponse` index. Both are idempotent, expand-only (old pods keep working) and listed in `KnownScripts`; see [dbup-migrations.md](../guides/dbup-migrations.md).

## Endpoints

All routes are under `api/v1`. `{token}` has a route constraint of exactly 22 base64url characters; `{launchKey}` is `guid`; `{linkId}` and `{assetId}` are `int:min(1)`.

An anonymous `GET` or `POST` under `share-links/` that matches none of the routes below (a malformed token above all) is answered by a catch-all in `PublicShareLinkController` with the same 404 `Response<ApiError>` envelope as an unknown link ("Share link not found"; it never repeats the input). Constrained and literal routes outrank a catch-all, so it shadows no real route. Without it the authentication fallback would answer such a caller 401. A signed-in caller reaches it too (the route is anonymous-allowed).

### Managing links

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `GET surveys/{id}/share-links` | `SURLINK` Access | 200, links with URL (token decrypted for this response only) and response count | 404 |
| `POST surveys/{id}/share-links` (`[Idempotent]`) | `SURLINK` Access | 201. The response has `url: null` (the OpenAPI text says the address appears in the survey's later lists, not in this response): the idempotency store keeps a 2xx body for 24 hours and the token must never be stored in plain text, so the address is read from `GET surveys/{id}/share-links`. | 400, 404, 409 (survey not published, or a question type the mode can't serve) |
| `PUT surveys/{id}/share-links/{linkId}` | `SURLINK` Access | 200. A full replace of the editable fields: `label`, `opensAt`, `closesAt`, `maxResponses` (null clears the cap) and `isActive` (required). A field left out is cleared, not kept. | 400, 404 |
| `DELETE surveys/{id}/share-links/{linkId}` | `SURLINK` Access | 204 (soft delete) | 404 |

### Opening a link (any visitor)

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `GET share-links/{token}` | none, anonymous, rate-limited (`share-link-open`) | 200: survey name, `accessMode`, `state` (`Open`, `NotYetOpen`, `Closed`, `Full`) and the CAPTCHA site key for public links. No questions. | 404 (unknown, revoked, deleted, or survey not published) |

### Public links

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `POST share-links/{token}/public-launches` | none, anonymous, rate-limited (`share-link-open`), CAPTCHA | 200 `{ launchKey, expiresAt }` | 400 (CAPTCHA failed), 404 (unknown, or a signed-in link), 409 (`state` not `Open`), 503 (CAPTCHA service down) |
| `GET share-links/public-launches/{launchKey}/form` | none | 200, the survey to answer (`SurveyLaunchFormDto`) | 404 |
| `PUT share-links/public-launches/{launchKey}/response` | none, rate-limited (`share-link-save`) | 200 `{ surveyResponseId }` | 400, 404, 409 (already submitted, closed or full, survey unpublished), 503 (a save lock wait ran out) |
| `GET share-links/public-launches/{launchKey}/assets/{assetId}` | none | 200 image, 304 | 404 |

### Signed-in links

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `POST share-links/{token}/launches` | signed in only, no ASM module | 200 `{ launchKey, expiresAt, hasResponse }` | 401, 404 (unknown, or a public link), 409 (`state` not `Open` and the person has no response yet) |
| `GET share-links/launches/{launchKey}/form` | signed in, same person | 200, with the person's saved answers | 401, 404 |
| `PUT share-links/launches/{launchKey}/response` | signed in, same person, rate-limited (`share-link-save`) | 200 `{ surveyResponseId }` | 400, 401, 404, 409 (survey unpublished, or closed/full for a new response), 503 (a save lock wait ran out) |
| `GET share-links/launches/{launchKey}/assets/{assetId}` | signed in, same person | 200 image, 304 | 401, 404 |

Each access mode gets its own controller, as the legacy entry does (`src/GSS.Api/Controllers/LegacySurveyEntryController.cs`). A launch is served only through the routes of its own source, which `SurveyLaunchAccess(Source, UserId)` enforces. A public route never reads a signed-in launch, and the reverse also holds.

Launch creation is not `[Idempotent]`. The public route calls the CAPTCHA verifier, and an external HTTP call never runs inside a Unit of Work. A repeated signed-in call only makes another short-lived launch for the same response.

## Business Rules

### Decisions

| Question | Decision |
| --- | --- |
| Who may answer a signed-in link? | Any person with a valid SSO session. There is no department, position or ASM check. |
| One response per person? | Yes, per survey across all its signed-in links (per-person lock). |
| Where are link responses stored? | In the legacy response tables only, marked by the link's own `ApplicationId`. There is no separate link-response table. |
| Can a person edit after submitting? | Yes, while the survey stays published (`Survey.IsActive`). Once it is unpublished, the person can neither open nor save. |
| CAPTCHA on public links? | Yes: Cloudflare Turnstile, with the CSP change it needs in gss-ui. |
| MIS drop-down questions | Refused as built (409 naming the questions); see [MIS Drop-Down Questions](#mis-drop-down-questions). |

### Order of checks

Every call through a token or launch checks, in order:
1. The link exists, is not deleted and is active.
2. The survey is published.
3. The access mode matches the route.

New responses (launch creation for a person without a response, and every public launch) also check `OpensAt`/`ClosesAt` and `MaxResponses`. Each failure answers as listed in [Endpoints](#endpoints).

A response saved through a share link (public and signed-in) must also satisfy `ShareLinkAnswerRules`, checked after the legacy answer checks and before any transaction (400, nothing consumed, no cap slot taken):

- **Something answered.** At least one answer with an option or a non-blank value. The page sends `"0"` for an unrated Rating Star and `"false"` for an unticked Single Checkbox, never null; neither counts as an answer (a mandatory check box needs `true`, a mandatory rating 1 or more), so a submission of only untouched ratings and boxes is blank. `{"answers": []}` is refused with "Answer at least one question before submitting.", so an empty submission cannot use up a `MaxResponses` slot or a public launch.
- **Required questions.** Every question with `IsMandatory` is answered, and the message names the missing ones. Field rules are decided in the browser and the server does not evaluate them, so a question that an active rule targets (an action or an effect) is not held to `IsMandatory`, and a survey with an active branch (skip or end) is not checked for required answers at all, since the respondent may never reach a question. Other launches (legacy URL, host launches) keep the old behavior: required answers are only logged.
- **Option IDs.** Text, text area, date, time, multiple check box, ranking and the MIS drop-down questions store their answer in the value, so a `responseId` on them is refused ("Question N takes no option."): without it an anonymous caller could write any number into `dbo.SurveyResponseAnswer.ResponseId`, which has no foreign key. A single check box may name one of its own options and a rating a symbol number from 1 to its symbol count. The stricter rule is limited to share-link launches; legacy and host launches still accept whatever `responseId` the page sent for those types.

The form of a public launch that already saved its response answers 404 (the launch is spent), like an expired one. Its images stay available until the launch expires (as long as the link is active and the survey published), because the thank-you page loads them after the save.

The render read does not check that a survey is published, because Preview draws drafts. The link services check `Survey.IsActive` themselves on every call.

A save re-checks everything the launch was opened under, because a launch outlives the moment it was made: the link must still be active and of the launch's mode, and the survey still published (else 409 for a published check, 404 for a missing or revoked link). For a new response (a public save, or a signed-in person's first) the link's dates are judged again against the current time (on the link loaded at the start of the save) and the link's response count is read again inside the save's transaction. A capped link (`MaxResponses` set) takes the application lock `share-link-cap:{linkId}` right before it counts and inserts, so two saves cannot both take its last place; an uncapped link takes no lock. Everything that does not need the lock happens before it: the link, survey and question checks, answer validation, the public link's date check (before any transaction) and consuming a public launch. The lock is transaction-owned, so it lasts until the commit (the response insert and the answer batch); saves of one capped link therefore run one after the other, each for a few statements, and a signed-in save takes the person lock first and the cap lock second (the order never reverses). Expect a capped link to take roughly the commit time of one save per response; an uncapped link is not serialized at all.

### Creating and changing links

- The survey must be published, or the request is 409.
- `ClosesAt` must be later than `OpensAt` when both are set. `MaxResponses` must be at least 1.
- The token is generated by the server, never accepted from a request, and never changes. Creating a link stores its hash and its cipher, never the token itself (see [Token storage](#token-storage)). To replace a token, revoke the link and create a new one.
- The token appears only in the list response (as the decrypted `url`) and in the link itself, never in the create response (see [Endpoints](#managing-links)), and application logs never carry it.
- The survey's questions must suit the mode (see [MIS Drop-Down Questions](#mis-drop-down-questions)), else 409. This is checked again whenever a launch is opened, because questions can change after the link is made.
- `PUT` replaces all editable fields (see [Endpoints](#managing-links)); the access mode never changes.

### Signed-in links

- **Identity.** The person is the access token's `pid` (the SSO handler maps it to `ClaimTypes.NameIdentifier`). Nothing in the URL or body names a person.
- **Launch.** The launch is written with `Source = SsoLink`, `UserId` and `PersonId` set to that person, `Mode = Respond`, and the link's `ApplicationId`. Its lifetime is two hours (configurable).
- **Lookup.** The person's response is the active `dbo.SurveyResponse` row of the survey with `CreatedBy` = the person and `ApplicationId` = any signed-in link the survey ever had, **revoked and soft-deleted links included** (`GetSsoApplicationIdsAsync`; used only for this lookup, never to decide whether a link opens). A person's response therefore survives its link being revoked or deleted: they cannot answer a second time through another link, and can still change it. If there are several, the lowest `SurveyResponseId` wins.
  - It matches on `CreatedBy`, not `PersonId`, because an anonymous response stores a null `PersonId` while `CreatedBy` always names the person. The lookup therefore works on anonymous surveys too.
  - Public responses have `CreatedBy = 0` and never match. A person ID is always positive.
  - `SurveyResponseLookup` is not used: it loads a response only when an event or occurrence is set (`NamesAResponse`), so with it every save would add a duplicate.
- **Save.** The save holds a transaction-owned application lock named `share-link-response:{surveyId}:{personId}` around the lookup and the write. A wait for it that runs out (10 seconds) is a database timeout: 503, not a 500. The first save inserts the response with the link's `ApplicationId`. Later saves, through the same link or another signed-in link of the survey, update that response's answers and keep its original `ApplicationId`, so it stays counted under the link that first collected it.
- **No database uniqueness.** One response per person is guaranteed by the lock, because only this feature writes rows with a link's `ApplicationId`. There is no unique index: the legacy table holds other applications' rows, and link GUIDs are not known when the migration runs.
- **No callback log.** A link's `ApplicationId` never has a completion callback. The save skips the "no callback configured" log (EventId 3215) for link sources, which would otherwise be written on every save.
- **Closing.** `ClosesAt`, `MaxResponses` and a revoked link stop new responses only. A person who already answered may still change the answers through any active link while the survey is published.

### Public links

- **CAPTCHA.** Launch creation verifies the token server-side once per opening, after the link is known to take a response and before anything is written. The provider is Cloudflare Turnstile.
  - The browser widget token goes in the request body (`captchaToken`).
  - `TurnstileCaptchaService` (Infrastructure, implements Core's `ICaptchaVerifier`; `HttpServiceBase`, `[ExternalHttpsUrl]`, HttpResilience.NET, never inside a Unit of Work) posts the secret, the token and the client IP to `Captcha:VerifyUrl`. POSTs are not retried: a Turnstile token is single-use. The client has its own short timeout, `HttpResilience:Clients:TurnstileCaptchaService` (3 seconds in total, 2 seconds per attempt, 1 second to connect), so a slow provider holds a request for 3 seconds, not the 20 second default; a timeout is a 503.
  - Only `success: true` passes. A refused token (for example `invalid-input-response`, `timeout-or-duplicate`) is 400. Anything that is not a verdict on the token is unavailable and fails closed with 503 (logged at Error when our own secret was refused or the provider failed, at Warning when it was unreachable): no answer, a non-2xx answer, a timeout, an unreadable body, and the error codes `missing-input-secret`, `invalid-input-secret` and `internal-error` (our own secret is wrong or the provider failed). Neither the secret nor the token is logged.
  - The secret comes from an environment variable (`Captcha__SecretKey`), never a tracked file. `Captcha:SiteKey` and `Captcha:SecretKey` are `[Required]` and validated at startup **in every environment** (see the release note under [Known Limits](#known-limits)).
  - The `hostname` and `action` Turnstile returns are not checked (see [Known Limits](#known-limits)).
- **One response per opening.** A public launch accepts exactly one save. Inside the save's transaction `TryConsumeAsync` runs one `UPDATE ... SET ConsumedAt` that matches only a launch of source `PublicLink` that is not yet consumed and not expired; the first save to mark it wins and a second is 409. A failed save rolls the transaction back and leaves the launch unused. Without this, one solved CAPTCHA could post unlimited responses.
- **No response lock.** A public save always inserts and never looks anything up, so it takes no per-survey lock. The lock name for a response without an event or occurrence is the same for every save of a survey, which would queue a crowd scanning one QR code behind one lock. The exception is a link with `MaxResponses`: those saves take the per-link lock `share-link-cap:{linkId}` to count and insert atomically.
- **Lifetime.** A public launch lives 2 hours (`ShareLinks:PublicLaunchLifetime`, long enough to read and fill in a long form after the CAPTCHA, since a launch holds no data until it is saved), a signed-in one 2 hours (`SignedInLaunchLifetime`), both between 5 minutes and 2 days. The cleanup in `SurveyCompletionOutboxHostedService` deletes launches past `ExpiresAt` whatever their source, so it needed no change.
- **Rate limiting.** Two policies, `share-link-open` (120 per minute) and `share-link-save` (60 per minute), are listed in `ApiPipeline:RateLimiting:Policies` (`ConfigurationFileTests` checks the names and that the limits leave room for a crowd). Every share-link action carries one: `share-link-open` the link info, the public and signed-in opening, the form reads and the image downloads (and the anonymous catch-all); `share-link-save` both save routes. Partitions: a signed-in request is keyed per person (authentication runs before rate limiting); an anonymous request on a route that carries a launch key (public form, image and save) is keyed per launch key by `Api/RateLimiting/LaunchKeyPartitionKeyResolver`, because one QR code sends a whole crowd through one NAT address and the launch key is what a single respondent holds; the link info and public opening routes carry only the token, so they stay per client IP. A request with no valid launch key falls back to the IP, so inventing keys gains nothing (the pipeline caps identity partitions). The `global` policy (100 per minute per IP, on every endpoint) still applies on top and is not partitioned by launch key: a venue where more than about 25 people open the same link in one minute from one address (about four requests each) reaches it. Raise `global` if events that size are expected. Counters are per pod.

### Anonymity

The survey setting `SurveyAnonymousTypeId` (Yes, No, Optional) decides only whether managers see who answered. It does not decide whether sign-in is needed. The two settings combine as follows:

| Link mode | Anonymity | Stored person | Managers see |
| --- | --- | --- | --- |
| Signed-in | No | `PersonId` and `CreatedBy` | Name |
| Signed-in | Optional | `PersonId` null when the respondent ticks anonymous; `CreatedBy` always set | Name, or no one |
| Signed-in | Yes | `PersonId` null; `CreatedBy` set | No one |
| Public | any | null, `CreatedBy = 0` | No one |

Anonymity hides the name from managers in results, browse and export. It is not anonymity from the database: `CreatedBy` (as for every launch) still names the person, and the "my response" lookup relies on it. The anonymous checkbox text must say "your name is not shown to the survey's managers", not "anonymous".

### MIS Drop-Down Questions

Five question types do not carry their own answer options. Their choices are computed from MIS when the form opens, by `src/GSS.Business/Services/SurveyExternalOptionsService.cs`, which mirrors the old MVC form:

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

Risks if these were allowed:
- **Broken form** (all modes): Region, Center, Zone and KathaSevak always render empty.
- **Data exposure** (public): Pujya Saint Name returns real names and MIS person IDs to anyone with the link, with no sign-in. It is cached, so it adds no MIS load, but it publishes an MIS list to the internet. KathaSevak would publish names and person IDs of volunteers, if a position were ever supplied.
- **MIS load** is small: without a position nothing but the cached saint list is fetched.

As built (`ShareLinkQuestionRules`), a link whose survey holds a blocked question is refused with a 409 that names the questions, when the link is created, whenever a launch is opened, and again when a response is saved (a launch minted before a blocking question was added saves nothing through it: 409 with the same wording; an edit does not re-run the check):

| Question type | Signed-in link | Public link |
| --- | --- | --- |
| Region, Center, Zone, KathaSevak | Refused | Refused |
| Pujya Saint Name | Allowed | Refused, until the owners confirm the list may be public |

Region, Center and Zone could later work on signed-in links by asking the person to pick a position. That reintroduces MIS position lookups for every respondent, so leave it out until a survey needs it. A survey meant for a QR code should use ordinary drop-downs with fixed options instead.

## Authorization and Department Scoping

- Managing links uses the action link `SURLINK` (`ModuleCode.SurveyLinks`, granted as `Access`; it must exist in ASM for this application) with the survey's department in the caller's scope. A survey outside the scope answers 404, as every survey-scoped controller does (`SurveyScopedControllerBase`).
- Respondent routes have no ASM check and no department scope.
  - Signed-in routes need only the SSO bearer, through the authentication fallback, with no `[AsmAuthorize]` and no `[RequiresCallerHeaders]`.
  - Public routes are `[AllowAnonymous]`.
- gss-ui (built): the `/f/:token` route (`features/surveys/share-link-entry/share-link-entry.ts`, `SHARE_LINK_ROUTES`) sits outside the shell with no `positionGuard`.
- **The gss-ui SSO callback change (built).** Without it the callback page always loads ASM access after sign-in, and a person without a GSS position is sent to `/access-denied?reason=no-access`. `features/auth/callback/sso-callback.page.ts` now skips loading access and goes straight back when the return URL is a respondent route (`shared/routing/respondent-return-url.ts`: exactly `/f/` plus a 22-character token; `safeReturnUrl` still refuses any other target). Without this change, most members can never open a signed-in link.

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
    "url": null,
    "closesAt": "2027-01-31T18:00:00Z",
    "maxResponses": null,
    "responseCount": 0,
    "isActive": true
  },
  "errors": null
}
```

The address comes from the list (`GET /api/v1/surveys/12/share-links`), whose items carry `"url": "https://gss.example.org/f/q3Vx9yQm1b0r8Z2kD4nW7t"`.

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

Paths are relative to each project; `src/GSS.Business/Services/SurveyLaunchService.cs` and `src/GSS.Business/Services/SurveyExternalOptionsService.cs` are reused as they are.

| Layer | Files |
| --- | --- |
| Core | `Entities/SurveyShareLink.cs`; `Interfaces/ISurveyShareLinkRepository.cs`; `Interfaces/Services/ICaptchaVerifier.cs`; `Models/CaptchaResult.cs`; `Models/SurveyLaunchRecord.cs` (the two sources, `ConsumedAt`) |
| Util | `Models/ShareLinkOptions.cs` (`TokenKeys`, `TokenKeyVersion`, `UiBaseUrl`, launch lifetimes, `TokenRotationInterval`; validated at startup); `Models/CaptchaOptions.cs` |
| Business | `Services/SurveyShareLinkService.cs` (manage), `Services/ShareLinkLaunchService.cs` (open, lookup), `Services/SurveyLaunchService.cs` (form and save, shared with host launches), `Helpers/ShareLinkTokens.cs` (generate, parse, hash), `Helpers/ShareLinkTokenProtector.cs` (AES-GCM, key versions), `Helpers/ShareLinkStates.cs`, `Helpers/ShareLinkQuestionRules.cs`, `Helpers/ShareLinkAnswerRules.cs`, DTOs and validators |
| Infrastructure | `Repositories/SurveyShareLinkRepository.cs`, `Repositories/SurveyLaunchRepository.cs` (`TryConsumeAsync`), `Repositories/SurveyResponseRepository.cs` (person lookup, per-link count, application locks), `Services/External/TurnstileCaptchaService.cs`, migrations `GSS-024` and `GSS-025` |
| Api | `Controllers/SurveyShareLinkController.cs` (manage), `Controllers/PublicShareLinkController.cs`, `Controllers/SignedInShareLinkController.cs`, `HostedServices/ShareLinkTokenRotationHostedService.cs`, `RateLimiting/LaunchKeyPartitionKeyResolver.cs`, `Helpers/ShareLinkTokenRedaction.cs`, `Helpers/CaptchaOptionsValidator.cs`, rate-limit policies and `ShareLinks`/`Captcha` settings in `appsettings.json` |
| gss-ui (built) | `features/surveys/share-link-entry/` (the `/f/:token` page, its API client, the Turnstile widget and script loader); `features/surveys/share/` (the manager screen at `/surveys/:id/share`, reached from the Share links button on the review page; links, QR as PNG/SVG, copy, revoke, delete); the sign-in callback change above; `public/_redirects` entry `/f/* /index.html 200`; a `/f/*` block in `public/_headers` |

gss-ui `_headers` block for `/f/*`:
- `Cache-Control: no-store`.
- `Referrer-Policy: no-referrer`.
- A CSP that adds the CAPTCHA origin (`https://challenges.cloudflare.com`) to `script-src` and `frame-src`.

The global CSP sets `require-trusted-types-for 'script'`. Spike Turnstile under it before committing to the provider.

gss-ui draws the QR code on the client with `qrcode-generator` (`features/surveys/share/qr-matrix.ts`, rendered as SVG), so the token never goes to a third-party QR service. The page reads the Turnstile site key from `GET /v1/share-links/{token}` (`captchaSiteKey`), not from its own configuration.

## Testing

- **Unit (`GSS.UnitTests`)**: `ShareLinkTokensTests`, `ShareLinkTokenProtectorTests` (round trip; a cipher moved to another link or key version fails), `ShareLinkOptionsTests`, `SurveyShareLinkServiceTests`, `ShareLinkLaunchServiceTests`, `SurveyLaunchServiceTests`, `ShareLinkQuestionRulesTests`, the three share-link controller test classes, the validators' tests, `TurnstileCaptchaServiceTests`, `SurveyResponseLockResultTests` (a lock wait that runs out is a database timeout), `ShareLinkMigrationScriptTests`, and `ShareLinkTokenRotationHostedServiceTests` (rotation keeps the token, a removed key is skipped, batches end when no rows remain, a failing pass never throws, cancellation).
- **Integration (`GSS.IntegrationTests`, needs SQL Server)**: `SurveyShareLinkRepositoryIntegrationTests`, `ShareLinkSignedInFlowTests` and `ShareLinkPublicFlowTests` (full flows, one response per person under concurrency, the person lookup through revoked and deleted links, one save per public launch, the cap under concurrent public saves, anonymous malformed tokens answered 404 without shadowing real routes).
- **Architecture**: `MigrationScriptTests.KnownScripts`, `ConfigurationFileTests` (rate-limit policies), `RouteConstraintTests`.
- **gss-ui (unit tests, Vitest)**: callback skips loading access for `/f/...` (`sso-callback.page.spec.ts`, `respondent-return-url.spec.ts`); the `/f/:token` page for each `state` and each mode (`share-link-entry.page.spec.ts`, `share-link-entry.state.spec.ts`, `turnstile.*.spec.ts`); the manager screen and QR output (`features/surveys/share/*.spec.ts`). Not covered by tests: print preview, a real Turnstile widget, and the static host's log masking.

## Known Limits

Accepted decisions (reviewed, no change planned):

- **Every holder of `SURLINK` may list URLs.** The one `Access` right covers the list, create, update and delete alike, so anyone who can open a survey's links can reprint their addresses.
- **Deleted responses free cap slots.** A link's count is its non-deleted responses, so soft-deleting a response lets another be taken under `MaxResponses`.
- **Sub-millisecond date precision is ignored.** Link dates are `datetime2(3)`; a save at the exact millisecond a link closes or opens follows the stored value.


- **Token-key custody.** Token storage protects links from a database-only leak. Anyone holding both the database and `ShareLinks:TokenKeys` can recover every token. Losing every key keeps links working but stops managers from seeing their URLs. Keep the keys in the deployment's secret store, with a backup.
- **Links are never hard-deleted.** Responses point at their link only through `ApplicationId`, with no foreign key. Deleting a link row would turn its responses into unattributed rows and drop them from the signed-in lookup, letting the person answer again. Deletion stays a soft delete.
- **One response per person rests on the lock.** A row written outside this feature (manual SQL, the legacy web app) with a link's `ApplicationId` could break it. The lookup then takes the lowest `SurveyResponseId`.
- **`ApplicationId` has two meanings.** It already names the host application that opened a response. It now also names the share link. Reports or data dumps that group by `ApplicationId` will show one group per link.
- **Token in logs and traces.** The token (and the launch key) travel in the URL path. The API redacts them (`[redacted]`) in every log event property, which covers the hosting "Request starting/finished" lines and the request scope, through a Serilog enricher passed to `AddObservability(configureSerilog)` (`ShareLinkTokenLogEnricher`), and in the `url.path` and `url.full` span tags (matched case-insensitively, and any segment after `launches/` or `public-launches/`, so the dashed, plain, braced and parenthesised GUID forms are all covered) through a `PostConfigure` of the ASP.NET Core instrumentation options that wraps the OpenTelemetry.NET package's own enrichment (`ShareLinkTokenRedaction.AddShareLinkTokenTraceRedaction`). Not covered, because they are outside the API: access logs of the static host, ingress or gateway (`/f/{token}` and `/gss/api/v1/share-links/{token}` appear there), and the browser's own history. Configure those hosts to drop or mask the path. Any new place that records a request path must call `ShareLinkTokenRedaction.Redact`.
- **A public link is public.** Once printed, anyone can answer. CAPTCHA, rate limits, caps and dates limit abuse; they do not stop a determined person from submitting many times by solving many CAPTCHAs.
- **No duplicate control on public links.** There is no reliable one-per-person rule without identity. A cookie hint is easy to clear and is not proposed.
- **CAPTCHA provider.** Turnstile is a third-party dependency of every public opening, and an outage (or a wrong secret) closes public forms: they fail closed with 503. gss-ui loads Turnstile through its own Trusted Types policy (`gss-turnstile`, `turnstile.service.ts`, named in the `/f/*` CSP); it has been tested only against a test double, so check it with a real widget before release.
- **Turnstile hostname and action are not checked.** Only `success` is read. A token solved on another site with the same widget configuration would pass; the widget's site key is bound to its hostnames in the Turnstile dashboard, which is the control for now.
- **Release note: CAPTCHA keys are required everywhere.** `Captcha:SiteKey`, `Captcha:SecretKey` and `ShareLinks:TokenKeys:{version}` are validated at startup in every environment (Development and Testing too, Compose included), so a deployment without them does not start. Set them (or Cloudflare's documented test keys locally) before this version is deployed. Cloudflare's test keys (site keys `1x00000000000000000000AA`, `2x00000000000000000000AB`, `3x00000000000000000000FF` and secrets starting `1x`, `2x`, `3x` plus 31 zeros) are accepted only when `AppSettings:Environment` is `Development` or `Testing`; in QA, UAT and Production startup fails naming `Captcha:SiteKey` or `Captcha:SecretKey` (`CaptchaOptionsValidator`), because they make every CAPTCHA pass.
- **A lock wait that runs out is a 503.** A save waits up to 10 seconds for another save of the same person's answers (or the same capped link) before answering 503 at Error; the client may retry.
- **MIS drop-downs.** The refusal is built, but the survey owners have not confirmed it; see [MIS Drop-Down Questions](#mis-drop-down-questions).
- **Assignment types.** Link responses carry no event or occurrence, so they never count towards EMS event status or Karyakar Report occurrence due dates. Confirm whether links should be allowed only for assignment type `Others`, or for every type.
- **Public responses on a named survey.** A public link on a survey whose anonymity is No still produces nameless responses. The manager UI should label them "Public link".
- **No prefill or hidden fields (B7), no autosave or drafts (H5, I2), no email receipt (I1).** Signed-in edits cover "fix my answers" only while the survey is published.
- **Rate-limit partitions are per pod**, per signed-in person, per launch key for anonymous form, image and save requests, and per client IP for link info and public opening. A crowd behind one NAT shares the IP bucket for those two routes and for the `global` policy (100 per minute). Values need tuning against real events.

## References

- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md): gaps B1–B5, H1, H3, H4, H7
- [survey-host-embedding.md](../architecture/survey-host-embedding.md): launch building blocks and host launches
- [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md): the anonymous legacy entry this feature does not reuse
- [sso-authentication.md](../architecture/sso-authentication.md): SSO session, `pid`
- [asm-authorization.md](../architecture/asm-authorization.md): module checks for managing links
- [idempotency-analysis.md](../architecture/idempotency-analysis.md): `[Idempotent]` on link creation
- [survey-responses-feature.md](survey-responses-feature.md): anonymity in browse
- [survey-render-feature.md](survey-render-feature.md): the render read behind the form
- [dbup-migrations.md](../guides/dbup-migrations.md)
- [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)
- [Cloudflare Turnstile server-side validation](https://developers.cloudflare.com/turnstile/get-started/server-side-validation/)
