# Legacy Survey URL Compatibility (Survey Entry v1)

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Goal and Non-Goals](#goal-and-non-goals)
- [The Contract the Hosts Depend On](#the-contract-the-hosts-depend-on)
- [Legacy Quirks to Decide](#legacy-quirks-to-decide)
- [Approach](#approach)
- [Routing the Old URLs](#routing-the-old-urls)
- [gss-ui: Legacy Entry Page](#gss-ui-legacy-entry-page)
- [gss-api: Legacy Entry Endpoints](#gss-api-legacy-entry-endpoints)
- [Security Position](#security-position)
- [Step-by-Step Plan](#step-by-step-plan)
- [Parity Testing](#parity-testing)
- [Rollout and Rollback](#rollout-and-rollback)
- [Retiring the Legacy Entry](#retiring-the-legacy-entry)
- [Open Questions](#open-questions)
- [Implementation Status](#implementation-status)
- [References](#references)

---

## Overview

EMS and ERS open GSS surveys by putting a legacy GSS MVC URL (`GSS.UI`, `SurveyEntry/Detail` and `SurveyEntry/SurveyDetail`) in an iframe ([survey-host-embedding.md](survey-host-embedding.md) describes that integration). This document plans, and records the build of, a **v1 survey entry in gss-ui that answers those same URLs**, so the MVC app can be switched off with no code change in ems-api, ems-ui, ers-api or ers-ui: each host changes one setting, its `Gss:SurveyUrl`, to point at gss-ui's `/embed/legacy/` (EMS) or `/embed/legacy/encrypted/` (ERS). It reuses the building blocks of the long-term plan (launch rows, respondent endpoints, completion outbox, `HostedSurveyComponent` over the renderer), so the hosts can still move to launch tickets later without throwing this work away, and it is built so that retiring it afterwards is a deletion (see [Retiring the Legacy Entry](#retiring-the-legacy-entry)). [Implementation Status](#implementation-status) lists what is built; anything not listed there is still a proposal. Paths in other repositories are inline code relative to `~/Projects/`; `gss/` is the legacy MVC solution. Analysed on 2026-11-30.

## Goal and Non-Goals

**Goal:** the URL a host puts in its iframe today keeps working, served by gss-ui and gss-api, with the same data written, the same completion callback sent and the same behaviour inside the dialog. Then legacy `GSS.UI` is retired.

**Non-goals for v1:**

- Fixing the legacy trust model (identity from the URL). v1 keeps it, hardens what it can without the hosts, and leaves the real fix to the launch-ticket plan. See [Security Position](#security-position).
- `postMessage` integration. Legacy sends no message to the host; hosts close the dialog themselves and re-read status. v1 needs none (it may send `gss:resize` / `gss:submitted`, which current hosts ignore).
- Legacy GSS.Api endpoints EMS still calls (`GSS/SurveyDataDump`, `GSS/SurveyFilledDataDump`, `GSS/KaryakarDataDump`, `GSS/KaryakarReport` in `ems-ui/.../api.constant.ts:224-228`). Retiring `GSS.UI` does not retire `GSS.Api`.
- Admin pages of `GSS.UI`. They are replaced by the gss-ui shell, not by this page.

## The Contract the Hosts Depend On

Everything below was read from the legacy code; v1 must reproduce it.

### URLs

| Host | Configured base (example) | URL the iframe loads |
|------|---------------------------|----------------------|
| EMS | `Gss:SurveyUrl` = `https://ims.dev.na.baps.org/gss-web-uat/surveyEntry/detail/` (`ems-api/src/EMS.Api/appsettings.json:36`) | `{base}{surveyId}?eid=&pid=&uid=&entityid=&gid=&did=&rid=&surveyResponseId=&surveyOccurrenceId=` + `&theme=EMS` added by ems-ui |
| ERS | `Gss:SurveyUrl` = `.../gss-web-uat/surveyEntry/surveydetail/` (`ers-api/ERS.Api/appsettings.json:59`) | `{base}{surveyId}?{cipher}` where `cipher` is Base64 of IV (16 bytes) + AES-CBC ciphertext of the query string, **appended without URL encoding** (`ers-api/ERS.Provider/EventProvider.cs:96-99`) |
| EMS admin link | ems-ui `environment.GSSUrl` (`https://myapps.na.baps.org/gss/` in production) | `window.open` of the root |

Plain query (`gss/src/GSS.UI/Controllers/SurveyEntryController.cs:78-89`): ASP.NET model binding, so keys are case-insensitive, `id` is the path segment, `uid` defaults to 0, blank or unparsable integers become null. Parameters: `uid`, `pid`, `eid`, `rid`, `entityId`, `gid`, `did`, `surveyOccurrenceId`, `aId`, `prid`, `peid`, `familyinfo`, `isViewOnlyMode`, `theme`. `surveyResponseId` in the URL is **ignored**: the page looks the response up itself.

Encrypted query (`SurveyEntryController.cs:91-133`): the raw query string after `?` is decrypted with `AppSettings:SecretKey`, the result is **lower-cased as a whole**, then parsed with the same keys (`aid`, `isviewonlymode`). A decryption failure shows the error result page.

### What the page does

| Concern | Legacy behaviour | Source |
|---------|------------------|--------|
| Who answers | `pid > 0`: MIS position by id; `UserId = position.PersonId ?? uid`, `RoleId = position.RoleId`. Otherwise `UserId = uid`, `RoleId = rid`. | `SurveyEntryController.cs:158-171` |
| Application | `aid`, else `AppSettings:DefaultSurveyResponseApplicationId` | `:174` |
| Existing answers | First `SurveyResponse` with same survey and application; plus `EventId` (and `PersonId` when `prid` is given) when `eid` is set; plus `SurveyOccurrenceId` when set | `gss/src/GSS.Infrastructure/Repositories/SurveyResponseRepository.cs:31-46` |
| Questions | Survey template in order, sections, regular expressions, field rules (default-hidden questions), multi-language toggle (en/gu), anonymous type (Yes: always anonymous; Optional: respondent may tick) | `:136-329` |
| MIS drop-downs | Region / Center / Zone / KathaSevak lists from the position's assigned entities and division geo levels; Pujya Saint list from MIS; other drop-downs from `QuestionResponse` | `:446-658` |
| Prefill | For survey ids in `AppSettings:FamilyInfoSurveyIds`, `familyinfo` JSON fills Text Box questions whose **name** equals the key with `_` read as a space (case-insensitive) | `:148-156`, `:291-303` |
| View only | `isViewOnlyMode=true`: inputs disabled, no Submit; a POST anyway answers "read-only" | `:335-340`, `Detail.cshtml:253-262` |
| Look | `theme=EMS` adds `css/application/ems-style.css`; otherwise the default Materialize look | `Detail.cshtml:17-20` |
| Client checks | Required, regular expressions, field rules (show/hide), "event date" sets "event day" by weekday name | `wwwroot/js/survey/surveyValidation.js` |
| Save | Form POST, `[AllowAnonymous]`. Creates a response, or updates the one named by the hidden `SurveyResponseId` (checked only to belong to the same survey); answers matched by `QuestionId`, new ones added, none removed | `:331-444` |
| Answer values | `Value` strings as the form posts them: Multiple CheckBox = comma-joined response ids, Single Checkbox = `true`/`false`, date and time as the picker formats them | `Detail.cshtml`, `surveyValidation.js:108`, `:296`, `:346` |
| Anonymous | Anonymous survey (or ticked option): `PersonId` stored null, callback `SurveyResponseId` null | `gss/src/GSS.Business/Services/SurveyResponseService.cs:32-63` |
| Result | `DetailResult` view inside the frame: "Success!" or "Survey has some issues…"; no Close (the host closes its dialog) | `Views/SurveyEntry/DetailResult.cshtml` |
| Framing | Any site may frame it (`SuppressXFrameOptionsHeader`, no `frame-ancestors`) | `gss/src/GSS.UI/Startup.cs:45` |

### Completion callback

After every create **and** update of a non-occurrence response, legacy POSTs once, synchronously before the result page (`SurveyResponseService.cs:48-63`, `:83-95`; `gss/src/GSS.Infrastructure/Services/SurveyCallBackApplicationService.cs`):

- Target: the entry of `SurveyCallBackApplication[]` whose `ApplicationId` matches the response's application (default when none), at `Url + Endpoint`, with that entry's `Headers` (app id / secret).
- Body (Newtonsoft, PascalCase): `{ "EventId", "PersonId", "SurveyId", "SurveyResponseId", "CompletionDate", "CompletionBy" }`. `PersonId` is `prid` even for an anonymous survey; `SurveyResponseId` is null for anonymous; `CompletionDate`/`CompletionBy` are `Created`/`CreatedBy` on create and `LastUpdated`/`LastUpdatedBy` on update, in UTC.
- A non-200 answer is only logged. No retry.

### Data

Rows in `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` (both created in gss-api by `GSS-002`), same columns, UTC audit values, `CreatedBy`/`LastUpdatedBy` = resolved `UserId`. Host reports and legacy GSS.Api data dumps read these rows, so v1 must write to **the same database** the legacy app writes today.

## Legacy Quirks to Decide

Reproducing them is the safe default; each fix changes what a host sees. Recommended choice in the last column.

| # | Quirk | Effect | Recommendation |
|---|-------|--------|----------------|
| Q1 | Encrypted query is lower-cased as a whole | `surveyOccurrenceId` key never matches (always null for ERS); `familyinfo` values arrive lower-cased | Keep key matching case-insensitive (so occurrence works) but **keep the value lower-casing** only if ERS has no occurrence surveys; confirm with ERS |
| Q2 | Existing-answer lookup without `eid` and without occurrence matches **any** response of the survey and application | Two respondents of a survey with no event share (and overwrite) one response; a link with no values shows someone else's answers | **Fixed** (decided 2026-12-03): a lookup finds a response only when the link names an event or an occurrence (`SurveyResponseLookup.NamesAResponse`); otherwise nothing is loaded and a save adds a new response. Every such opening is still logged (EventId 3212). `surveyResponseId` in the link stays unused: the links need no sign-in, so it would let anyone read any response by its number |
| Q3 | `Region Drop Down` is not in the view's `switch` | Legacy draws "(Region Drop Down) : TBD" | Draw it properly (the MIS list already exists in the controller); harmless improvement |
| Q4 | Double submit creates two responses | Duplicate rows, two callbacks | Fix: lock the lookup key in the save transaction (see below) |
| Q5 | No server-side validation of required / regex | Server accepts anything the client sends | Validate structure (question in survey, response in question, sizes) always. **Regex enforced** (2026-12-05): a typed answer that fails a pattern of its question refuses the whole save (400, with the pattern's message); a pattern that does not compile is skipped, and one that cannot be matched within 250 ms counts as failed. Required stays **log-only** |
| Q6 | Save trusts the posted `SurveyResponseId` and context hidden fields | Anyone can overwrite another response of the same survey | Fix: context and response id come from the server-side entry row, never from the save body |
| Q7 | Survey state (published, schedule window, deleted) is not checked | A host can open a closed survey | Keep (hosts decide windows today); log |

Smaller differences, decided while building (none changes what a host sees in normal use):

| Case | Old page | v1 |
|------|----------|----|
| `pid` names a position MIS does not return | User 0 and no role stored | Falls back to the link's `uid` and `rid` |
| `familyinfo` that is not a JSON object, or has an object/array value | Error page | Prefill skipped (logged, EventId 3216), or that key skipped |
| `familyinfo` number or `true`/`false` values | Newtonsoft text (`42`, `True`) | Same text |
| A deleted response (`IsDeleted = 1`) matching the lookup | Found and updated | Skipped; a new response is created |
| An answer to a question no longer in the survey, or an option no longer in the question (edited while open) | Stored | Whole save refused (400, the page says which); reopening the link shows the current survey |
| Anonymous survey opened with `eid` and `prid` | The saved row has no person, so the next open finds nothing and a new row is created | Same (a save retried after a lost reply also creates one) |
| A non-numeric number in the link (`uid=abc`) | Plain: 0 or missing; ERS: error page | Missing (`uid` 0) for both |
| MIS lists one entity twice in a division | Not checked | The first listing counts; the Region, Center, Zone and KathaSevak choices open as usual |

## Approach

### Before and after

```mermaid
flowchart LR
    subgraph Today["Today"]
        A1["ems-ui / ers-ui iframe"] --> B1["Legacy URL<br/>.../surveyEntry/detail/{id}?..."]
        B1 --> C1["GSS.UI MVC<br/>anonymous form"]
        C1 --> D1[("GSS database<br/>SurveyResponse")]
        C1 -->|"one POST, no retry"| E1["ems-api / ers-api<br/>EventSurveyCompletion"]
    end
    subgraph V1["v1: host code unchanged, one setting changed"]
        A2["ems-ui / ers-ui iframe"] --> B2["Same query, new Gss:SurveyUrl<br/>/embed/legacy/{id}?..."]
        B2 --> C2["gss-ui<br/>/embed/legacy/..."]
        C2 -->|"launch, form, save"| G2["gss-api"]
        G2 --> D2[("Same GSS database<br/>same tables")]
        G2 -->|"same body and headers,<br/>outbox retries"| E2["ems-api / ers-api<br/>EventSurveyCompletion"]
    end
```

### End to end

```mermaid
sequenceDiagram
    participant Host as ems-ui / ers-ui (unchanged)
    participant Page as gss-ui /embed/legacy/...
    participant Api as gss-api
    participant HostApi as ems-api / ers-api (unchanged)

    Note over Host,HostApi: ems-api and ers-api build the URL as today, from Gss:SurveyUrl now pointing at gss-ui
    Host->>Page: iframe load /embed/legacy/{id}?... or /embed/legacy/encrypted/{id}?{cipher}
    Page->>Api: POST /api/v1/survey-launches/legacy { surveyId, format, query }
    Api->>Api: Parse / decrypt, resolve user (MIS), store launch row
    Api-->>Page: { launchId, form: render + answers + MIS options + prefill + mode }
    Page->>Api: PUT /api/v1/survey-launches/legacy/{launchId}/response { answers, anonymous }
    Api->>Api: Validate, upsert SurveyResponse + answers, outbox row (one transaction)
    Api->>HostApi: POST EventSurveyCompletion (same body and headers), outbox retries on failure
    Api-->>Page: { surveyResponseId }
    Page-->>Host: Result page in the frame, host closes dialog and re-reads status as today
```

Three pieces, each independent of the hosts:

1. **Routing**: the hosts' `Gss:SurveyUrl` setting points at gss-ui's `/embed/legacy/` paths, which answer the same query.
2. **gss-ui legacy entry page**: anonymous route outside the shell, drawn with the same renderer as Preview and `/embed/surveys/{id}`.
3. **gss-api legacy entry endpoints**: parse and decrypt the old query server-side (the ERS key never reaches a browser), mint a launch row holding the context, serve the form, save answers and send the callback.

### Component map

New parts are inside the gss-ui, gss-api and database boxes; nothing inside the hosts changes.

```mermaid
flowchart TB
    subgraph Hosts["Hosts: no code change"]
        EMSUI["ems-ui"]
        ERSUI["ers-ui"]
        HostApi["ems-api / ers-api<br/>completion hook"]
        R["Gss:SurveyUrl setting<br/>now gss-ui"]
    end
    subgraph UI["gss-ui"]
        M["LegacyLinkUrlSerializer<br/>keeps the raw query"]
        P["LegacySurveyEntryPage"]
        SP["HostedSurveyComponent<br/>over SurveyRenderComponent"]
        H["_redirects and _headers<br/>frame-ancestors, no-referrer"]
    end
    subgraph API["gss-api"]
        LC["LegacySurveyEntryController<br/>survey-launches/legacy/..."]
        QP["LegacySurveyQuery<br/>plain and AES decrypt"]
        FS["Form builder<br/>render, answers, options, prefill"]
        SV["SurveyLaunchService<br/>form and save, shared"]
        CB["Callback client<br/>HttpResilience.NET"]
        OB["Outbox hosted service"]
        MIS["MIS client<br/>position, department,<br/>KathaSevak, Pujya Saint"]
    end
    subgraph DB["GSS database"]
        L[("dbo.SurveyLaunch")]
        SR[("dbo.SurveyResponse<br/>dbo.SurveyResponseAnswer")]
        O[("dbo.SurveyCompletionOutbox")]
    end
    R -.-> EMSUI
    R -.-> ERSUI
    EMSUI --> M
    ERSUI --> M
    H -.-> P
    M --> P --> SP
    P -->|"open, form, save"| LC
    LC --> QP
    QP --> MIS
    LC --> SV
    SV --> FS
    FS --> MIS
    SV --> L
    SV --> SR
    SV --> O
    SV --> CB
    OB --> O
    OB --> CB
    CB --> HostApi
```

Legacy-only parts are the gss-ui page with its serializer and routes, and in gss-api `LegacySurveyEntryController`, `LegacySurveyEntryService` and `LegacySurveyQuery`. Everything else (hosted survey, launch service, form builder, MIS options, outbox, callback client, tables) is shared with host launches and stays when the legacy entry is retired.

Why a launch row instead of posting the context back on save like legacy did: the context is fixed at load time on the server, so the save body cannot retarget another event, person or response (Q6); the row can expire and be revoked; and it is the same `dbo.SurveyLaunch` the long-term plan uses, with `Source = LegacyUrl` instead of `HostApi`.

## Routing the Old URLs

The old URLs live on shared hosts under a path (`ims.dev.na.baps.org/gss-web-uat/`, `myapps.na.baps.org/gss/`), while gss-ui is a static site at the root of its own domain (`gss-ui/docs/deployment.md`). The EMS and ERS teams can change their settings, so the hosts point at gss-ui directly and nothing on the old host has to forward.

| Option | What changes | Pros | Cons | Verdict |
|--------|--------------|------|------|---------|
| **R3. Change host settings** | `Gss:SurveyUrl` of ems-api and ers-api, e.g. `https://myapps.na.baps.org/gss/surveyEntry/detail/` becomes `https://<gss ui>/embed/legacy/` (ERS: `.../surveyEntry/surveydetail/` becomes `https://<gss ui>/embed/legacy/encrypted/`); `GSSUrl` of the ems-ui build for the admin link | No host code change; no extra hop; no dependency on the shared hosts' owners; rollback is the old setting | A settings change (and an ems-ui build for the admin link) per environment | **Chosen** |
| R1. Redirect at the old path | Web server rule on the legacy host: `{oldBase}surveyEntry/detail/*` to `302 https://<gss ui>/embed/legacy/*` and `{oldBase}surveyEntry/surveydetail/*` to `302 https://<gss ui>/embed/legacy/encrypted/*`, keeping the raw query | Also catches links the settings do not produce (bookmarks, emails, other apps) | Needs the shared hosts' owners; one extra hop | Optional, after cutover, for stray links |
| R2. Reverse proxy under the old path | Proxy `{oldBase}*` to gss-ui | Same URL in the frame | gss-ui built with a per-environment `base href` under `/gss/` | Not needed |

Example, EMS production:

```text
before  https://myapps.na.baps.org/gss/surveyEntry/detail/119?eid=276921&pid=51141&uid=95746&entityid=1081&gid=3&did=9&rid=1&surveyResponseId=182449&surveyOccurrenceId=
after   https://<gss ui>/embed/legacy/119?eid=276921&pid=51141&uid=95746&entityid=1081&gid=3&did=9&rid=1&surveyResponseId=182449&surveyOccurrenceId=
```

```mermaid
sequenceDiagram
    participant HostApi as ems-api / ers-api
    participant F as Host iframe
    participant G as gss-ui on Cloudflare
    HostApi-->>F: surveyUrl = new Gss:SurveyUrl + id + query (as today)
    F->>G: GET /embed/legacy/encrypted/12?q1A+b/c==
    G-->>F: index.html via 200 rewrite, frame-ancestors EMS and ERS, Referrer-Policy no-referrer
    Note over F,G: The query is kept byte for byte (Base64 plus, slash, equals), also on reload
```

Rules:

- Paths: `/embed/legacy/{id}` (EMS, plain query) and `/embed/legacy/encrypted/{id}` (ERS, cipher), beside the new embed's `/embed/surveys/{id}`. "legacy" names the contract being retired (identity in the URL), so configs and logs show which hosts still use it. Matched case-sensitively, like `/embed/surveys`. The old MVC paths (`surveyEntry/...`) are not answered: the hosts change their setting, so nothing needs them, and R1 can map stray old links.
- The survey ID stays the last segment, because both hosts append it to `Gss:SurveyUrl`.

The address per phase:

| Phase | EMS | ERS |
|-------|-----|-----|
| Today (MVC) | `Gss:SurveyUrl = https://myapps.na.baps.org/gss/surveyEntry/detail/` | `Gss:SurveyUrl = .../gss/surveyEntry/surveydetail/` |
| v1 (legacy entry) | `Gss:SurveyUrl = https://<gss ui>/embed/legacy/` | `Gss:SurveyUrl = https://<gss ui>/embed/legacy/encrypted/` |
| After migration (host launch) | New settings `Gss:UiUrl = https://<gss ui>/` (frame `/embed/surveys/{id}`) and `Gss:ApiUrl = https://<gss api>/` (mint the launch); `Gss:SurveyUrl` deleted | Same; `Gss:SurveyUrl` and `SecretKey` deleted |

- `Gss:SurveyUrl` must end with `/` and use the paths exactly in lower case: both hosts append the survey ID directly (`.../embed/legacy` + `119` would give `/embed/legacy119`, which no rule serves), and the router and Cloudflare match paths case-sensitively. A doubled slash (`/embed/legacy//119`) is not matched either.
- The ERS cipher stays raw Base64 (`+`, `/`, `=`). gss-ui's router would rewrite such a query into parameters; `LegacyLinkUrlSerializer` keeps a legacy link's query unchanged, so a reload of the frame still carries a cipher gss-api can decrypt.
- The ERS `SecretKey` and `Gss:SurveyUrlAppId` do not change: gss-api decrypts with the same key (`LegacySurveyEntry__SecretKey`).
- If R1 is added later for stray links, preserve the query byte for byte (nginx `$request_uri`, IIS URL Rewrite `appendQueryString`) and use `302` while legacy can still come back.

## gss-ui: Legacy Entry Page

1. **Routes** (outside the shell, no auth guard): `embed/legacy/:id` and `embed/legacy/encrypted/:id` with a `UrlMatcher`, lazily loading `LegacySurveyEntryPage` from `features/surveys/legacy-entry/`. The app takes them in through `LEGACY_ENTRY_ROUTES` (`app.routes.ts`) and the serializer through `provideLegacyEntry()` (`app.config.ts`), both from `legacy-entry/legacy-entry.ts`: one line each. `public/_redirects` rewrites `/embed/legacy/*` to `/index.html` with `200`.
2. **Raw query**: `LegacyLinkUrlSerializer` (the app's `UrlSerializer`) keeps a legacy link's query out of the router's parameters and writes it back unchanged, so the address bar, and a reload, keep the cipher; the page reads it from `location.search`. Never read the cipher through `ActivatedRoute.queryParams`: the router's parser treats Base64 `+`/`=` as separators.
3. **Load**: `POST /api/v1/survey-launches/legacy` with `{ surveyId, format: 'plain' | 'encrypted', query }`, then `GET`/`PUT` under `/api/v1/survey-launches/legacy/{launchId}/` (`LegacyEntryApi`). The page parses nothing itself; gss-api owns the one parser.
4. **Render** with `HostedSurveyComponent` over `SurveyRenderComponent` (the work listed as Phase 2 in [survey-host-embedding.md](survey-host-embedding.md#phase-2-gss-ui-hosted-survey)): bound inputs, existing answers, prefill, MIS options for `external-dropdown`, view-only, anonymous tick box when the survey allows it, language toggle.
5. **Values**: serialize each control to exactly the legacy `Value` format (see [Parity Testing](#parity-testing)); keep the "event date → event day" behaviour as a rule of the renderer for questions with those normalized names.
6. **Look**: the survey's saved design applies, and only it. `theme=EMS` is still accepted, stored and returned in the form response as `hostTheme`, so EMS links need no change, but the GSS UI ignores it: the survey's design sets its look, and the old `ems-style.css` overrides are not ported.
7. **Result**: after the save succeeds, show the survey's thank-you page (or a default "Survey is successfully submitted.") with **no Close button** (the host owns the dialog). On failure show the legacy-style error ("Survey has some issues. Please reach out to technical support team.") plus the correlation id.
8. **Expiry**: when the launch is gone (404), mint again from the captured query and keep the typed answers.
9. **Headers** for `/embed/legacy/*` in `public/_headers` (one marked block): `Cache-Control: no-store`; `Referrer-Policy: no-referrer` (the URL carries identity); a CSP like the `/embed/surveys*` rule with `frame-ancestors` listing the EMS and ERS origins of that environment (and `'self'`).
10. **Optional messages**: post `gss:resize` and `gss:submitted` to the parent only when its origin is the page's own (GSS UI's Survey Hosting pages frame the link from there) or in `embedOrigins`; today's hosts ignore them, future hosts can use them.

## gss-api: Legacy Entry Endpoints

### Endpoints

| Endpoint | Auth | Does |
|----------|------|------|
| `POST /api/v1/survey-launches/legacy` | `[AllowAnonymous]`, rate limited | Body `{ surveyId, format, query }` (max a few KB). Decrypt when `encrypted`; parse with legacy binding rules; resolve `UserId`/`RoleId` from MIS when `pid > 0`; apply the application default; store `dbo.SurveyLaunch` (`Source = LegacyUrl`, context columns, `HostTheme`, `Mode`, prefill, `ExpiresAt`); return `{ launchId, expiresAt, form }` |
| `GET /api/v1/survey-launches/legacy/{launchId}/form` | anonymous, `LegacyUrl` launches only | Form again (reload, renewal) |
| `PUT /api/v1/survey-launches/legacy/{launchId}/response` | same | Body `{ answers: [{ questionId, responseId?, value? }], anonymous }`; refused for `Mode = View` |
| `GET /api/v1/survey-launches/legacy/{launchId}/assets/{assetId}` | same | Design images of that survey only (today's asset routes need ASM, so an anonymous page cannot load them) |

All four live in `LegacySurveyEntryController` under `survey-launches/legacy`, and every one answers 404 while `LegacySurveyEntry:Enabled` is false. Host launches get their own signed-in routes (`survey-launches/{launchId}/...`, a proposal in [survey-host-embedding.md](survey-host-embedding.md)). Both kinds call the shared `SurveyLaunchService` with a `SurveyLaunchAccess` (a source, and a user for host launches): a launch of another source answers 404, so the anonymous routes can never read or save a host launch. Keeping the two auth models on separate routes means retiring the anonymous ones deletes a controller rather than editing a shared one.

The form is `SurveyRenderDto` plus `answers`, `externalOptions` (per question), `prefill` (per question id, resolved server-side from `familyinfo` by question name), `mode`, `anonymity`, `hostTheme`. A POST is used for the first call so the identity-bearing query does not land in API access logs as a URL; never log the request body.

### Load: from old query to launch

```mermaid
flowchart TD
    S(["POST survey-launches/legacy<br/>surveyId, format, query"]) --> F{"format?"}
    F -->|plain| P1["Parse like MVC binding<br/>keys case-insensitive<br/>blank or bad integer = null"]
    F -->|encrypted| D1["Base64 to IV + AES-CBC<br/>key from environment"]
    D1 -->|fails| E1(["Error result page"])
    D1 --> LO["Lower-case whole string, Q1"]
    LO --> P1
    P1 --> PID{"pid > 0?"}
    PID -->|yes| MP["MIS position by id<br/>UserId = PersonId, else uid<br/>RoleId = position role"]
    PID -->|no| U["UserId = uid<br/>RoleId = rid"]
    MP --> APP["ApplicationId = aid<br/>else configured default"]
    U --> APP
    APP --> LK["Find existing response<br/>only one the link names: event or occurrence (Q2 fixed)"]
    LK --> OPT["MIS options for<br/>external drop-downs"]
    OPT --> PF["Prefill from familyinfo<br/>when survey is listed"]
    PF --> ROW["Insert dbo.SurveyLaunch<br/>Source = LegacyUrl, ExpiresAt"]
    ROW --> R(["launchId + form"])
```

### Launch lifecycle

```mermaid
stateDiagram-v2
    [*] --> Active: POST survey-launches/legacy
    Active --> Active: GET form or PUT response
    Active --> Expired: ExpiresAt passed
    Expired --> Active: page re-mints from the captured query, typed answers kept
    Expired --> Deleted: cleanup hosted service
    Deleted --> [*]
```

The re-mint creates a new row; the arrow back to Active stands for the page's view, not for reviving the old row.

### Save

```mermaid
flowchart TD
    S(["PUT survey-launches/id/response"]) --> L{"Launch found<br/>and not expired?"}
    L -->|no| X1(["404: page re-mints<br/>from captured query"])
    L -->|yes| V{"Mode = View?"}
    V -->|yes| X2(["Refused: read-only"])
    V -->|no| C["Structural checks<br/>regex enforced, required log-only, Q5"]
    C --> T["Begin transaction"]
    T --> AL["sp_getapplock on survey, app,<br/>event, occurrence, person, Q4"]
    AL --> LK{"Existing response?<br/>server lookup, Q6"}
    LK -->|no| INS["Insert SurveyResponse<br/>and answers"]
    LK -->|yes| UPD["Update SurveyResponse<br/>upsert answers by QuestionId"]
    INS --> OC{"Occurrence survey?"}
    UPD --> OC
    OC -->|no| OB["Insert outbox row"]
    OC -->|yes| CM1["Commit"]
    OB --> CM2["Commit"]
    CM1 --> R(["surveyResponseId<br/>result page"])
    CM2 --> IN{"Inline callback<br/>short timeout"}
    IN -->|200| DONE["Mark outbox row delivered"]
    IN -->|failed| RT["Outbox service retries<br/>with backoff"]
    DONE --> R
    RT --> R
```

1. MIS calls (none expected at save) happen before the Unit of Work (`HttpServiceBase` refuses to send inside one).
2. In one transaction: lock the lookup key (`sp_getapplock` on survey + application + event + occurrence + person, fixing Q4); find the existing response the link names (event, and person when given, or occurrence; none without them, Q2 fixed); insert or update `dbo.SurveyResponse`; upsert answers by `QuestionId` (none deleted, as legacy); write the completion outbox row (non-occurrence only); commit.
3. After commit, try the callback once inline with a short timeout so the host sees *Completed* when the user closes the dialog, as today; on failure the outbox hosted service retries with backoff. The body is serialized with explicit PascalCase names and UTC `CompletionDate`, matching Newtonsoft's output.

### Configuration

| Key | Purpose |
|-----|---------|
| `LegacySurveyEntry:Enabled` | Turns the anonymous endpoints on (off by default; on per environment at cutover; off again is the first step of retirement) |
| `LegacySurveyEntry:SecretKey` | ERS shared AES key, environment variable only |
| `LegacySurveyEntry:DefaultApplicationId` | Legacy `DefaultSurveyResponseApplicationId` |
| `LegacySurveyEntry:FamilyInfoSurveyIds` | Legacy `FamilyInfoSurveyIds` |
| `LegacySurveyEntry:LaunchLifetime` | e.g. 12 hours (a dialog can stay open long) |
| `SurveyDropDowns:PujyaSaintListCode`, `PujyaSaintCategoryId`, `KathaSevakRoleName` | MIS sources of the Pujya Saint and KathaSevak drop downs; shared with host launches, so not under `LegacySurveyEntry` |
| `SurveyCallbacks:Applications[]` | `ApplicationId`, `Url` (HTTPS, external), `Endpoint`, `Headers` (values via environment), copied from the legacy deployment's `SurveyCallBackApplication` settings; `SurveyCallbacks:InlineTimeout` (5 s) and `MaxAttempts` (12) |

Every `LegacySurveyEntry:*` key goes with the legacy entry; `SurveyDropDowns` and `SurveyCallbacks` stay.

### New MIS calls

gss-api's `IMisService` has entities, entity children and geo levels, but not: position by id, department by id, KathaSevak positions, Pujya Saint list. Add them as Core + Infrastructure + Business methods with caching per the existing pattern (`[RelativePath]` endpoint keys, envelope helpers).

## Security Position

State this plainly to the owners before cutover: **v1 keeps the legacy trust model.** Whoever has (or edits) an EMS URL can answer as that person, as today. What changes:

| Better than legacy | Unchanged |
|--------------------|-----------|
| Save cannot retarget another response, event or person (context is server-side, Q6) | Identity still comes from the URL |
| ERS key lives only in gss-api (environment variable), never in tracked settings | ERS cipher is still unauthenticated AES-CBC |
| Framing limited to EMS/ERS origins (`frame-ancestors`) | EMS URL is plain text |
| Rate limiting, structured logs with correlation id, no identity in API URLs | Callback secrets reuse the hosts' existing values until rotated |
| Callback retried through an outbox | |

Rate limits on the anonymous endpoint must allow event venues where many members share one NAT address. Without sign-in, ApiPipeline.NET keys every legacy request by client IP (IPv6 by `/64`), and two policies apply: `legacy-entry` (60 opens a minute) on the open, and `global` (100 requests a minute, the ceiling every request also passes) on all four routes. One respondent costs about 3 to 5 requests (open, up to 3 design images, save), so one address gets roughly 20 to 30 respondents a minute per pod. Limits are per pod, so 3 replicas roughly triple that. A partition resolver keyed by launch ID is not an option: the ID is chosen by the caller until it is looked up, and the package forbids keying on caller-chosen values. When a venue needs more, raise `PermitLimit` of `global` and `legacy-entry` in that environment (`ApiPipeline__RateLimiting__Policies__0__PermitLimit` and `...__3__PermitLimit`, by their order in `appsettings.json`), and watch 429s (ApiPipeline.NET's rate-limit rejection metric). The page answers a 429 with "try again in a minute", not an error.

The real fix stays the launch-ticket plan in [survey-host-embedding.md](survey-host-embedding.md#recommendation): hosts mint launches app-to-app and the frame signs in with SSO. Because v1 already uses `dbo.SurveyLaunch` and the same respond endpoints, that move only changes who mints the launch.

## Step-by-Step Plan

Each step ends shippable; nothing reaches users until the routing switch in Step 6. gss-api and gss-ui work runs in parallel once Step 0 is done; the gss-ui page needs the API contract from Step 2.

```mermaid
flowchart LR
    S0["Step 0<br/>Decide and prepare<br/>quirks, shared database,<br/>secrets, host settings,<br/>parity fixtures"]
    subgraph ApiTrack["gss-api track"]
        S1["Step 1<br/>Foundation<br/>launch and outbox tables,<br/>response repositories,<br/>MIS calls, callback client"]
        S2["Step 2<br/>Legacy entry<br/>parser, endpoints,<br/>MIS options, tests"]
    end
    subgraph UiTrack["gss-ui track"]
        S3["Step 3<br/>Hosted survey<br/>bindings, answers,<br/>value formats"]
        S4["Step 4<br/>Legacy entry page<br/>routes, raw query,<br/>headers, e2e"]
    end
    S5["Step 5<br/>Parity on QA"]
    S6["Step 6<br/>Cutover per environment"]
    S7["Step 7<br/>Retire GSS.UI"]
    S0 --> S1 --> S2 --> S5
    S0 --> S3 --> S4 --> S5
    S2 -.->|"API contract"| S4
    S5 --> S6 --> S7
```

### Step 0: Decide and prepare

1. Agree the [Legacy Quirks](#legacy-quirks-to-decide) choices and the [Security Position](#security-position).
2. Confirm gss-api runs on the legacy GSS database (or that response tables are shared). Without it, v1 cannot replace legacy.
3. Collect from the legacy deployment: production `SecretKey`, `DefaultSurveyResponseApplicationId`, `FamilyInfoSurveyIds`, `SurveyCallBackApplication` (store in the secrets store, not in git).
4. Agree with the EMS and ERS teams the `Gss:SurveyUrl` value per environment (and `GSSUrl` of the ems-ui build).
5. Capture parity fixtures from legacy on QA (see [Parity Testing](#parity-testing)).

### Step 1: gss-api foundation

1. Migration `GSS-0xx`: `dbo.SurveyLaunch` (with `Source`, context columns, `Mode`, `HostTheme`, `PrefillJson`, `ExpiresAt`) and `dbo.SurveyCompletionOutbox`; add both scripts and hashes to `KnownScripts`.
2. Launch cleanup hosted service (pattern of `IdempotencyCleanupHostedService`).
3. Response repositories for `dbo.SurveyResponse` / `dbo.SurveyResponseAnswer` (legacy tables: `datetime` columns, `IsDeleted`; read with the legacy lookup rules).
4. New MIS methods (position, department, KathaSevak, Pujya Saint) with caching.
5. `SurveyCallbackApplications` options with startup validation; typed callback client with HttpResilience.NET; outbox delivery hosted service.

### Step 2: gss-api legacy entry

1. `LegacySurveyQuery` (plain and encrypted, legacy binding rules, quirk switches) with unit tests built from real URLs of both hosts.
2. `LegacySurveyEntryController`: `POST /api/v1/survey-launches/legacy`, `GET .../legacy/{launchId}/form`, `PUT .../legacy/{launchId}/response`, `GET .../legacy/{launchId}/assets/{assetId}`; anonymous, `LegacyUrl` launches only; rate-limit policy `legacy-entry`.
3. External drop-down options ported from `SurveyEntryController.GetQuestionResponses` (the division/region/center/zone walk), returned with the form.
4. Server validation: structural always; required/regex log-only behind a switch.
5. Integration tests: create, update, view mode refuses save, anonymous survey, occurrence (no callback), double submit (one row), expired launch, decrypt failure, callback retry.

### Step 3: gss-ui hosted survey

1. `HostedSurveyComponent` over `SurveyRenderComponent` (bindings, existing answers, prefill, external options, view-only, anonymous option, value serialization). Shared with the long-term embed plan.
2. Screenshot tests keep Preview, Design step, `/embed/surveys` and the new page identical in survey mode.

### Step 4: gss-ui legacy entry page

1. Routes, raw query capture, `LegacySurveyEntryPage`, result and error pages, re-mint on expiry, all behind `LEGACY_ENTRY_ROUTES` and `provideLegacyEntry()`.
2. `_redirects` and `_headers` rules for `/embed/legacy/*` per environment.
3. e2e tests with a plain EMS URL and an encrypted ERS URL against the mock backend; a test that the router never rewrites the raw query.

### Step 5: Parity on QA

1. Run the parity suite (below) against QA with both apps live; open each host's real dialogs with its QA `Gss:SurveyUrl` pointed at gss-ui.
2. Fix differences until the answer rows and callback bodies match the fixtures.

### Step 6: Cutover per environment

1. Turn on `LegacySurveyEntry:Enabled` in gss-api, add the hosts' origins to `frame-ancestors`, then the EMS and ERS teams change `Gss:SurveyUrl`; watch logs, outbox failures and host status for one event cycle.
2. Dev → QA → UAT → production.

### Step 7: Retire legacy `GSS.UI`

1. Stop the MVC app (keep the image for one more cycle). Optionally add R1 on the old host for stray links (bookmarks, emails).
2. Rotate the callback credentials and the ERS key (the key change is a coordinated ERS + gss-api settings change, so plan it with the launch-ticket move).

Retiring the legacy entry itself, once the hosts are on launch tickets, is a separate, later step: [Retiring the Legacy Entry](#retiring-the-legacy-entry).

## Parity Testing

Build a fixture set on QA **before** writing the save code, from legacy itself:

- **Surveys**: one per question type (Text Box, Text Area, Date, Time, Drop Down, Multiple CheckBox, Single Checkbox, Multiple Radio Button, Rating Options, Rating Star, Rating Slider, Reorder Response Options, Center/Zone/Region/KathaSevak/Pujya Saint drop-downs), plus field rules, multi-language, anonymous Yes and Optional, a `FamilyInfoSurveyIds` survey, an occurrence survey.
- **URLs**: real EMS and ERS URLs for those surveys (with and without `eid`, `prid`, `pid`, occurrence, view mode).
- **Expected output**: after submitting each through legacy, record the `dbo.SurveyResponse` / `dbo.SurveyResponseAnswer` rows (excluding identities and times) and the callback request (point a callback entry at a request recorder).

Then the same URLs and the same answers through v1 must produce equal rows and equal callback bodies and headers. Keep the fixtures as gss-api integration tests (rows, callback) and gss-ui unit tests (value serialization per control).

## Rollout and Rollback

```mermaid
flowchart LR
    subgraph Env["Each environment in turn: Dev, QA, UAT, Production"]
        A["Turn on<br/>LegacySurveyEntry:Enabled"] --> B["Hosts change<br/>Gss:SurveyUrl to gss-ui"]
        B --> C{"One event cycle:<br/>callback failures, status drift,<br/>rows match fixtures?"}
        C -->|problem| RB["Roll back:<br/>old Gss:SurveyUrl"]
        RB --> FX["Fix and re-run parity"]
        FX --> B
    end
    C -->|healthy| N["Next environment"]
    N --> RET["After production:<br/>stop GSS.UI, rotate secrets,<br/>optional redirect for stray links"]
```

- Both apps write the same tables in the same way, so switching back is only restoring the old `Gss:SurveyUrl`; responses saved by either app open in the other.
- Rollback trigger: callback failures above the legacy baseline, host status drift, or any answer row that differs from the fixtures.
- Keep legacy deployed (idle) until one full event cycle passes in production.

## Retiring the Legacy Entry

The legacy entry is a bridge: once every host mints launches app to app and frames `/embed/surveys/{id}`, it goes. It is built so that this is a deletion, not a refactor.

```mermaid
flowchart LR
    A["v1 live<br/>hosts frame /embed/legacy"] --> B["Host moves to launch<br/>Gss:UiUrl + Gss:ApiUrl"]
    B --> C{"No 3210 log for<br/>any host's application<br/>over one event cycle?"}
    C -->|no| B
    C -->|yes| D["LegacySurveyEntry:Enabled = false<br/>one more cycle, reversible"]
    D --> E["Delete the legacy-only code<br/>gss-ui and gss-api"]
    E --> F["Hosts delete Gss:SurveyUrl,<br/>ERS deletes SecretKey"]
```

### How it is kept easy

| Rule | gss-ui | gss-api |
|------|--------|---------|
| One way in | `...LEGACY_ENTRY_ROUTES` in `app.routes.ts`, `provideLegacyEntry()` in `app.config.ts` | `LegacySurveyEntryController` (all anonymous routes, `survey-launches/legacy`), one DI line for `LegacySurveyEntryService` |
| Legacy-only code named `Legacy*` and kept together | `features/surveys/legacy-entry/` (page, matcher, serializer, `LegacyEntryApi`), `mock/handlers/legacy-entry.handler.ts` | `LegacySurveyEntryController`, `LegacySurveyEntryService`, `LegacySurveyQuery`, `LegacySurveyContext`, `CreateLegacySurveyLaunchDto` and its validator, `LegacySurveyEntryOptions` |
| Shared code knows no legacy names | `HostedSurveyComponent`, `data/answer-values.ts`, `data/survey-launch.model.ts`, `DESIGN_IMAGE_LOADER` | `SurveyLaunchService` takes a `SurveyLaunchAccess` instead of checking `LegacyUrl`; MIS drop-down settings are `SurveyDropDowns`, not `LegacySurveyEntry`; `SurveyLaunchRecord.Source` has no default |
| Hosting rules marked | One `/embed/legacy/*` line in `_redirects`, one marked block in `_headers` | One rate-limit policy, `legacy-entry` |
| Kill switch | none needed (the API answers 404) | `LegacySurveyEntry:Enabled = false`: every legacy route answers 404, nothing else changes |
| Usage signal | | Log EventId 3210 per survey open, with `ApplicationId`: a host whose application no longer appears has moved |

### Delete list

gss-ui:

1. `src/app/features/surveys/legacy-entry/`, and the `LEGACY_ENTRY_ROUTES` and `provideLegacyEntry()` lines.
2. `src/app/mock/handlers/legacy-entry.handler.ts` and its spec, and its two lines in `mock-backend.interceptor.ts`.
3. The `/embed/legacy/*` line in `public/_redirects`, the marked block in `public/_headers`, the legacy test in `scripts/check-routing.test.mjs`.
4. `npm run i18n:extract` (drops `app.route.legacySurvey`); the legacy section of `docs/embedding.md`.

gss-api:

1. `Api/Controllers/LegacySurveyEntryController.cs`; the `legacy-entry` policy in `appsettings.json`.
2. `Business/Services/LegacySurveyEntryService.cs`, `Services/Interfaces/ILegacySurveyEntryService.cs` and its DI line; `Helpers/LegacySurveyQuery.cs`, `Models/LegacySurveyContext.cs`, `DTOs/CreateLegacySurveyLaunchDto.cs`, `Validators/CreateLegacySurveyLaunchDtoValidator.cs`.
3. `Util/Models/LegacySurveyEntryOptions.cs`, `ConfigurationKeys.LegacySurveyEntry`, its registration in `ConfigurationExtensions` and the `LegacySurveyEntry` section of `appsettings.json`.
4. Tests: `LegacySurveyEntryApiIntegrationTests`, `LegacySurveyQueryTests`, the `LegacySurveyEntry` cases of `ServiceOptionsValidationTests`.
5. This document: mark it historical, or remove it with its lines in `.docs/README.md` and `DocumentationTests`.

Keep: `dbo.SurveyLaunch` (no migration; `LegacyUrl` rows expire and the hourly cleanup removes them), the `LegacyUrl` constant if old rows are still reported on, `SurveyLaunchService`, `SurveyExternalOptionsService` with its MIS calls, the outbox and callback client. A search for `LegacySurveyEntry|LegacySurveyQuery|legacy-entry|embed/legacy` in both repositories must then find nothing outside history.

## Open Questions

1. **Shared database.** Does gss-api use the legacy GSS database in every environment? (Also open question 3 of [survey-host-embedding.md](survey-host-embedding.md#open-questions).)
2. **Host settings.** Where `Gss:SurveyUrl` is set per environment for ems-api and ers-api (appsettings or environment variables), and whether ems-ui's `GSSUrl` admin link changes in the same release.
3. **Callback URLs.** Legacy settings hold plain `http://` and IP addresses; gss-api's `[ExternalHttpsUrl]` rule refuses those. Are HTTPS host names available for the ems-api and ers-api hooks from gss-api's network?
4. **ERS occurrences and familyinfo.** Do ERS URLs ever carry `surveyOccurrenceId`, `familyinfo` or `isViewOnlyMode`? No caller was found in ers-api or ers-ui; the ERS mobile app may use them (Q1).
5. **Frame origins.** Full list of EMS and ERS UI origins per environment, including the ERS mobile web view, for `frame-ancestors`.
6. **Other callers.** Does anything else link to `SurveyEntry/Detail` or `SurveyEntry/SurveyDetail` (emails, reports, other apps)? They keep reaching the old host; an optional R1 redirect there (to `/embed/legacy/...`) covers them, and their origins need `frame-ancestors` only if they frame it.

## Implementation Status

Built on 2026-11-30 (branch `vpatel/gssv2` in gss-api, working tree of gss-ui, new `gss-host` demo app):

| Part | Where | What |
|------|-------|------|
| Tables | `GSS-014` migration | `dbo.SurveyLaunch` (context per launch, `Source`, `Mode`, `ExpiresAt`) and `dbo.SurveyCompletionOutbox` |
| Endpoints | `LegacySurveyEntryController` | `POST /api/v1/survey-launches/legacy`, `GET .../legacy/{launchId}/form`, `PUT .../legacy/{launchId}/response`, `GET .../legacy/{launchId}/assets/{assetId}`; anonymous, 404 while `LegacySurveyEntry:Enabled` is false, rate policy `legacy-entry` on the POST |
| Opening | `LegacySurveyEntryService` | Link to launch: parse or decrypt, position holder and role from MIS, application default, prefill from `familyinfo`, log 3210 per application; form, save and images through `SurveyLaunchService` with `LegacyUrl` access only |
| Link parsing | `LegacySurveyQuery` | Plain query with MVC binding rules; ERS cipher (IV + AES-CBC, Base64), lower-cased, keys case-insensitive (Q1 keeps value lower-casing, reads `surveyOccurrenceId`) |
| Form and save (shared) | `SurveyLaunchService`, `SurveyLaunchAccess` | Lookup only by the link's event or occurrence (Q2 fixed, still logged), `sp_getapplock` per lookup (Q4 fixed), context from the launch only (Q6 fixed), structural checks, required checks log-only (Q5), anonymous Yes/Optional, stored prefill; serves only the launches the caller's access allows |
| MIS drop downs | `SurveyExternalOptionsService` | Region, Center, Zone (position's assigned entities walked down), KathaSevak (role holders), Pujya Saint (person list, cached) |
| Callbacks | `SurveyCompletionService`, `SurveyCallbackService`, `SurveyCompletionOutboxHostedService` | Old `EventSurveyCompletion` body; one inline attempt, then retries (30 s doubling to 1 h, `MaxAttempts`); occurrence surveys send none |
| Settings | `LegacySurveyEntry`, `SurveyDropDowns`, `SurveyCallbacks` | Key and callback headers through the environment only |
| gss-ui | `features/surveys/legacy-entry/` (in through `LEGACY_ENTRY_ROUTES` and `provideLegacyEntry()`), `HostedSurveyComponent`, `answer-values.ts`, `survey-launch.model.ts` | `/embed/legacy` routes, raw-query serializer, legacy value formats (`MM/dd/yyyy`, `hh:mm AM`, comma-joined ids, `true`/`false`, star count), view-only, anonymity, re-open on expiry, `_redirects`/`_headers`, mock backend for the endpoints (mock-data dev server), `npm run start:host-demo` against the local gss-api |
| Demo host | `~/Projects/gss-new/gss-host` | EMS and ERS legacy links (built as their code builds them), new iframe, `<gss-survey>`, planned launch ticket |
| Survey Hosting | gss-ui `/surveys/hosting` (ASM `SURHOST`) | The same ways inside gss-ui, in every environment: legacy survey links (`/surveys/hosting/legacy`: one form of every parameter `LegacySurveyQuery` reads, loaded as a plain query or an encrypted one built with a key the person types; or pasted, either kind), iframe, in-page, `<gss-survey>`, planned launch ticket. A read-only sample: every legacy link is View only (a pasted encrypted link is decrypted with the typed key and made View only), and the popup opens it as a preview: the saved answers of the response the link names, answers checked on Submit, the thank-you page, nothing sent (gss-api refuses a save on a View launch anyway); the other ways are previews too |
| Tests | gss-api, gss-ui | Integration (EMS link save, update and callback; ERS decrypt, view-only, bad input; host down, entry off), parser with ERS's exact encryption code, `familyinfo` value types, payload, delivery, launch access by source and user, save lock name per lookup, save validator (null answers, repeats, sizes); gss-ui page, serializer, codecs, mock handler |

Not built yet: parity fixtures from legacy on QA (Step 0 and 5), server-side enforcement of required and regex answers (Q5), reorderable lists (the renderer shows options in a saved answer's order, else their stored order, and saves that order back unchanged), the `ems` look beyond a smaller font, and the launch-ticket host endpoints.

## References

- [survey-host-embedding.md](survey-host-embedding.md): today's integration and the long-term launch-ticket plan this builds on
- [survey-design-feature.md](../features/survey-design-feature.md): render endpoint and design assets
- [sso-authentication.md](sso-authentication.md): fallback policy and `[AllowAnonymous]` endpoints
- [resilience.md](resilience.md): outbound HTTP for the completion callback
- [idempotency-analysis.md](idempotency-analysis.md): Unit of Work and `sp_getapplock` patterns reused by the save
- gss-ui `docs/embedding.md` and `docs/deployment.md`: embed protocol, `_redirects`, `_headers`, CSP
- [MDN: CSP frame-ancestors](https://developer.mozilla.org/en-US/docs/Web/HTTP/Headers/Content-Security-Policy/frame-ancestors)
- [MDN: Referrer-Policy](https://developer.mozilla.org/en-US/docs/Web/HTTP/Headers/Referrer-Policy)
- [OWASP: Insecure Direct Object Reference Prevention](https://cheatsheetseries.owasp.org/cheatsheets/Insecure_Direct_Object_Reference_Prevention_Cheat_Sheet.html)
