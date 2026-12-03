# Survey Embedding in Host Applications (EMS, ERS)

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [How EMS and ERS Show a Survey Today](#how-ems-and-ers-show-a-survey-today)
- [Problems With the Current Approach](#problems-with-the-current-approach)
- [What the New GSS Already Offers](#what-the-new-gss-already-offers)
- [Gaps Before a Host Can Switch](#gaps-before-a-host-can-switch)
- [Options Considered](#options-considered)
- [Recommendation](#recommendation)
- [Interim: the Legacy Survey Entry](#interim-the-legacy-survey-entry)
- [Proposed Flow](#proposed-flow)
- [Step-by-Step Plan](#step-by-step-plan)
- [Context Mapping From the Legacy URL](#context-mapping-from-the-legacy-url)
- [Open Questions](#open-questions)
- [References](#references)

---

## Overview

EMS (`ems-ui` + `ems-api`) and ERS (`ers-ui` + `ers-api`) both show GSS surveys by putting the **legacy GSS MVC page** (`GSS.UI`, `SurveyEntry/Detail`) in an iframe, with the respondent's identity and context in the URL. This document analyses that integration, compares it with the embedding the new GSS already ships (`/embed/surveys/{id}` and `<gss-survey>`, see gss-ui `docs/embedding.md`), and proposes a step-by-step path to the new way. Everything under [Proposed Flow](#proposed-flow) and [Step-by-Step Plan](#step-by-step-plan) is a **proposal** except where it says *built*: the shared building blocks (launch and outbox tables, launch service, MIS options, completion callback, hosted survey) exist since the [legacy survey entry](#interim-the-legacy-survey-entry); the host-launch endpoints, app-to-app authentication and `SurveyHosts` settings do not. Paths in other repositories are written as inline code relative to `~/Projects/`. Analysed on 2026-11-30.

## How EMS and ERS Show a Survey Today

### End to end

```mermaid
sequenceDiagram
    participant UI as ems-ui / ers-ui
    participant HostApi as ems-api / ers-api
    participant Legacy as Legacy GSS.UI (MVC)
    participant DB as GSS database

    UI->>HostApi: Load event / registration
    HostApi-->>UI: surveys[] with surveyUrl (context in query string)
    UI->>Legacy: iframe src = surveyUrl
    Legacy->>DB: Read survey, existing answers
    Legacy-->>UI: Server-rendered form (theme=EMS or default)
    UI->>Legacy: Form POST (AllowAnonymous)
    Legacy->>DB: Insert / update SurveyResponse + answers
    Legacy->>HostApi: POST Hook/EventSurveyCompletion (EMS) or GssSurvey/EventSurveyCompletion (ERS)
    UI->>HostApi: On dialog close: reload survey status
```

### EMS (staff application, Angular 12)

| Step | Where | What happens |
|------|-------|--------------|
| Build URL | `ems-api/src/EMS.Business/Services/Event/EventService.cs:236`, `:389`, `:1298`; `ems-api/src/EMS.Business/Services/Report/SurveyKaryakarReportService.cs:80`; stored procedure `ems-api/src/EMS.DB/Stored Procedures/GetEventPermissions.sql:101` (`@BaseSurveyUrl`) | `Gss:SurveyUrl` + `{surveyId}?eid=&pid=&uid=&entityid=&gid=&did=&rid=&surveyResponseId=&surveyOccurrenceId=` in **plain text**. In the event lists only for survey owners (`IsSurveyOwner`). The same URL is built in C# in four places and in SQL in one. |
| Theme | `ems-ui/.../event/event.component.ts:1274`, `event-detail.component.ts:148`, `:168` | ems-ui appends `&theme=EMS`. |
| Show | `ems-ui/.../event/event.component.html:587-617`, `event-detail.component.html:738`, `personal-reports-list.component.html:233` | `p-dialog` (95vw) with `<iframe [src]="surveyUrl">`, URL marked safe with `bypassSecurityTrustResourceUrl`. Three copies of the same dialog. |
| Completion | `ems-api/src/EMS.Api/Controllers/Event/HookController.cs:24-27` | Legacy GSS posts `EventSurveyCompletion` (`EventId`, `SurveyId`, `SurveyResponseId`, `CompletionDate`, `CompletionBy`); guarded by `AppTokenAccess`. |
| Refresh | `event-detail.component.ts:407-410` | On dialog close, re-reads the event's surveys (status Pending / Due / Completed). |
| Karyakar report | `SurveyKaryakarReportService.cs:80` | Same URL with `surveyOccurrenceId` set; legacy GSS sends **no** callback for occurrences, so EMS reads status back from GSS. |
| Admin link | `ems-ui/.../event-template-survey.component.ts:409` | `window.open(environment.GSSUrl)` to manage surveys in GSS. |

### ERS (registration application, Angular 15)

| Step | Where | What happens |
|------|-------|--------------|
| Build URL | `ers-api/ERS.Provider/EventProvider.cs:96-99`, `:349-351`; `MemberSamarpanProvider.cs:451-453`, `:505-507`; `MemberProvider.cs:373-375`, `:431-433`; `SurveyProvider.cs:112-114`, `:216-218` | Same parameters plus `prid` (person, may be a family member), `peid` (centre), `aid` (ERS application id for the callback); the query string is **AES-CBC encrypted** with a shared key (`ERS.Common/DataSecurity/CryptoHelperService.cs`) and appended as `surveydetail/{id}?{cipher}`. Built in eight places. |
| Show | `ers-ui/src/app/modules/pre-event-survey/` opened by `event-registration.component.ts:4822-4837` | PrimeNG `DialogService` bottom sheet (100vw) with an iframe. |
| Completion | `ers-api/ERS.Api/Controllers/GssSurveyController.cs:29-32` | Same callback contract plus `PersonId`. |
| Refresh | `event-registration.component.ts:4838-4845` | On close, `CheckSurveySubmission` re-reads status from ers-api. |
| Prefill | Legacy `SurveyEntryController.cs:290` | `familyinfo` JSON fills text boxes whose question **name** matches a key, for survey ids listed in `AppSettings:FamilyInfoSurveyIds`. |

### Legacy GSS side

- `GSS.UI/Controllers/SurveyEntryController.cs:77-131`: `Detail` (plain query) and `SurveyDetail` (decrypts the ERS cipher) are `[AllowAnonymous]`; who is answering comes only from `uid`/`pid`/`prid` in the URL.
- `:330-438`: the form POST is `[AllowAnonymous]` too; it creates or updates the response named by `SurveyResponseId`, checking only that it belongs to the same survey.
- `GSS.Business/Services/SurveyResponseService.cs:48-60`: after saving (non-occurrence surveys only) calls `SurveyCallBackApplicationService.SurveyCompletion`, which picks the host from `SurveyCallBackApplication[]` by `ApplicationId` (EMS passes none, so the configured default is used) and POSTs once; a failure is only logged.
- `GSS.UI/Controllers/SurveyEntryController.cs` `GetQuestionResponses`: Region / Center / Zone / KathaSevak / Pujya Saint drop-downs are filled server-side from MIS using the position in `pid`.

## Problems With the Current Approach

**Security (highest priority):**

1. **Identity is taken from the URL.** The fill and save actions are anonymous and trust `uid`, `pid`, `prid` and `surveyResponseId` from the request. Anyone holding (or editing) an EMS URL can answer as another person, for another event, or overwrite another response of the same survey. EMS URLs are plain text, so editing them is trivial.
2. **ERS encryption is not authentication.** AES-CBC without a MAC under one shared key lets a ciphertext be altered without detection, and the cipher still sits in browser history, logs and `Referer` headers. `EventProvider.cs:97` also returns the **plain** query string in `SurveyName`, which defeats the encryption for that response.
3. **Tracked credentials.** The legacy `GSS.UI/appsettings.json` holds callback app ids and secrets and plain `http://` callback URLs. Rotate them when the legacy app is retired (or sooner).

**Reliability and maintainability:**

4. **Lost completions.** One callback attempt, no retry or outbox: if ems-api or ers-api is down, the host shows *Pending* for a completed survey.
5. **URL construction is duplicated** in 12 C# sites and one stored procedure across two APIs; each change to the contract is a multi-repo hunt.
6. **No host feedback.** The iframe never tells the host it was submitted, so hosts guess by re-reading status on close; no auto-height, so dialogs scroll twice.
7. **Look.** The legacy page ignores the new survey designs and themes (Decision 4 risk in the Survey Designer plan); `theme=EMS` is the only knob.

## What the New GSS Already Offers

Verified in this repository and gss-ui:

- **One read for drawing a survey**: `GET /api/v1/surveys/{id}/render` (`SurveyRenderController`, [survey-design-feature.md](../features/survey-design-feature.md)): questions in layout order, sections, field rules and lookups, design.
- **Iframe**: gss-ui `/embed/surveys/{id}` with a versioned `postMessage` protocol: `gss:ready` → `gss:init { token, position, language }` → `gss:resize`, `gss:submitted`, `gss:close`, `gss:error`. The token stays in the frame's memory, never in the URL. Allowed hosts: `embedOrigins` and `frame-ancestors` per environment.
- **Custom element**: `<gss-survey survey-id>` served from `/embed/element/v1/gss-survey.js`, Shadow DOM, a `credentials` property and `gss-*` events. Its bundle is zoneless (no zone.js polyfill).
- **Screenshot tests** keeping Preview, Design step, iframe and element identical.
- **Legacy survey entry** (interim, [survey-legacy-url-compatibility.md](survey-legacy-url-compatibility.md)): gss-ui `/embed/legacy/{id}` and `/embed/legacy/encrypted/{id}` answer today's EMS and ERS links without sign-in, through gss-api `LegacySurveyEntryController` (`api/v1/survey-launches/legacy/...`).
- **Shared respondent building blocks**, built with that entry and reused by host launches: `dbo.SurveyLaunch` and `dbo.SurveyCompletionOutbox` (`GSS-014`); `SurveyLaunchService` (form with existing answers, prefill and MIS options; save into the legacy tables; access per launch source and user through `SurveyLaunchAccess`); `SurveyExternalOptionsService` (MIS drop-downs); `SurveyCompletionService` and its hosted service (old `EventSurveyCompletion` body, retried); `HostedSurveyComponent` of gss-ui (over the shared `SurveyRenderComponent`) with the old answer formats; `gss:submitted` carrying `surveyResponseId`.

## Gaps Before a Host Can Switch

| # | Gap | Why it blocks EMS / ERS | Status |
|---|-----|-------------------------|--------|
| G1 | **No answer submission.** Plan Decision 4: `gss:submitted` only means the answers passed client checks; nothing is saved. | Both hosts exist to collect answers. | Built for launches (`SurveyLaunchService` save); `/embed/surveys` still has to call it for host launches |
| G2 | **Only managers can draw a survey.** The render endpoint needs ASM `SUR` View and the survey's department in scope; `gss:init` requires a full position. | EMS survey owners may lack `SUR`; ERS respondents are members, usually with no GSS position at all. | Open for host launches (signed-in respondent endpoints); the legacy entry answers without sign-in |
| G3 | **No respondent context.** Nothing carries event, entity, occurrence, subject person (family member), centre, host application or prefill. | Responses must land on the right event/occurrence/person, and the host must be told. | Built: `dbo.SurveyLaunch` holds it; only the host-minted launch is missing |
| G4 | **No existing answers / view-only.** | EMS and ERS reopen completed surveys to edit or view. | Built (form answers, `Mode = View`, `HostedSurveyComponent`) |
| G5 | **MIS drop-downs are placeholders.** The renderer draws `external-dropdown` as an empty select. | Region/Center/Zone/KathaSevak/Saint questions are used in event surveys. | Built (`SurveyExternalOptionsService`, choices returned with the form) |
| G6 | **No completion callback.** | `EventSurveyCompletion` drives EMS/ERS status, dashboards and reports. | Built (outbox, retried) |
| G7 | **Host origins not configured.** `embedOrigins` is empty in every environment. | The frame ignores EMS/ERS messages until listed. | Open: per environment, for `/embed/legacy/*` and `/embed/surveys*` |

## Options Considered

| Option | Pros | Cons | Verdict |
|--------|------|------|---------|
| **A. Keep the legacy page, harden it** | Smallest change | Keeps MVC renderer, no themes, two renderers to maintain | Superseded by the [legacy survey entry](#interim-the-legacy-survey-entry): same links served by gss-ui, MVC retired |
| **B. Iframe `/embed/surveys/{id}` + launch ticket** | Full isolation from host Angular 12/15, CSS and zone.js; host CSP needs only `frame-src`; no gss-api CORS change for host origins; same dialog UX hosts have today; token never in a URL | Needs `frame-ancestors` per environment; frame height via `gss:resize` | **Recommended** |
| **C. `<gss-survey>` element + launch ticket** | No iframe, natural height | A second Angular runtime (21) on a page already running Angular 12/15 with zone.js, which patches the element's async work and triggers host change detection; host CSP must allow GSS scripts, styles, fonts, `connect-src` and `style-src 'unsafe-inline'`; gss-api CORS must list each host | Later, for hosts on current Angular; needs a spike in ems-ui first |
| **D. Shared Angular library (npm)** | Native components | Locks GSS to each host's Angular version (12, 15, 21) | Rejected |
| **E. Signed URL (JWT) in the iframe `src`** | No server state | Credentials in URL again (history, logs, `Referer`); key distribution to every host | Rejected |

## Recommendation

1. **Render with the iframe (`/embed/surveys/{id}`)** in both EMS and ERS, replacing the legacy iframe in the dialogs they already have. Keep `<gss-survey>` for future hosts.
2. **Replace URL context with a server-minted launch ticket.** The host's **API** (which already decides who may fill which survey) asks gss-api, app-to-app, for a short-lived *launch* carrying the context; the host UI passes only the opaque `launchId` to the frame through `gss:init`, together with the user's SSO token. gss-api accepts a launch only from the SSO user it was minted for.
3. **Add a respondent API** in gss-api (form read, answers, submit) authorised by *SSO user + launch*, not ASM `SUR`, so members without a GSS position can answer.
4. **Deliver completions through an outbox** with retries, keeping the existing `EventSurveyCompletion` JSON so ems-api and ers-api need no change on day one.
5. **Write the same legacy tables** (`dbo.SurveyResponse`, `dbo.SurveyResponseAnswer`, created by `GSS-002`) with the same columns, so existing data dumps and reports keep working and legacy and new paths can run side by side per host.

## Interim: the Legacy Survey Entry

The MVC app is retired before the hosts change any code: EMS and ERS point their `Gss:SurveyUrl` at gss-ui, which answers the same links ([survey-legacy-url-compatibility.md](survey-legacy-url-compatibility.md)). The hosts then move to launches one at a time, and the legacy entry is deleted when none uses it.

```mermaid
flowchart LR
    T["Today<br/>iframe: MVC surveyEntry/...<br/>identity in the URL"] -->|"hosts change Gss:SurveyUrl"| V["Interim: legacy entry<br/>iframe: gss-ui /embed/legacy/...<br/>identity in the URL"]
    V -->|"host mints launches,<br/>per host"| N["Target: host launch<br/>iframe: gss-ui /embed/surveys/{id}<br/>SSO token + launch"]
    N -->|"no host left on /embed/legacy"| X["Delete the legacy entry"]
```

| Phase | EMS setting | ERS setting | gss-api routes |
|-------|-------------|-------------|----------------|
| Today | `Gss:SurveyUrl = .../gss/surveyEntry/detail/` | `Gss:SurveyUrl = .../gss/surveyEntry/surveydetail/` + `SecretKey` | none (MVC) |
| Interim (built) | `Gss:SurveyUrl = https://<gss ui>/embed/legacy/` | `Gss:SurveyUrl = https://<gss ui>/embed/legacy/encrypted/` + `SecretKey` | `survey-launches/legacy/...`, anonymous |
| Target (proposed) | `Gss:UiUrl`, `Gss:ApiUrl`, app credentials | same; `SecretKey` and `Gss:SurveyUrl` deleted | `POST survey-launches` (host scheme), `survey-launches/{launchId}/...` (SSO) |

Both kinds of launch share `dbo.SurveyLaunch` (`Source = LegacyUrl` or `HostApi`) and `SurveyLaunchService`; they differ only in who mints the launch and how its routes are authorised. Each kind has its own controller, and the service serves a launch only to the routes of its source, so a host launch is never readable through the anonymous legacy routes and deleting the legacy controller leaves host launches untouched.

## Proposed Flow

```mermaid
sequenceDiagram
    participant UI as ems-ui / ers-ui
    participant HostApi as ems-api / ers-api
    participant Frame as gss-ui /embed/surveys/{id}
    participant Gss as gss-api

    UI->>HostApi: User clicks "Fill survey" (eventId, surveyId)
    HostApi->>HostApi: Authorise (owner / family member / event window)
    HostApi->>Gss: POST /api/v1/survey-launches (app credentials, context)
    Gss-->>HostApi: { launchId, surveyId, expiresAt }
    HostApi-->>UI: { launchId, surveyId, embedUrl }
    UI->>Frame: iframe src = /embed/surveys/{surveyId}
    Frame-->>UI: gss:ready
    UI->>Frame: gss:init { token, launch: launchId, language }
    Frame->>Gss: GET /api/v1/survey-launches/{launchId}/form (Bearer token)
    Gss-->>Frame: render + existing answers + MIS options + mode
    Frame-->>UI: gss:resize { height }
    Frame->>Gss: PUT /api/v1/survey-launches/{launchId}/response (Bearer token)
    Gss->>Gss: Save answers + outbox row (one transaction)
    Gss-->>Frame: { surveyResponseId, completedAt }
    Frame-->>UI: gss:submitted { surveyId, surveyResponseId }
    UI->>HostApi: Refresh status (optimistic: mark Completed)
    Gss->>HostApi: Outbox: POST .../EventSurveyCompletion (retried)
```

### Proposed launch request (illustrative)

```json
{
  "surveyId": 12,
  "respondentUserId": 104233,
  "subjectPersonId": 208811,
  "mode": "respond",
  "context": {
    "eventId": 5531,
    "entityId": 77,
    "geoLevelId": 4,
    "departmentId": 9,
    "positionId": 3321,
    "roleId": 18,
    "surveyOccurrenceId": null,
    "personEntityId": 1402
  },
  "prefill": { "firstName": "…", "lastName": "…" },
  "hostReference": { "eventSurveyId": 901 },
  "expiresInMinutes": 120
}
```

- `respondentUserId`: the SSO user who may open it (compared with the token's `pid`). `subjectPersonId`: whose answers they are (an ERS family member, or the respondent).
- `context`: exactly the columns `dbo.SurveyResponse` stores today, so the existing-answer lookup and reports are unchanged.
- `prefill`: keyed by a stable question key, replacing name matching on `familyinfo`.
- `hostReference`: opaque to GSS, echoed in the completion callback.
- `mode`: `respond` or `view` (replaces `isViewOnlyMode`).

### Rules the proposal relies on

- **Launch** rows (`dbo.SurveyLaunch`, built in `GSS-014`; host launches use `Source = HostApi`) are opaque GUIDs, short-lived, cleaned up hourly by `SurveyCompletionOutboxHostedService`. A stored id, not a signed token, so it can be revoked and needs no key shared with hosts.
- **Host registry** (proposed `SurveyHosts` section): per host its app id, secret (environment variable only), callback base URL and allowed origins. One list feeds the app-to-app authentication handler, the callback client and the per-environment origin lists in gss-ui.
- **Respondent endpoints** use `[Authorize]` (SSO) plus the launch check, never `[AsmAuthorize]`, and need no `x-app-*` headers. A launch for another user is answered as not found (404). They live in their own controller under `survey-launches/{launchId}/...`, separate from the anonymous `survey-launches/legacy/...`, and call `SurveyLaunchService` with `new SurveyLaunchAccess(SurveyLaunchSources.HostApi, userId)`.
- **Submit** (save built in `SurveyLaunchService`: structural checks now, required checks logged only) validates server-side with the same required/regex/field-rule semantics as the renderer, and writes answers and the outbox row in one Unit of Work. MIS calls happen before the transaction (`HttpServiceBase` refuses to send inside one).
- **Completion outbox** (built: `SurveyCompletionService`, `SurveyCallbackService`, `SurveyCallbacks` settings) delivered by a hosted service through a typed client with HttpResilience.NET; the body keeps today's `EventSurveyCompletion` shape. Hosts should upsert by `SurveyResponseId` so redelivery is harmless.
- **MIS options** for external drop-downs (built: `SurveyExternalOptionsService`, settings `SurveyDropDowns`) are resolved by gss-api from the launch's `positionId` / `departmentId` and returned with the form; the browser never chooses the position.

## Step-by-Step Plan

Each phase ends usable; hosts switch per environment with a flag, so the legacy entry stays as fallback until the last phase. Before Phase 3, both hosts already run on the [legacy survey entry](#interim-the-legacy-survey-entry) instead of the MVC page.

### Phase 0: Decisions and quick security fixes (legacy, now)

1. Agree respondent authorisation (this doc's Recommendation 2–3) and close plan Decision 4 with it.
2. Remove the plain-text query string from `ers-api/ERS.Provider/EventProvider.cs:97` (`SurveyName`).
3. Rotate the callback credentials tracked in the legacy `GSS.UI/appsettings.json`; move them to environment variables; switch callback URLs to HTTPS.
4. Answer the [Open Questions](#open-questions) (SSO versions, shared database, `pid` = MIS person id).

### Phase 1: gss-api respondent foundation

1. Add `SurveyHosts` configuration with startup validation (`[ExternalHttpsUrl]` callback URLs, required ids, secrets via environment).
2. Add an app-to-app authentication scheme for host APIs (`x-baps-auth-app-id` / `x-baps-auth-app-secret`, constant-time compare) as a second scheme; the SSO fallback policy stays the default.
3. *Built*: migration `GSS-014`, `dbo.SurveyLaunch` and `dbo.SurveyCompletionOutbox`, with hourly launch cleanup.
4. `POST /api/v1/survey-launches` (`[Idempotent]`, host scheme): validate survey is published and in its window, store the launch, return `launchId`.
5. `GET /api/v1/survey-launches/{launchId}/form` (SSO, new controller over the built `SurveyLaunchService.GetFormAsync`): render DTO + existing answers (by survey, application, event, occurrence, subject person, as legacy `SurveyResponseRepository.Get` does) + resolved MIS options + mode + prefill.
6. `PUT /api/v1/survey-launches/{launchId}/response` (SSO, over the built `SurveyLaunchService.SaveResponseAsync`): server validation, upsert `dbo.SurveyResponse` / `dbo.SurveyResponseAnswer` (anonymous surveys store no person), outbox row, return `surveyResponseId`.
7. *Built*: completion outbox, delivery hosted service and typed client, keeping the legacy JSON body.
8. Unit and integration tests for: wrong user (404), expired launch, view mode refuses PUT, anonymous survey, retry of a failed callback.

### Phase 2: gss-ui hosted survey

1. Extend `gss:init` additively: `launch` (string) instead of `position`; the frame uses the launch endpoints when it is present. Same for the element's `credentials`.
2. *Built as `HostedSurveyComponent`* (gss-ui, over the shared `SurveyRenderComponent`; the page passes `save`, the thank-you page follows a successful save, and the completion webhook is sent by the outbox; used by the legacy entry page): bind inputs, load existing answers and prefill, draw MIS options, show `view` mode read-only. `/embed/surveys` still has to switch to it when a launch is given.
3. Submit calls the PUT; `gss:submitted` gains `surveyResponseId` (*built* in the protocol); show the thank-you page only after the save succeeds; map 401/403 to `gss:error` so the host re-sends `gss:init` with a renewed token.
4. Add EMS and ERS origins to `embedOrigins` and the `/embed/surveys*` `frame-ancestors` rule per environment (the `/embed/legacy/*` rule already needs them).
5. Extend gss-ui's Survey Hosting module (`/surveys/hosting`, ASM `SURHOST`; its Launch ticket page is a placeholder; the module is a read-only sample, so its launches are View only) and e2e tests with a hosted-survey launch (the `gss-host` demo app has a placeholder page for it too).

### Phase 3: EMS

1. **ems-api**: add a typed `GssSurveyClient` (app credentials from environment) and one endpoint, e.g. `POST Event/{eventId}/Survey/{surveyId}/Launch`, that runs today's owner checks and mints a launch **on click** (no launch per list row). Mint for Karyakar report rows with `surveyOccurrenceId`.
2. Stop building `SurveyUrl` (by then `https://<gss ui>/embed/legacy/...`) in `EventService` (3 sites), `SurveyKaryakarReportService` and `GetEventPermissions` (new migration altering the procedure) once the flag is on; return a `canFill` flag instead.
3. **ems-ui**: one shared `GssSurveyDialogComponent` (iframe + message listener checking `event.origin` and `event.source`, `gss:init` with the SSO token from the existing auth service, height from `gss:resize`, close on `gss:close`, token renewal on `gss:error` 401) replacing the three iframe dialogs in `event`, `event-detail` and `personal-reports-list`. Drop `&theme=EMS` (the survey's design applies) and `bypassSecurityTrustResourceUrl` of API-supplied URLs (build the frame URL from `environment.GSSUrl` + numeric id).
4. Keep `HookController` unchanged; later require the host-registry credentials on it.
5. Point the admin link (`event-template-survey.component.ts:409`) at the new gss-ui.
6. Pilot on QA with one event survey and one Karyakar report; compare answers in `dbo.SurveyResponseAnswer` with a legacy submission.

### Phase 4: ERS

1. **ers-api**: replace the eight encrypt-and-concatenate sites with one `GssLaunchService`; mint per member / family member on click (`subjectPersonId` = `MisId`, `personEntityId` = `CenterId`, `hostReference.eventSurveyId`); move `familyinfo` into `prefill`.
2. **ers-ui**: `PreEventSurveyComponent` becomes the frame host (same pattern as EMS); on `gss:submitted` update the survey row immediately; keep `CheckSurveySubmission` on close as a fallback.
3. Check the mobile app web view (`isViewHeader` paths) with the frame and `frame-ancestors`.
4. Remove `SecretKey` / `CryptoHelperService` use for surveys once the flag is on in production (`/embed/legacy/encrypted/` then gets no traffic from ERS).

### Phase 5: Retire the legacy entry

The MVC app is already gone (retired by the legacy entry); this phase removes the entry itself.

1. Flags on in production for both hosts; monitor outbox failures and host status drift for one event cycle. Log EventId 3210 (a survey opened from a legacy link, with `ApplicationId`) must show no host's application.
2. Set `LegacySurveyEntry:Enabled = false` for one more cycle (reversible), then delete the legacy-only code in gss-ui and gss-api by the delete list in [survey-legacy-url-compatibility.md](survey-legacy-url-compatibility.md#retiring-the-legacy-entry).
3. Remove the `SurveyUrl` / `SurveyUrlAppId` / `SecretKey` settings from both host APIs.
3. Move the remaining legacy GSS.Api calls the hosts use (`GSS/SurveyDataDump`, `GSS/SurveyFilledDataDump`, `GSS/KaryakarDataDump`, `GSS/KaryakarReport` in `ems-ui/.../api.constant.ts:224-228`) to gss-api as separate slices.

## Context Mapping From the Legacy URL

| Legacy parameter | EMS value | ERS value | Proposed launch field |
|------------------|-----------|-----------|-----------------------|
| path `{id}` | survey id | survey id | `surveyId` |
| `eid` | `EventId` | **`EventSurveyId`** (not the event id) | `context.eventId` (EMS); ERS: decide (see Open Questions), original in `hostReference` |
| `uid` | staff user id | person id or empty | `respondentUserId` (from the host's authenticated user) |
| `pid`, `rid` | position, role | empty | `context.positionId`, `context.roleId` |
| `did`, `gid`, `entityid` | department, geo level, entity | empty | `context.departmentId`, `context.geoLevelId`, `context.entityId` |
| `surveyResponseId` | latest response | latest response | dropped: gss-api finds the existing response itself |
| `surveyOccurrenceId` | Karyakar report occurrence | empty | `context.surveyOccurrenceId` |
| `prid`, `peid` | n/a | member (or family member), centre | `subjectPersonId`, `context.personEntityId` |
| `aid` | absent (default app) | ERS app id | implied by the host's app credentials |
| `theme` | `EMS` | n/a | dropped: the survey design applies |
| `familyinfo` | n/a | JSON of member fields | `prefill` (by question key) |
| `isViewOnlyMode` | n/a | view | `mode: "view"` |

## Open Questions

1. **SSO tokens.** gss-api validates tokens against `SsoService:Url` (`user/validate/token`). EMS production points at `.../sso-v2/`, ERS production at the SSO root. Confirm both hosts' access tokens validate at gss-api's SSO, or the frame cannot sign in.
2. **`pid` claim.** Confirm the SSO `pid` equals the MIS person id the hosts use as `uid` / `MisId`, so `respondentUserId` can be compared with the token.
3. **Shared database.** Does gss-api run against the legacy GSS database (same `SurveyResponse` rows), or a migrated copy? The side-by-side plan assumes shared tables.
4. **ERS `eid`.** ERS stores `EventSurveyId` in `SurveyResponse.EventId`. Keep that (compatible) or store the real event id (cleaner, needs a data fix and changes ERS reports)?
5. **On-behalf filling.** EMS owners fill for an entity; ERS members fill for family members. Is the host's assertion (via the app-to-app launch) enough, or must gss-api also check MIS relationships?
6. **Occurrence callbacks.** Legacy sends none for occurrence surveys. Keep that, or send them so EMS can stop polling GSS for Karyakar status?

## References

- [survey-legacy-url-compatibility.md](survey-legacy-url-compatibility.md): the interim legacy survey entry (`/embed/legacy/...`) that retires the MVC app before the hosts change, and how it is retired in turn
- gss-ui `docs/embedding.md` (iframe protocol, `<gss-survey>`, host setup) and `docs/superpowers/plans/2026-11-28-survey-designer-plan.md` (Phase 5, Decision 4)
- [survey-design-feature.md](../features/survey-design-feature.md): render endpoint and its permission limit
- [sso-authentication.md](sso-authentication.md): SSO scheme and token validation
- [asm-authorization.md](asm-authorization.md): why respondent endpoints should not use `[AsmAuthorize]`
- [idempotency-analysis.md](idempotency-analysis.md): `[Idempotent]` for the launch POST
- [resilience.md](resilience.md): outbound HTTP for the completion callback
- [MDN: Window.postMessage() security concerns](https://developer.mozilla.org/en-US/docs/Web/API/Window/postMessage#security_concerns)
- [MDN: CSP frame-ancestors](https://developer.mozilla.org/en-US/docs/Web/HTTP/Headers/Content-Security-Policy/frame-ancestors)
- [OWASP: Insecure Direct Object Reference Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html)
- [Microsoft Learn: Authentication in ASP.NET Core (multiple schemes)](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/)
