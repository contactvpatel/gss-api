# Survey Responses Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.SurveyResponse Columns](#dbosurveyresponse-columns)
  - [dbo.SurveyResponseAnswer Columns](#dbosurveyresponseanswer-columns)
  - [Other Features That Read the Response Tables](#other-features-that-read-the-response-tables)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Read](#order-of-checks-on-a-read)
  - [Who Answered](#who-answered)
  - [Anonymity](#anonymity)
  - [Organization and Person Drop Downs](#organization-and-person-drop-downs)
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

`GET api/v1/surveys/{id}/responses` lists a survey's respondents a page at a time, and `GET api/v1/surveys/{id}/responses/{responseId}` returns one response: who answered and when, its place among the responses, its neighbours and its answers. The gss-ui Results page uses them for its Responses tab, which draws each response read-only as the survey, with "n of N" arrows and a respondent picker, as Microsoft Forms and Google Forms do. Gap A2 of the [survey feature gap analysis](../architecture/survey-feature-gap-analysis.md).

The slice writes nothing. It reads the legacy `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` tables, `dbo.MisEntity` for entity names, and the survey's anonymity and questions through the [surveys](surveys-feature.md) feature's services, and asks MIS `Person/Profile` for person names. The survey itself (questions, sections, rules, design) comes from `GET /surveys/{id}/render` ([survey-render-feature.md](survey-render-feature.md)).

## Data Model

The feature adds no table, migration or index. Every table it reads comes from `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`), the production copy; the rows are written by the GSS web app that shares this database, by EMS and ERS through the old survey links, and by the [legacy survey entry](../architecture/survey-legacy-url-compatibility.md).

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.SurveyResponse` | Read only | One row per response: who filled it in, who it is about, the entity and the times. Paged, counted and placed in arrival order (`SurveyResponseId`). |
| `dbo.SurveyResponseAnswer` | Read only | The answers of one response. |
| `dbo.MisEntity` | Read only | Names of the response's entity and of the answered Region, Center and Zone drop downs. A local copy of MIS entities. |
| `dbo.Survey` | Read only | Scope check, and the survey's anonymity (`SurveyAnonymousTypeId`), through `ISurveyService.GetDetailAsync`. |
| `dbo.Code`, `dbo.CodeGroup` | Read only | The anonymity code's name (`Yes`, `No`, `Optional`) and question type names. |
| `dbo.SurveyTemplate`, `dbo.Question` (and the question reads of [surveys-feature.md](surveys-feature.md)) | Read only | The survey's current questions, for the type of each answered question (one response only). |

MIS owns people, so `CreatedBy`, `LastUpdatedBy` and `PersonId` are MIS person IDs with no table or foreign key here. Names come from MIS `Person/Profile`, sent with the app's credentials only (no user token), at most 100 people per call.

### Relationships

```mermaid
erDiagram
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    SurveyOccurrence |o--o{ SurveyResponse : "FK_SurveyResponse_SurveyOccurrence"
    SurveyResponse ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_SurveyResponse"
    Question ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_Question"
    Response |o--o{ SurveyResponseAnswer : "ResponseId (no FK)"
    MisEntity |o--o{ SurveyResponse : "EntityId, PersonEntityId (no FK)"
    MIS_PERSON |o--o{ SurveyResponse : "CreatedBy, PersonId (no FK)"

    Survey {
        int SurveyId PK
        int DepartmentId "MIS department"
        int SurveyAnonymousTypeId "Code: Yes, No, Optional"
        bit IsDeleted
    }
    SurveyResponse {
        int SurveyResponseId PK "clustered; arrival order"
        int SurveyId FK "IX_SurveyResponse_SurveyId_IsDeleted (SurveyId, IsDeleted)"
        int EntityId "EMS context entity, nullable"
        int PersonEntityId "ERS member's centre, nullable"
        int PersonId "person it is about, nullable"
        int SurveyOccurrenceId FK "nullable"
        bit IsDeleted
        datetime Created
        int CreatedBy "who filled it in; 0 when unknown"
        datetime LastUpdated
        int LastUpdatedBy
    }
    SurveyResponseAnswer {
        int SurveyResponseAnswerId PK
        int SurveyResponseId FK "IX_SurveyResponseAnswer_SurveyResponseId"
        int QuestionId FK "IX_SurveyResponseAnswer_QuestionId"
        int ResponseId "nullable, no FK"
        nvarchar_max Value
        bit IsDeleted
    }
    MisEntity {
        int EntityId PK "PK_Global_Entity_EntityId"
        varchar_64 EntityName
    }
```

`MIS_PERSON` is not a table: it stands for the external MIS person. Only the columns that matter here are shown.

- `IX_SurveyResponse_SurveyId_IsDeleted` (`SurveyId`, `IsDeleted`, including `EventId`, `EntityId`) carries the clustered `SurveyResponseId`, so every page, count and place is read from it in ID order.
- `SurveyResponseAnswer.ResponseId` is the picked option of a single choice, or the chosen entity or person of an organization or person drop down; it is not a foreign key.

### dbo.SurveyResponse Columns

Only the columns this feature reads:

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyResponseId` | `int identity` | Clustered primary key (`PK_SurveyResponse`); arrival order. |
| `SurveyId` | `int` | The survey (`FK_SurveyResponse_Survey`). |
| `CreatedBy` | `int` | The user who filled it in (the link's `uid`, a MIS person ID); `0` when the link had none. Never returned. |
| `PersonId` | `int null` | The person the answers are about (ERS's `prid`, possibly a family member); null on every EMS row and on anonymous answers. Never returned. |
| `EntityId` | `int null` | The EMS context entity. Named through `dbo.MisEntity`. |
| `PersonEntityId` | `int null` | The ERS member's centre. Named when `EntityId` is null. Never returned. |
| `Created`, `LastUpdated` | `datetime` | Default `getdate()`; returned as UTC. Legacy rows may hold server-local time. |
| `IsDeleted` | `bit` | Only `0` rows are listed, counted or read. |

`EventId`, `GeoLevelId`, `DepartmentId`, `RoleId`, `PositionId`, `SurveyOccurrenceId`, `ApplicationId` and `LastUpdatedBy` are not read. See [survey-host-embedding.md](../architecture/survey-host-embedding.md) for the link parameters that fill them.

### dbo.SurveyResponseAnswer Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyResponseAnswerId` | `int identity` | Clustered primary key (`PK_SurveyResponseAnswer`). The lowest active one per question is returned. |
| `SurveyResponseId` | `int` | The response (`FK_SurveyResponseAnswer_SurveyResponse`). |
| `QuestionId` | `int` | The question (`FK_SurveyResponseAnswer_Question`). |
| `ResponseId` | `int null` | A single choice's option, or a drop down's entity or person ID. |
| `Value` | `nvarchar(max)` | Typed answers; a multiple choice's option IDs as text. |
| `IsDeleted` | `bit` | Only `0` rows are read. |

### Other Features That Read the Response Tables

| Reader | What it reads |
| --- | --- |
| Results ([survey-results-feature.md](survey-results-feature.md)) | Counts and per-question summaries of the same active rows. |
| Export ([survey-response-export-feature.md](survey-response-export-feature.md)) | Every active response and answer of a survey, with the same anonymity rule and MIS names, to Excel or CSV. |
| Surveys ([surveys-feature.md](surveys-feature.md#basic-information)) | Whether a survey is answered: an answered survey can't be deleted or change its anonymity. |
| Responses ([responses-feature.md](responses-feature.md#when-a-survey-uses-a-response)) | Answers by question, to protect options that collected answers point at. |
| Legacy survey entry ([survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md)) | Reads and writes the response of a launch. |
| Reports of the GSS web app that shares this database (`GSS-003`/`GSS-004` procedures such as `SurveyData` and `SurveyDataDump`) | Every column, for its own reports. |

## Endpoints

All routes are versioned (`api/v{version}/surveys/{id}/responses`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` and `{responseId}` have the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/responses?page=&pageSize=` | View | 200, a page in arrival order (`items` empty past the last page); `[ClientCache]` | 400, 403, 404 |
| `GET /surveys/{id}/responses/{responseId}` | View | 200; `[ClientCache]` | 403, 404 (survey missing, or not an active response of it) |

A respondent (list item) holds `surveyResponseId`, `number` (place in arrival order, from 1), `anonymous`, `name`, `subjectName`, `entityName`, `created` and `lastUpdated`. A page adds `page`, `pageSize`, `total`, `hasMore` and `namesUnavailable`. One response adds `total`, `previousId`, `nextId`, `answers` (`questionId`, `responseId`, `value`), `externalOptions` and `namesUnavailable`.

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/ASM outage), as described in [error-contract.md](../architecture/error-contract.md). A MIS outage never fails these reads (see [Who Answered](#who-answered)).

Not exposed: writing, deleting or restoring a response; search by name; filters by date, entity or answer; and an ID cursor. Answers are written only through survey launches.

## Business Rules

### Request Validation

`SurveyResponsesQueryValidator` checks the list's query in `ValidationFilter` before the action; a failure is 400 with one error per field, written `"{Field}: {message}"`.

| Field | Rule and message |
| --- | --- |
| `page` | Optional, default 1; at least 1 ("Page must be 1 or more.") |
| `pageSize` | Optional, default 50; from 1 to 100 ("Page size must be between 1 and 100.") |

One response takes no query; the route constraints are its only input check.

### Order of Checks on a Read

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SUR View?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Query passes validator?<br/>(list only)"}
    D -- no --> R400[400 field errors]
    D -- yes --> E{"Department scope resolved<br/>(own + ASM granted)?"}
    E -- no --> R403b[403 Access denied]
    E -- yes --> F{"Survey in a manageable department?"}
    F -- no --> R404[404, same as a missing ID]
    F -- yes --> G{"Survey active?<br/>(read its anonymity)"}
    G -- no --> R404b[404]
    G -- yes --> H{"Response active and of this survey?<br/>(one response only)"}
    H -- no --> R404c[404]
    H -- yes --> I[("Read rows, answers, entity names")]
    I --> J{"MIS names<br/>(named rows only)"}
    J -- MIS fails --> K["Names null,<br/>namesUnavailable: true"]
    J -- ok --> OK[200]
    K --> OK
```

The database reads come first, then one MIS call, outside any transaction.

### Who Answered

| Field | Rule |
| --- | --- |
| `name` | The MIS name of the respondent ("First Middle Last", blank parts left out): `CreatedBy`, or `PersonId` when `CreatedBy` is 0 (a link without a `uid`: the person the response is about is taken as having answered, rather than shown as unknown). Null when neither is set or MIS has no such person. |
| `subjectName` | The MIS name of `PersonId` when it is set and differs from the respondent (an ERS answer about a family member); else null. |
| `entityName` | The `dbo.MisEntity` name of `EntityId`, else of `PersonEntityId`; null when neither has a row. |

Names are asked of MIS once per request, for the distinct people of the named rows only (never 0), after the database reads and outside any transaction. If MIS fails, the names are null, `namesUnavailable` is true, the failure is logged once at Warning (EventId 3217) and the request still succeeds. A person MIS does not know leaves that name null with `namesUnavailable` false.

### Anonymity

The survey's anonymity is read from its `SurveyAnonymousTypeId` code name; any name other than `Yes` or `Optional`, or no code, counts as `No`.

| Survey anonymity | Row has `PersonId` | Response |
| --- | --- | --- |
| `No` | either | Named |
| `Yes` | either | Anonymous |
| `Optional` | yes | Named |
| `Optional` | no | Anonymous: an anonymous choice and an EMS row (EMS never sends a person) can't be told apart |

An anonymous response has `name`, `subjectName` and `entityName` null, `created` and `lastUpdated` cut to their UTC day (midnight), and its people are never sent to MIS. The day only, because a launch tells its host the exact time of every save together with the person, anonymous or not, so an exact time would match the response to that person at a glance; the UI shows that day in UTC, without a time. This hides the time, not the respondent: responses stay in arrival order (`number`, the page order, `previousId` and `nextId`), so anyone holding the host's records of who saved when can still line the two up in order. Like Microsoft Forms and Google Forms, GSS keeps arrival order; anonymity here means no name, subject or entity, not that a host-data holder cannot match a response.

No response of either endpoint carries a person, position or role ID (`CreatedBy`, `LastUpdatedBy`, `PersonId`, `PositionId`, `RoleId`), nor `PersonEntityId`, `EventId` or `SurveyOccurrenceId`.

### Organization and Person Drop Downs

`externalOptions` holds, for each answered drop down of the types below (by the question's current type), only the chosen value with its name, so the renderer shows it without loading every choice:

| Question type | Name from | When not found |
| --- | --- | --- |
| `Region Drop Down`, `Center Drop Down`, `Zone Drop Down` | `dbo.MisEntity` by `EntityId` | `#<id>` |
| `KathaSevak Drop Down`, `Pujya Saint Name Drop Down` | MIS `Person/Profile`, in the same call as the respondent's name | `#<id>` (also when MIS fails) |

Drop down names are given on anonymous responses too: they are answers, not the respondent.

### Reads

**List** (`GET /surveys/{id}/responses`):

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Query valid | `SurveyResponsesQueryValidator` | none | 400 |
| The survey is in a manageable department | Controller → `ISurveyService.IsInDepartmentsAsync` | `Survey` by ID, `DepartmentId IN (...)` | 404 |
| The survey is active; read its anonymity | `SurveyResponsesService` → `GetDetailAsync`, `GetLookupsAsync` | `Survey` by ID, `IsDeleted = 0`; `Code` ⋈ `CodeGroup` | 404 |
| The page and the total | `SurveyResponseBrowseRepository.GetPageAsync` | `OFFSET (page - 1) × pageSize FETCH pageSize` over `SurveyResponse` IDs by `SurveyId`, `IsDeleted = 0`, ordered by ID; then those rows ⟕ `MisEntity`; plus `COUNT(*)` | 200 |
| Names | `IMisService.GetPersonProfilesAsync` | MIS, named rows' people only | Null names and `namesUnavailable` on failure |

`number` is `(page - 1) × pageSize + position`; `hasMore` is `page × pageSize < total`. A page past the end is 200 with no items.

**One response** (`GET /surveys/{id}/responses/{responseId}`):

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The survey is in a manageable department, active; its anonymity | As for the list | As for the list | 404 |
| The response is active and of this survey; its place | `GetPlaceAsync` | `SurveyResponse` by ID, `SurveyId`, `IsDeleted = 0` ⟕ `MisEntity`; then the count up to it, the total, the previous and the next ID, all over `IX_SurveyResponse_SurveyId_IsDeleted` | 404 for a missing, deleted or other survey's response |
| Answers | `ISurveyResponseRepository.GetAnswersAsync` | `SurveyResponseAnswer` by `SurveyResponseId`, `IsDeleted = 0`, ordered by ID | The first per question, as the answer form reads them |
| Question types | `ISurveyQuestionService.GetAsync` | The survey's current questions | 404 when the survey was deleted between the reads |
| Drop down names | `GetEntityNamesAsync`, MIS | `MisEntity` by IDs; MIS with the respondent | `#<id>` when not found |

Both reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304.

### Performance

Every read seeks `IX_SurveyResponse_SurveyId_IsDeleted`, whose rows carry the clustered `SurveyResponseId`: a page is `OFFSET … FETCH` over that index's IDs plus a count, then reads the full rows and entity names for those IDs only (a deferred join), and a response's place is four counts and bounds over the same index. Skipping and counting still grow with the survey's size: on a 25,000-response survey among 250,000 rows, page 500 took about 5 ms (66 ms when the page read every skipped row too) and page 1 about 1 ms, warm cache, local SQL Server. One response's answers seek `IX_SurveyResponseAnswer_SurveyResponseId`.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| List respondents, get one response | View |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)).

- A survey of another department answers 404, the same as a missing ID, so IDs cannot be probed (`SurveyScopedControllerBase.RejectSurveyAsync`).
- A response ID of another survey answers 404 too.
- Anyone with `SUR` View on the survey's department sees every response of it, named as the survey's anonymity allows; there is no per-owner restriction.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

A page:

```http
GET /api/v1/surveys/42/responses?page=1&pageSize=2
```

```json
{
  "succeeded": true,
  "message": "Survey responses retrieved successfully",
  "data": {
    "items": [
      {
        "surveyResponseId": 901,
        "number": 1,
        "anonymous": false,
        "name": "Ramesh Patel",
        "subjectName": "Mira Patel",
        "entityName": "Bochasan",
        "created": "2026-12-07T10:30:00Z",
        "lastUpdated": "2026-12-08T09:12:00Z"
      },
      {
        "surveyResponseId": 905,
        "number": 2,
        "anonymous": true,
        "name": null,
        "subjectName": null,
        "entityName": null,
        "created": "2026-12-07T00:00:00Z",
        "lastUpdated": "2026-12-07T00:00:00Z"
      }
    ],
    "page": 1,
    "pageSize": 2,
    "total": 1284,
    "hasMore": true,
    "namesUnavailable": false
  }
}
```

One response, with MIS down:

```http
GET /api/v1/surveys/42/responses/901
```

```json
{
  "succeeded": true,
  "message": "Survey response retrieved successfully",
  "data": {
    "surveyResponseId": 901,
    "number": 1,
    "total": 1284,
    "previousId": null,
    "nextId": 905,
    "anonymous": false,
    "name": null,
    "subjectName": null,
    "entityName": "Bochasan",
    "created": "2026-12-07T10:30:00Z",
    "lastUpdated": "2026-12-08T09:12:00Z",
    "answers": [
      { "questionId": 7, "responseId": 31, "value": null },
      { "questionId": 9, "responseId": 1204, "value": null }
    ],
    "externalOptions": { "9": [{ "value": 1204, "label": "#1204" }] },
    "namesUnavailable": true
  }
}
```

A page size out of range:

```http
HTTP/1.1 400 Bad Request

{
  "succeeded": false,
  "message": "Validation failed",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 400, "message": "PageSize: Page size must be between 1 and 100." }]
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyResponseBrowse.cs](../../src/GSS.Core/Models/SurveyResponseBrowse.cs) (`SurveyResponseRow`, `SurveyResponsePageRows`, `SurveyResponsePlace`), [ISurveyResponseBrowseRepository.cs](../../src/GSS.Core/Interfaces/ISurveyResponseBrowseRepository.cs), `ISurveyResponseRepository.GetAnswersAsync`, `IMisService.GetPersonProfilesAsync` |
| Infrastructure | [SurveyResponseBrowseRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResponseBrowseRepository.cs), registered in `DataAccessExtensions`; the answers read in [SurveyResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResponseRepository.cs); the MIS call in [MisService.cs](../../src/GSS.Infrastructure/Services/External/MisService.cs) |
| Business | [SurveyResponsesService.cs](../../src/GSS.Business/Services/SurveyResponsesService.cs), [SurveyRespondents.cs](../../src/GSS.Business/Helpers/SurveyRespondents.cs) (anonymity, respondent, subject, full name), `SurveyAnonymity` in [SurveyLaunchValues.cs](../../src/GSS.Business/Helpers/SurveyLaunchValues.cs), [SurveyResponseBrowseDto.cs](../../src/GSS.Business/DTOs/SurveyResponseBrowseDto.cs) |
| Api | [SurveyResponsesController.cs](../../src/GSS.Api/Controllers/SurveyResponsesController.cs) (on `SurveyScopedControllerBase`), [SurveyResponsesQuery.cs](../../src/GSS.Api/Models/SurveyResponsesQuery.cs), [SurveyResponsesQueryValidator.cs](../../src/GSS.Api/Validators/SurveyResponsesQueryValidator.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators are discovered by assembly scanning.

## Testing

- Unit, `SurveyRespondentsTests`: anonymity by survey setting and row; the people to name on a named, an anonymous and an optional survey, never 0; a response without a filler credited to the person it is about; full names without blank parts; anonymity from the code name.
- Unit, `SurveyResponsesServiceTests`: a missing survey 404 (page and one response); respondent and subject named; the last page has no more; an optional survey hides rows without a person and never sends their IDs; an anonymous survey has no names, no entity and no MIS call; anonymous rows give the day only, named rows the time; `CreatedBy` 0 with and without a person; MIS failure leaves names null and flagged; an unknown response 404; answers first per question with the place; drop down answers labelled.
- Integration (needs SQL Server), `SurveyResponseBrowseRepositoryIntegrationTests`: active responses in arrival order with the total; the entity from `EntityId`, else `PersonEntityId`; number, total and neighbours; another survey's or a deleted response is null; only known entity names.
- Integration, `SurveyResponsesApiIntegrationTests`: a page; bad paging 400; one response with neighbours; another survey's response 404; no person ID in any response.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No name search.** Names live in MIS; the picker scrolls and jumps by number.
- **EMS rows on Optional surveys are anonymous.** Their names are hidden because an anonymous choice cannot be told apart.
- **Current questions only.** Answers to questions no longer on the survey are returned but not drawn, and their drop down names are not looked up.
- **Current state only.** A response is updated in place; there is no history.
- **Offset paging.** Skipping and counting grow with the survey's size, and a response added between two page reads shifts later pages by one.
- **Legacy times.** `Created` and `LastUpdated` are legacy `datetime` values that legacy rows may hold in server-local time; they are returned as UTC as stored.
- **Legacy indexing.** `IX_SurveyResponse_SurveyId_IsDeleted` and the answer indexes come from production; this feature adds none ([database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).

## References

- [survey-results-feature.md](survey-results-feature.md) for the response summary
- [survey-response-export-feature.md](survey-response-export-feature.md) for exporting the responses
- [survey-render-feature.md](survey-render-feature.md) for drawing the survey a response answers
- [survey-host-embedding.md](../architecture/survey-host-embedding.md) for the legacy link parameters
- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md) for gap A2
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
