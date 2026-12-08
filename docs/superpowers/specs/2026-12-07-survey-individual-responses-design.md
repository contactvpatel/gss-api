# Browse Individual Responses (Gap A2) Design

Gap A2 of [survey-feature-gap-analysis.md](../../../.docs/architecture/survey-feature-gap-analysis.md): browse individual responses. Spans gss-api and gss-ui. Builds on A1 ([survey-results-feature.md](../../../.docs/features/survey-results-feature.md), the Results page).

## Intent

A1 shows what a survey's respondents said in total. Owners also need to read what one person said: the whole response, as that person filled it in. A2 follows what Microsoft Forms and Google Forms do (decided): one response at a time, drawn as the survey with the person's answers, with "‹ 3 of 1,284 ›" arrows in the order responses arrived and a picker to jump to a respondent. Each response says who answered (unless anonymous) and when.

## Goals

- A Responses view beside the Summary on the Results page: one response at a time, read only, drawn exactly as the survey (sections, steps, side-by-side layout, theme, languages, field rules applied to the saved answers).
- Previous and Next arrows and "n of N", where n is the response's place in arrival order.
- A respondent picker listing every response as "n · name · entity · date", loading in pages as it scrolls, and a "Go to number" box.
- Who and when for each response: the respondent's name (from MIS) and entity, or "Anonymous"; when it was first saved and, if later, when it last changed.
- The URL names the response, so a reload, a bookmark or a shared link opens the same one.
- Works the same for 10 responses or 25,000: every request reads one page or one response.

## Non-goals

Separate gaps, built later:

- Deleting a response (A5), printing or a PDF of one (A10), export (A3), filters or segments (A6).
- Searching respondents by name. Names live in MIS, not in GSS, so a name search over every respondent would need every respondent's name from MIS. The picker scrolls and jumps by number instead.
- Answers to questions no longer on the survey. The response is drawn with the survey's current questions, as Microsoft Forms and Google Forms do; answers to removed questions are not shown.
- Editing a response, or its history: one stored response per respondent and context is updated in place, and only its current state exists.
- Polling. The Summary refreshes every 30 seconds; the Responses view loads on each navigation (which brings the current total) and on Refresh.

## Anti-goals

The feature fails, even if it works, if:

- an anonymous response can be traced to its respondent through anything the API returns;
- a page of the picker or one response is slow on a survey with a large legacy history;
- it changes a legacy table, view or procedure, or anything the legacy app reads;
- the browser receives more than one page of respondents or one response's answers at a time.

## Constraints

- **Read only, legacy tables.** `dbo.SurveyResponse`: `SurveyResponseId` (identity, so arrival order), `SurveyId`, `EventId`, `GeoLevelId`, `EntityId`, `DepartmentId`, `RoleId`, `PositionId`, `SurveyOccurrenceId`, `ApplicationId`, `PersonId`, `PersonEntityId`, `IsDeleted`, legacy `datetime` `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy`. `dbo.SurveyResponseAnswer`: `QuestionId`, `ResponseId`, `Value nvarchar(max)`, `IsDeleted`. No migration planned; an index only if measurement shows the need, as a new idempotent script.
- **Existing index:** `IX_SurveyResponse_SurveyId_IsDeleted (SurveyId, IsDeleted) INCLUDE (EventId, EntityId)`; the clustered key `SurveyResponseId` rides along, so counting and stepping by ID within a survey seek it. `IX_SurveyResponseAnswer_SurveyResponseId` serves one response's answers (`SurveyResponseRepository.GetAnswersAsync` already reads them).
- **Who a row names** (checked against the legacy links, [survey-host-embedding.md](../../../.docs/architecture/survey-host-embedding.md)): `CreatedBy` is the link's `uid`, the user who filled the answers in (a MIS person ID; `0` when the link had none). `PersonId` is the link's `prid`, sent only by ERS: the member the answers are about, who may be a family member; EMS never sends it, so every EMS row has `PersonId = NULL`, named survey or not. `EntityId` is the EMS context entity; `PersonEntityId` the ERS member's centre.
- **Anonymity.** A survey's anonymity is `No`, `Yes` or `Optional` (`SurveyLaunchService.GetAnonymityAsync`), and cannot change once answered. An anonymous save stores `PersonId = NULL` but still writes `CreatedBy` / `LastUpdatedBy` (`SurveyLaunchService.SaveResponseAsync`), and `PositionId` names one person's post. On an `Optional` survey a row with `PersonId = NULL` may be an anonymous choice or an EMS row without `prid`; nothing in the row tells them apart.
- **Names.** Person names come only from MIS `Person/Profile` (`IMisService.GetPersonProfilesAsync`, batched 100 per request). Entity names come from `dbo.MisEntity` (`EntityId`, `EntityName`), as in A1.
- **Drawing a response.** gss-ui already draws a survey read only with saved answers: `HostedSurveyComponent` with a `View` form (`survey`, `answers`, `externalOptions`, `mode`, `anonymity`) over `SurveyRenderComponent`'s `readOnly`. The survey itself comes from the existing `GET /surveys/{id}/render`. A MIS drop down shows a chosen value only if `externalOptions` holds it.
- **API conventions** (CLAUDE.md): `Response<T>`, `Result<T>`, `[AsmAuthorize]` SUR View plus department scope through `RejectSurveyAsync` (as A1), Dapper SQL in a repository, `PageSlice<T>` paging, `{id:int:min(1)}` route constraints, `[ClientCache]` on GETs, no `Task.WhenAll`, MIS called outside any Unit of Work.
- **UI conventions** (gss-ui README): standalone components, `injectQuery`, PrimeNG, `$localize` with Gujarati and Hindi drafts, the A1 Results route and header.

## Approaches

Three ways to move between responses were considered:

- **A. Step by position only:** the server returns "response n" and the total; the screen has only arrows. Least code, but no way to jump to a person, which both products offer.
- **B. Respondent list plus one response (chosen):** a paged list of respondents in arrival order (number, name, entity, date; names looked up in MIS once per page) and one response with its place, total and neighbours. Arrows step, a lazily loaded picker jumps. Same cost for any survey size; no name search.
- **C. Every respondent's name to the browser at once:** name search works, but it needs every respondent's name from MIS and a large download for a large survey. Dropped.

The user chose B.

## Design

### API

Two endpoints on a new `SurveyResponsesController`, route `api/v{version:apiVersion}/surveys/{id:int:min(1)}/responses`, both `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`, department-scoped through `RejectSurveyAsync`, `[ClientCache]`. A survey not found or out of scope is 404, as A1.

**`GET .../responses?page=1&pageSize=50`**: the respondents, in arrival order (`SurveyResponseId` ascending), active responses only (`IsDeleted = 0`). Page numbers from 1; `pageSize` 1 to 100, default 50 (validated, 400 otherwise). Returns the page, the total and whether another page follows. Each item:

| Field | Meaning |
| --- | --- |
| `surveyResponseId` | The response |
| `number` | Its place in arrival order, from 1 (`(page - 1) × pageSize + index + 1`) |
| `anonymous` | See Anonymity rules |
| `name` | Who filled it in: MIS name of `CreatedBy` ("First Middle Last", blanks skipped); null when anonymous, when `CreatedBy` is 0, or when MIS has no such person |
| `subjectName` | Whom it is about, when that is someone else: MIS name of `PersonId` when it is set and differs from `CreatedBy` (an ERS family member); else null |
| `entityName` | `dbo.MisEntity.EntityName` of `EntityId`, else of `PersonEntityId`; null when anonymous or not found |
| `created`, `lastUpdated` | First and last save (UTC) |

**`GET .../responses/{responseId:int:min(1)}`**: one response. 404 when it is not an active response of this survey.

| Field | Meaning |
| --- | --- |
| `surveyResponseId`, `number`, `total` | The response, its place in arrival order and the number of active responses |
| `previousId`, `nextId` | The neighbouring active responses by ID; null at either end |
| `anonymous`, `name`, `subjectName`, `entityName`, `created`, `lastUpdated` | As in the list |
| `answers` | `[{ questionId, responseId, value }]`, the active answers, one per question (the first by answer ID, as the launch form reads them) |
| `externalOptions` | For each MIS drop-down question answered, the chosen value only: `{ value, label }`, labelled from `dbo.MisEntity` (Region, Center, Zone) or the MIS person name (KathaSevak, Pujya Saint Name), else `#<id>` |

The survey itself (questions, sections, rules, design, languages, anonymity) is the existing `GET /surveys/{id}/render`, loaded once by the page, not repeated per response.

**Reads.** A new read-only repository (`ISurveyResponsesReadRepository` or methods on a new results repository; builder's call) with: a page of responses with the total (`SurveyId = @SurveyId AND IsDeleted = 0 ORDER BY SurveyResponseId OFFSET … FETCH …`, joined to `dbo.MisEntity`); one response with its number (`COUNT(*)` of active IDs at or below it), total, previous and next IDs; and the response's answers (`GetAnswersAsync` exists). Each is a seek on `IX_SurveyResponse_SurveyId_IsDeleted`; measure on the A1 seeded data (25,000 responses) before deciding an index.

**Names.** The service asks MIS for the page's (or the response's) `CreatedBy` and `PersonId` values of named rows (non-zero, distinct) in one `GetPersonProfilesAsync` call, after the database reads and outside any transaction. If MIS fails, the names are left null and the response says `namesUnavailable: true`; the list and the response still load (design call: a respondent list that disappears when MIS is down is worse than one without names; the failure is logged once at Warning).

**Anonymity rules** (design call, the safe reading of the data above). A response is anonymous when the survey's anonymity is `Yes`, or it is `Optional` and the row's `PersonId` is null (an EMS row on an `Optional` survey is therefore shown anonymous: its names are hidden rather than risk naming someone who chose anonymity); on a `No` survey no response is anonymous. For an anonymous response `name`, `subjectName` and `entityName` are null and MIS is not asked for it. No endpoint returns any ID of a person, position or role (`CreatedBy`, `LastUpdatedBy`, `PersonId`, `PositionId`, `RoleId`), nor `PersonEntityId`, `EventId` or `SurveyOccurrenceId` as IDs: a named response is identified by the names and entity name only.

### UI

- The Results page (`/surveys/:id/results`) gets two tabs: **Summary** (A1, unchanged) and **Responses**. Routes: `/surveys/:id/results` (Summary) and `/surveys/:id/results/responses/:responseId`; `/surveys/:id/results/responses` opens the first response, or says "No responses yet".
- The Responses tab, top to bottom:

  ```text
  [Summary] [Responses]
  ‹  12 of 1,284  ›     [ 12 · Ramesh Patel · Bochasan · 7 Dec 2026  ▾ ]   Go to # [____]   [Refresh]
  Ramesh Patel (for Mira Patel) · Bochasan · Submitted 7 Dec 2026, 10:30 · Last changed 8 Dec 2026, 09:12
  ┌──────────────────────────────────────────────┐
  │ the survey, read only, with Ramesh's answers │
  └──────────────────────────────────────────────┘
  ```

- Arrows are buttons ("Previous response", "Next response"), disabled at the ends. "n of N" uses the response's `number` and `total`. The picker is a PrimeNG select with lazy virtual scrolling over the list endpoint, 50 per page, each option "n · name · entity · date" ("n · Anonymous · date" for anonymous ones, "n · Name not found · entity · date" when MIS had no name or `CreatedBy` was 0). "Go to number" accepts 1 to N, finds the response through the page holding it, and navigates.
- Each navigation changes the URL (replace, not a new history entry per arrow click is the builder's call) and loads that response; the survey render is loaded once. A response deleted meanwhile (404) shows "This response no longer exists" with a link to the first response. A failed load shows the A1 load-error with Retry.
- The respondent line shows "name (for subjectName)" when the response is about someone else.
- The response is drawn with `HostedSurveyComponent` in `View` mode (its Save never runs), so it looks exactly as the respondent saw it, field rules included. That mode adds the note "This survey is open to view only. Answers cannot be changed." under the survey; it stays (harmless, and true).
- When `namesUnavailable` is true, a note says "Names could not be loaded from MIS".
- All text through `$localize`, Gujarati and Hindi drafts; dates as A1 (`medium`).

### Docs

- New `.docs/features/survey-responses-feature.md` from the feature template (or a Responses part in `survey-results-feature.md`; builder's call), added to `.docs/README.md` and `DocumentationTests.ApprovedTopics` if new.
- gss-ui README "Results" paragraph and `docs/api-contract.md`.
- Gap analysis: A2 row "Built" and tracking row Done.

## Left to the Builder

- Repository shape and names, DTO names, and whether the list and the single response share a query helper.
- Whether arrow navigation replaces the URL or pushes history.
- The tab component (PrimeNG Tabs or two router links styled as tabs).
- Whether to cache MIS names (a short Caching.NET entry per person ID set is allowed; not required).
- Exact copy for the notes, following the existing tone.
