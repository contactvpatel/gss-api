# Survey Results Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [How Each Control Stores Its Answer](#how-each-control-stores-its-answer)
  - [Other Features That Read the Response Tables](#other-features-that-read-the-response-tables)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Read](#order-of-checks-on-a-read)
  - [What Counts](#what-counts)
  - [Question Kinds](#question-kinds)
  - [Reads](#reads)
  - [Performance](#performance)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

`GET api/v1/surveys/{id}/results/summary` returns a survey's response summary: the number of responses, when the last one was saved, and for each current question how it was answered (counts per option, averages, the latest typed answers). It reads the answers that both GSS and the GSS web app that shares this database save, aggregated in SQL, so the response stays small whatever the survey's size. The gss-ui Results page polls it every 30 seconds while it is open. Gap A1 of the [survey feature gap analysis](../architecture/survey-feature-gap-analysis.md).

The slice writes nothing. It reads the legacy `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` tables in one SQL batch, with `dbo.Response` and `dbo.MisEntity` for names, and the survey's current questions and sections through the [surveys](surveys-feature.md) feature. There are no filters: the summary covers everything the survey has collected, as Microsoft Forms and Google Forms show it. Individual responses are [survey-responses-feature.md](survey-responses-feature.md).

## Data Model

The feature adds no table, migration or index. Every table it reads comes from `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`), the production copy; the response rows are written by the GSS web app that shares this database, by EMS and ERS through the old survey links, and by the [legacy survey entry](../architecture/survey-legacy-url-compatibility.md).

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.SurveyResponse` | Read only | The survey's active responses: their number, the newest `LastUpdated`, and the order of the latest answers. |
| `dbo.SurveyResponseAnswer` | Read only | The active answers of those responses, aggregated per question. |
| `dbo.Response` | Read only | Names of answered options no longer offered, and of ranked options, **deleted ones included**, so a label is never lost. |
| `dbo.MisEntity` | Read only | Names of the answered Region, Center and Zone drop downs. A local copy of MIS entities. |
| `dbo.Survey` | Read only | Scope check and the survey being active (`ISurveyService.GetDetailAsync`). |
| `dbo.SurveyTemplate`, `dbo.Question`, `dbo.QuestionResponse`, `dbo.Code` (and the question reads of [surveys-feature.md](surveys-feature.md)) | Read only | The survey's current questions in survey order, their types, settings and offered options. |
| `dbo.Section` | Read only | Names of the sections the questions are in (active sections only). |

MIS is never called: person drop downs show as `#<id>`.

### Relationships

```mermaid
erDiagram
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Question ||--o{ SurveyTemplate : "FK_SurveyTemplate_Question"
    Question ||--o{ QuestionResponse : "FK_QuestionResponse_Question"
    Response ||--o{ QuestionResponse : "FK_QuestionResponse_Response"
    SurveyResponse ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_SurveyResponse"
    Question ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_Question"
    Response |o--o{ SurveyResponseAnswer : "ResponseId or IDs in Value (no FK)"
    MisEntity |o--o{ SurveyResponseAnswer : "ResponseId of an organization drop down (no FK)"

    SurveyResponse {
        int SurveyResponseId PK
        int SurveyId FK "IX_SurveyResponse_SurveyId_IsDeleted (SurveyId, IsDeleted)"
        bit IsDeleted
        datetime LastUpdated
    }
    SurveyResponseAnswer {
        int SurveyResponseAnswerId PK
        int SurveyResponseId FK "IX_SurveyResponseAnswer_SurveyResponseId"
        int QuestionId FK "IX_SurveyResponseAnswer_QuestionId"
        int ResponseId "nullable, no FK"
        nvarchar_max Value
        bit IsDeleted
    }
    SurveyTemplate {
        int SurveyTemplateId PK
        int SurveyId FK
        int QuestionId FK
        int SectionId FK "nullable"
        int QuestionOrder
        bit IsDeleted
    }
    Response {
        int ResponseId PK
        nvarchar_512 Name
        bit IsDeleted "not filtered here"
    }
    MisEntity {
        int EntityId PK "PK_Global_Entity_EntityId"
        varchar_64 EntityName
    }
```

Only the columns that matter here are shown. Answers are matched to the survey's **current** questions by `QuestionId`, not through `SurveyTemplate`: an answer to a question no longer on the survey is aggregated by nothing that is shown.

### How Each Control Stores Its Answer

| Question types | Stored as |
| --- | --- |
| Drop Down, Multiple Radio Button, Rating Options, Rating Slider, external drop downs | `ResponseId` = the chosen option (or MIS entity or person); a Rating Slider without options stores `Value` = its position, 1 to 5 |
| Multiple CheckBox | `Value` = comma list of option IDs |
| Ranking | `Value` = comma list of option IDs in the respondent's order |
| Single Checkbox | `Value` = `true` / `false` (a legacy row may hold the Checked or Unchecked option's `ResponseId`) |
| Rating Star | `Value` = number of stars, `0` for none |
| Number, Decimal, Currency | `Value` = the number as text |
| Text Box, Text Area, Email, Phone, Date, Time, Date Time | `Value` = the text |
| Consent | `Value` = `Agreed` |
| Signature | `Value` = the drawn image as text |

### Other Features That Read the Response Tables

| Reader | What it reads |
| --- | --- |
| Responses browse ([survey-responses-feature.md](survey-responses-feature.md)) | The same active rows, one response at a time, with respondent names. |
| Export ([survey-response-export-feature.md](survey-response-export-feature.md)) | Every active response and answer, to Excel or CSV. |
| Surveys ([surveys-feature.md](surveys-feature.md#basic-information)) | Whether a survey is answered: an answered survey can't be deleted or change its anonymity. |
| Responses ([responses-feature.md](responses-feature.md#when-a-survey-uses-a-response)) | Answers by question, to protect options that collected answers point at. |
| Reports of the GSS web app that shares this database (`GSS-003`/`GSS-004` procedures such as `SurveyData` and `SurveyDataDump`) | Every column, for its own reports. |

## Endpoints

The route is versioned (`api/v{version}/surveys/{id}/results/summary`) and returns the `Response<T>` envelope. It needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/results/summary` | View | 200; `[ClientCache]` (an unchanged summary answers a poll with 304) | 403, 404 |

The response holds:

| Field | Content |
| --- | --- |
| `surveyId`, `responseCount` | The survey and its active responses |
| `lastResponseAt` | The newest response's `LastUpdated`, as stored, sent as UTC; null without responses |
| `questions` | One entry per current question in survey order: `surveyTemplateId`, `questionId`, `name`, `questionTypeName`, `sectionId`, `sectionName`, `answeredCount`, `kind`, then the members of its kind (`options`, `otherCount`, `stars`, `ranking`, `numbers`, `currencyCode`, `decimalPlaces`, `latest`; the others are empty or null) |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: filters (date, entity, answer), per-response data (see [survey-responses-feature.md](survey-responses-feature.md)) and every typed answer (only the latest 5).

## Business Rules

### Request Validation

The request has no body and no query parameters; the route constraint is the only input check.

### Order of Checks on a Read

```mermaid
flowchart TD
    A["GET /surveys/{id}/results/summary"] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SUR View?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Department scope resolved<br/>(own + ASM granted)?"}
    D -- no --> R403b[403 Access denied]
    D -- yes --> E{"Survey in a manageable department?"}
    E -- no --> R404[404, same as a missing ID]
    E -- yes --> F{"Survey active?<br/>(detail and question reads)"}
    F -- no --> R404b[404]
    F -- yes --> G[("Questions, sections,<br/>then one aggregate batch")]
    G --> OK["200 (304 on a matching If-None-Match)"]
```

The reads run one after another, outside a transaction: a survey edited or answered between them is summarised as it is on the next request.

### What Counts

- A response is a `dbo.SurveyResponse` row of the survey with `IsDeleted = 0`, from any application, event, occurrence or person.
- An answer is a `dbo.SurveyResponseAnswer` row with `IsDeleted = 0` of such a response, with a `ResponseId` or a `Value` holding more than spaces. A value over 400 bytes (a signature) counts by its length without being read through.
- Counts are responses, not rows: a duplicate legacy answer row, or an option listed twice in one answer, counts once (`COUNT(DISTINCT SurveyResponseId)`).
- Questions are the survey's current questions. Answers to a question removed from the survey are not shown; answers to an option no longer offered are, with `offered: false`.
- Percentages are of `answeredCount`. The API sends counts and the UI works out the percentages. For `Stars`, `answeredCount` counts only answers of 1 star up to the question's most, so `0` and out-of-range values are no answer.

### Question Kinds

`SurveyResultKinds.For` maps the question's type name (case-insensitive, trimmed) to its kind:

| `kind` | Question types | Members |
| --- | --- | --- |
| `Choice` | Drop Down, Multiple Radio Button | `options`: offered options in display order (zero counts kept), then answered options no longer offered, by ID |
| `Scale` | Rating Options, Rating Slider | `options`, as `Choice`; a slider without options lists its positions 1 to 5 (named by number, `responseId` 0) |
| `MultiChoice` | Multiple CheckBox | `options`; a response counts once per ticked option |
| `Switch` | Single Checkbox | `options`: Checked and Unchecked, each counting both `true`/`false` values and legacy option IDs |
| `Stars` | Rating Star | `stars`: `average` of the counted answers (2 places, 0 without answers) and `distribution` from 1 star to the number of the question's options, else its `ratingCount` setting (default 5), as the form draws it |
| `Ranking` | Ranking | `ranking`: each option's `averagePosition` (1 = first, 2 places), best first, then by ID |
| `Number` | Number, Decimal, Currency | `numbers` (`average`, `min`, `max`; null without numeric answers), `decimalPlaces` (0 for Number, else the setting, default 2), `currencyCode` (Currency only, default USD), `latest` |
| `Text` | Text Box, Text Area, Email, Phone, Date, Time, Date Time | `latest` |
| `Consent`, `Signature`, `Other` | Consent, Signature, any other type | `answeredCount` only; a signature's image is never returned |
| `External` | Region, Center, Zone, KathaSevak, Pujya Saint Name Drop Down | `options`: the 10 most chosen (then by ID), then `otherCount` for the rest |

- `latest` holds up to 5 newest answers (by the response's `LastUpdated`, then answer ID), as stored, each cut to 200 characters plus `…`.
- **Numbers** are the trimmed value read as `decimal(28, 6)`; values that are not numbers (`12abc`, `1,000`) or longer than 100 characters are left out of `numbers` but still count as answered.
- **Lists.** A Multiple CheckBox list with any character other than digits, commas and spaces, or over 4,000 characters, is left out whole; empty items (`3,,4`) are skipped. A Ranking list must be digits and commas only with no empty item, else it is left out whole.
- **Names.** An option no longer offered (also in a ranking) is named from `dbo.Response` (deleted ones included), else `#<id>`. Region, Center and Zone come from `dbo.MisEntity`; KathaSevak and Pujya Saint Name answers, and IDs `dbo.MisEntity` does not hold, show as `#<id>` (no MIS call is made).
- **Value counts** (`Switch`, `Stars`, a slider without options) group the trimmed, lower-cased value of up to 64 characters.

### Reads

| Part | Where | Query | Rule |
| --- | --- | --- | --- |
| Scope | Controller → `ISurveyService.IsInDepartmentsAsync` | `Survey` by ID, `DepartmentId IN (...)` | 404 for a survey outside the manageable departments, like a missing one |
| Survey | `SurveyResultsService` → `GetDetailAsync` | `Survey` ⟕ `SurveySubType` ⟕ `Code`, `IsDeleted = 0` | 404 when missing or deleted |
| Questions | `ISurveyQuestionService.GetAsync` | As `GET /surveys/{id}/questions` | 404 when the survey was deleted between the reads |
| Sections | `ISectionRepository.FindByIdsAsync` | `Section` by the questions' distinct `SectionId`s, `IsDeleted = 0`; none without sections | `sectionName` null for a deleted section |
| Aggregates | `SurveyResultsRepository.GetAsync` with `SurveyResultKinds.Query` | One batch, below | One result set per aggregate |

The aggregate batch, on one read connection:

| Step | SQL | Used by |
| --- | --- | --- |
| `#r` | `SurveyResponse` by `SurveyId`, `IsDeleted = 0` (`IX_SurveyResponse_SurveyId_IsDeleted`) | everything |
| `#a` | One pass over their active `SurveyResponseAnswer` rows: `ResponseId`, `Answered`, and `Value` only for questions whose value is aggregated (a list or ranking cut to 4,000 characters, any other to 201) | everything below |
| Totals | `COUNT(*)`, `MAX(LastUpdated)` over `#r` | `responseCount`, `lastResponseAt` |
| Answered | distinct responses with an answer, per question | `answeredCount` |
| Options | distinct responses per `ResponseId`, ⟕ `Response`, ⟕ `MisEntity` | `Choice`, `Scale`, `Switch`, `External` |
| Values | distinct responses per lower-cased value | `Switch`, `Stars`, slider positions |
| List items | `STRING_SPLIT` of Multiple CheckBox lists, ⟕ `Response` | `MultiChoice` |
| Positions | `OPENJSON` of Ranking lists, average position, ⟕ `Response` | `Ranking` |
| Numbers | `TRY_CONVERT(decimal(28, 6))`, count, average, min, max | `Number` |
| Latest | `ROW_NUMBER()` per question by `LastUpdated`, answer ID, top 5 | `Number`, `Text` |

The read carries `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so the page's 30-second poll costs a full read but sends no body while nothing changed.

### Performance

`SurveyResultsRepository` runs one batch: the survey's active responses into `#r`, one pass over their active answers into a narrow `#a`, then one result set per aggregate from `#a`. Measured on 25,000 responses and 2.85 million answers, for a survey of 5,000 responses with 10 questions: about 0.7 s, against 2.2 s for one pass per aggregate. A survey with few answers seeks `IX_SurveyResponseAnswer_SurveyResponseId` (45 logical reads in the same database); for a survey holding a large share of the table, SQL Server prefers one scan of `dbo.SurveyResponseAnswer`. No index was added: answers are read with their `Value` (`nvarchar(max)`), which no index can cover. Question ID lists of 10 or more are sent as one `STRING_SPLIT` parameter, so every list size shares a plan.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| Get the summary | View |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)).

- A survey of another department answers 404, the same as a missing ID, so IDs cannot be probed (`SurveyScopedControllerBase.RejectSurveyAsync`).
- The summary never says who answered. Typed answers (`latest`) are shown for anonymous surveys too.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
GET /api/v1/surveys/42/results/summary
```

```json
{
  "succeeded": true,
  "message": "Survey results summary retrieved successfully",
  "data": {
    "surveyId": 42,
    "responseCount": 2,
    "lastResponseAt": "2026-12-02T10:30:00Z",
    "questions": [
      {
        "surveyTemplateId": 7,
        "questionId": 101,
        "name": "Attending",
        "questionTypeName": "Drop Down",
        "sectionId": null,
        "sectionName": null,
        "answeredCount": 2,
        "kind": "Choice",
        "options": [
          { "responseId": 5, "name": "Yes", "count": 2, "offered": true },
          { "responseId": 6, "name": "No", "count": 0, "offered": true }
        ],
        "otherCount": 0,
        "stars": null,
        "ranking": [],
        "numbers": null,
        "currencyCode": null,
        "decimalPlaces": null,
        "latest": []
      },
      {
        "surveyTemplateId": 8,
        "questionId": 102,
        "name": "How was the sabha?",
        "questionTypeName": "Rating Star",
        "sectionId": null,
        "sectionName": null,
        "answeredCount": 2,
        "kind": "Stars",
        "options": [],
        "otherCount": 0,
        "stars": { "average": 4.5, "distribution": [0, 0, 0, 1, 1] },
        "ranking": [],
        "numbers": null,
        "currencyCode": null,
        "decimalPlaces": null,
        "latest": []
      }
    ]
  }
}
```

A poll with the previous `ETag` while nothing changed:

```http
GET /api/v1/surveys/42/results/summary
If-None-Match: W/"..."
```

```http
HTTP/1.1 304 Not Modified
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyResultsAggregate.cs](../../src/GSS.Core/Models/SurveyResultsAggregate.cs) (`SurveyResultsQuery`, `SurveyResultsAggregate` and its row types), [ISurveyResultsRepository.cs](../../src/GSS.Core/Interfaces/ISurveyResultsRepository.cs) |
| Infrastructure | [SurveyResultsRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResultsRepository.cs), registered in `DataAccessExtensions` |
| Business | [SurveyResultsService.cs](../../src/GSS.Business/Services/SurveyResultsService.cs), [SurveyResultKinds.cs](../../src/GSS.Business/Helpers/SurveyResultKinds.cs) (kinds and the aggregates each needs), [SurveyResultsMapper.cs](../../src/GSS.Business/Helpers/SurveyResultsMapper.cs) (pure mapping), [SurveyResultsSummaryDto.cs](../../src/GSS.Business/DTOs/SurveyResultsSummaryDto.cs) |
| Api | [SurveyResultsController.cs](../../src/GSS.Api/Controllers/SurveyResultsController.cs) (on `SurveyScopedControllerBase`) |

Service registration is in `Business/DependencyInjection.cs`.

## Testing

- Unit, `SurveyResultsMapperTests`: the type-name table; the aggregates each kind asks for; `Choice` offered options in order then removed ones; `Switch` counting `true` and legacy option IDs; `Stars` averages, distribution to the rating count, five slots without a setting, one per option; slider positions; `Ranking` best first; `Number` stats and settings; `Text` latest cut to 200; `External` top 10 with the rest, person drop downs by ID; `MultiChoice` answered count; a signature never carries values; questions in survey order with section names.
- Unit, `SurveyResultsServiceTests`: a missing survey 404; questions gone 404; the question kinds passed to the repository; section names; no section read without sections.
- Integration (needs SQL Server), `SurveyResultsRepositoryIntegrationTests`: responses and the last response; no responses; chosen options with names; list items ignoring malformed items; ranking positions, also on long values; numbers skipping non-numbers; values for switch and stars; latest values newest first, at most 5, cut; deleted responses and answers ignored; non-blank answers counted; 10 or more question IDs.
- Integration, `SurveyResultsApiIntegrationTests`: answers counted; no responses gives zero; an unknown survey 404; the same data 304.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No filters.** Always the whole survey (filters are gap A6).
- **Latest 5 only.** Every typed answer is browsed one response at a time ([survey-responses-feature.md](survey-responses-feature.md)).
- **Typed answers on anonymous surveys.** `latest` shows what was typed, which may itself name the respondent.
- **Legacy times.** `LastUpdated` is a legacy `datetime` that legacy rows may hold in server-local time; `lastResponseAt` and the order of `latest` inherit it.
- **Person drop downs by ID.** KathaSevak and Pujya Saint Name answers show `#<id>`.
- **Not a snapshot.** The question read and the answer aggregate are separate reads, so an answer saved between them shows on the next poll.
- **Every poll reads everything.** A 304 saves the body, not the read; a large survey polled by many open pages costs one aggregate batch per poll.

## References

- [surveys-feature.md](surveys-feature.md) for questions and their options
- [survey-responses-feature.md](survey-responses-feature.md) for individual responses
- [survey-response-export-feature.md](survey-response-export-feature.md) for exporting every answer
- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md) for gap A1
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
