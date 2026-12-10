# Survey Response Export Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.SurveyResponseExport Columns](#dbosurveyresponseexport-columns)
  - [Other Features That Read the Export Table](#other-features-that-read-the-export-table)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [Download Now](#download-now)
  - [Queue a Background Export](#queue-a-background-export)
  - [Build a Background Export](#build-a-background-export)
  - [Cleanup](#cleanup)
  - [Reads](#reads)
  - [Rows and Columns](#rows-and-columns)
  - [People and Anonymity](#people-and-anonymity)
  - [Answers](#answers)
  - [File Formats](#file-formats)
  - [Performance](#performance)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A survey's responses can be taken out as one Excel (`.xlsx`) or CSV file, one row per response and one column per question, as Microsoft Forms and Google Forms export them. The gss-ui Results page offers two ways. Gap A3 of the [survey feature gap analysis](../architecture/survey-feature-gap-analysis.md).

- **Download now**: `GET api/v1/surveys/{id}/responses/export` builds the file during the request, for a survey of up to 5,000 responses (`ISurveyResponseExportService.DownloadNowLimit`).
- **Prepare in the background**: `POST api/v1/surveys/{id}/responses/exports` queues an export of the caller's, for up to 100,000 responses (`BackgroundLimit`). A hosted service on any pod builds it, and the caller downloads it from their exports for 7 days.

The limits exist because names come from MIS 100 people per call, one call after another, and the file is built in memory.

The file is built from the legacy response tables, read only, with the same anonymity rule and names as the Responses tab ([survey-responses-feature.md](survey-responses-feature.md)). The only table the feature writes is its own, `dbo.SurveyResponseExport`.

## Data Model

The feature adds one table, `dbo.SurveyResponseExport`, in `GSS-023` (`20261208-100000-GSS-023-Survey-Response-Export.sql`). It is new, so the GSS web app that shares this database and pods still on older code never read it. Every other table comes from `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`), the production copy, and is read only here.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.SurveyResponseExport` | Read and write | One row per background export: its state, its requester, its attempts and lease, then its file. |
| `dbo.SurveyResponse` | Read only | The survey's active responses in arrival order (`SurveyResponseId`), counted for the limits. |
| `dbo.SurveyResponseAnswer` | Read only | The responses' active answers, 500 responses at a time. |
| `dbo.Response` | Read only | Names of options a question no longer lists, deleted ones included. |
| `dbo.MisEntity` | Read only | The response's entity name, and names of answered Region, Center and Zone drop downs. |
| `dbo.Survey` | Read only | Scope check, the survey's name and anonymity (`SurveyAnonymousTypeId`), through `ISurveyService`. |
| `dbo.Code`, `dbo.CodeGroup` | Read only | The anonymity code's name (`Yes`, `No`, `Optional`) and question type names. |
| `dbo.SurveyTemplate`, `dbo.Question` (and the question reads of [surveys-feature.md](surveys-feature.md)) | Read only | The survey's current questions in survey order, with their options: the columns. |

MIS owns people, so `RequestedBy`, `CreatedBy` and `PersonId` are MIS person IDs with no table or foreign key here. Names come from MIS `Person/Profile`, at most 100 people per call.

### Relationships

```mermaid
erDiagram
    Survey ||--o{ SurveyResponseExport : "FK_SurveyResponseExport_Survey"
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    SurveyResponse ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_SurveyResponse"
    Question ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_Question"
    Response |o--o{ SurveyResponseAnswer : "ResponseId (no FK)"
    MisEntity |o--o{ SurveyResponse : "EntityId, PersonEntityId (no FK)"
    MIS_PERSON |o--o{ SurveyResponseExport : "RequestedBy (no FK)"
    MIS_PERSON |o--o{ SurveyResponse : "CreatedBy, PersonId (no FK)"

    SurveyResponseExport {
        int SurveyResponseExportId PK "PK_SurveyResponseExport, clustered"
        int SurveyId FK "IX_SurveyResponseExport_SurveyId_RequestedBy (SurveyId, RequestedBy)"
        nvarchar_10 Format "CK_SurveyResponseExport_Format"
        nvarchar_20 Status "CK_SurveyResponseExport_Status"
        int RequestedBy "MIS person"
        datetime2_3 NextAttemptAt "IX_SurveyResponseExport_Pending, filtered"
        datetime2_3 ExpiresAt "IX_SurveyResponseExport_ExpiresAt"
        varbinary_max Content
    }
    Survey {
        int SurveyId PK
        int DepartmentId "MIS department"
        nvarchar_250 Name "the file name"
        int SurveyAnonymousTypeId "Code: Yes, No, Optional"
        bit IsDeleted
    }
    SurveyResponse {
        int SurveyResponseId PK "clustered; arrival order"
        int SurveyId FK "IX_SurveyResponse_SurveyId_IsDeleted (SurveyId, IsDeleted)"
        int EntityId "nullable"
        int PersonEntityId "nullable"
        int PersonId "nullable"
        int CreatedBy "0 when unknown"
        bit IsDeleted
    }
    SurveyResponseAnswer {
        int SurveyResponseAnswerId PK
        int SurveyResponseId FK "IX_SurveyResponseAnswer_SurveyResponseId"
        int QuestionId FK "IX_SurveyResponseAnswer_QuestionId"
        int ResponseId "nullable, no FK"
        nvarchar_max Value
        bit IsDeleted
    }
    Response {
        int ResponseId PK
        nvarchar_512 Name
        bit IsDeleted
    }
```

`MIS_PERSON` is not a table: it stands for the external MIS person. Only the columns that matter here are shown; see [survey-responses-feature.md](survey-responses-feature.md#data-model) for the response tables.

- `IX_SurveyResponseExport_SurveyId_RequestedBy` includes `Format`, `Status` and `ExpiresAt`. It serves the caller's list and the pending check, and indexes the foreign key.
- `IX_SurveyResponseExport_Pending` is on `NextAttemptAt`, filtered `WHERE [Status] IN (N'Queued', N'Running')`, so the worker reads only exports still to build.
- `IX_SurveyResponseExport_ExpiresAt` serves the cleanup.
- Surveys are soft deleted, so `FK_SurveyResponseExport_Survey` never blocks a survey delete; a deleted survey's exports stay until they expire.

### dbo.SurveyResponseExport Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyResponseExportId` | `int identity` | Clustered primary key (`PK_SurveyResponseExport`); returned as `exportId`. |
| `SurveyId` | `int` | The survey exported (`FK_SurveyResponseExport_Survey`). |
| `Format` | `nvarchar(10)` | `xlsx` or `csv` (`CK_SurveyResponseExport_Format`). |
| `Status` | `nvarchar(20)` | `Queued`, `Running`, `Ready` or `Failed` (`CK_SurveyResponseExport_Status`). |
| `RequestedBy` | `int` | The caller's MIS person ID (the token's `pid`); only they list or download the export. |
| `RequestedAt` | `datetime2(3)` | UTC. |
| `Attempts` | `int` | Builds started so far (`DF_SurveyResponseExport_Attempts`, 0). |
| `NextAttemptAt` | `datetime2(3)` | UTC. While queued, when it is due; while running, when the building pod's lease runs out. |
| `CompletedAt` | `datetime2(3) null` | UTC; when it became `Ready` or `Failed`. |
| `ResponseCount` | `int null` | The responses in the file, once built. |
| `FileName` | `nvarchar(260) null` | Once built. |
| `Content` | `varbinary(max) null` | The file, once built. Read only by the download. |
| `LastError` | `nvarchar(400) null` | A short reason for the last failed attempt (never an exception message); not returned. |
| `ExpiresAt` | `datetime2(3)` | UTC; 7 days after the request. The row and its file are deleted after it. |

Every time is a `datetime2` written from the injected `TimeProvider`, so it is UTC and needs no conversion.

### Other Features That Read the Export Table

None. `dbo.SurveyResponseExport` is read and written only by this feature. The response tables it reads are listed with their other readers in [survey-responses-feature.md](survey-responses-feature.md#other-features-that-read-the-response-tables).

## Endpoints

All routes are versioned (`api/v{version}/surveys/{id}/responses`). Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` and `{exportId}` have the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/responses/export?format=xlsx\|csv` | View | 200, the file (`Content-Disposition: attachment`) | 400, 403, 404, 409 (over 5,000 responses), 502/503/504 (MIS) |
| `GET /surveys/{id}/responses/exports` | View | 200, `{ responseCount, downloadNowLimit, backgroundLimit, exports }` | 403, 404 |
| `POST /surveys/{id}/responses/exports` `{ "format": "xlsx" }` | View; `[Idempotent]` | 202, the export | 400, 403, 404, 409 (over 100,000 responses), 422 |
| `GET /surveys/{id}/responses/exports/{exportId}/file` | View | 200, the file | 403, 404 (not the caller's, not ready, expired, or another survey's) |

An export holds `exportId`, `format`, `status`, `requestedAt`, `completedAt`, `responseCount`, `fileName` and `expiresAt`; `exports` lists the caller's unexpired exports of the survey, newest first. A file is sent as `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` or `text/csv; charset=utf-8`; every other answer is the `Response<T>` envelope.

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/ASM outage), as described in [error-contract.md](../architecture/error-contract.md). The `[Idempotent]` POST can also answer 409 (the same key still running) and 422 (the same key with another body).

Not exposed: cancelling, deleting or retrying an export; seeing another user's exports; filters (by date, entity or answer) and choosing columns; and an email when an export is ready. GSS has no mail service, so the Results page lists the caller's exports.

## Business Rules

### Request Validation

`ValidationFilter` runs the validator before the action; a failure is 400 with one error per field, written `"{Field}: {message}"`.

| Input | Validator | Rule and message |
| --- | --- | --- |
| `format` query of `GET .../export` | `SurveyExportQueryValidator` | Required; `xlsx` or `csv`, exactly, lower case ("Format must be xlsx or csv.") |
| `format` of the `POST .../exports` body | `CreateSurveyExportDtoValidator` | The same rule and message |

The list and the file take no query or body; the route constraints are their only input check.

### Order of Checks on a Write

The one write is the POST. The reads run the same checks without the `Idempotency-Key` step.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SUR View?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Idempotency-Key (POST only)<br/>well-formed, not in progress, same body?"}
    D -- bad key --> R400a[400]
    D -- in progress --> R409a[409]
    D -- other body --> R422[422]
    D -- stored response --> REPLAY[Replay stored 202]
    D -- new key or none --> E{"Format passes validator?<br/>(download now, POST)"}
    E -- no --> R400b[400 field errors]
    E -- yes --> F{"Department scope resolved<br/>(own + ASM granted)?"}
    F -- no --> R403b[403 Access denied]
    F -- yes --> G{"Survey in a manageable department?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Survey active?<br/>(not checked by the file download)"}
    H -- no --> R404b[404]
    H -- yes --> I{"Responses within the limit?<br/>(download now, POST)"}
    I -- no --> R409b[409 Conflict]
    I -- yes --> J[("Queue the export (POST),<br/>build the file (download now),<br/>or read the list or file")]
    J --> OK[200 / 202]
```

Nothing calls MIS inside the POST's transaction: names are looked up only while a file is built, by the download now request or the hosted service, neither inside a Unit of Work.

### Download Now

`GET /surveys/{id}/responses/export?format=`:

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Format valid | `SurveyExportQueryValidator` | none | 400 |
| The survey is in a manageable department | Controller → `ISurveyService.IsInDepartmentsAsync` | `Survey` by ID, `DepartmentId IN (...)` | 404 "Survey not found" |
| The survey is active | `SurveyResponseExportService.ExportNowAsync` → `GetDetailAsync` | `Survey` by ID, `IsDeleted = 0` | 404 |
| At most 5,000 responses | `CountResponsesAsync` | `COUNT(*)` of `SurveyResponse` by `SurveyId`, `IsDeleted = 0` | 409 "The survey has more than 5,000 responses; prepare the export in the background." |
| The survey's questions | `ISurveyQuestionService.GetAsync` | The survey's current questions | 404 when the survey was deleted between the reads |
| Build the file | `BuildAsync` (see [Performance](#performance)) | Responses, answers, names | 502/503/504 when MIS fails; no file |

On success the file goes out with `Content-Disposition: attachment` and `Cache-Control: no-store`, and EventId 3220 is logged at Information with the survey, format, count and requester. Nothing is stored.

### Queue a Background Export

`POST /surveys/{id}/responses/exports`:

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Format valid | `CreateSurveyExportDtoValidator` | none | 400 |
| The survey is in a manageable department, active | As for download now | As for download now | 404 |
| At most 100,000 responses | `CountResponsesAsync` | As for download now | 409 "The survey has more than 100,000 responses, too many to export." |
| The caller has no queued or running export of the survey in the format | `FindPendingAsync` | `SurveyResponseExport` by `SurveyId`, `RequestedBy`, `Format`, `Status IN ('Queued', 'Running')`, newest | 202 with that export; nothing added |
| Add the export | `AddAsync` | `INSERT` with `Status = 'Queued'`, `Attempts = 0`, `RequestedAt` and `NextAttemptAt` = now, `ExpiresAt` = now + 7 days | 202 "Response export queued" |

The limit is checked when the export is queued, not again when it is built. EventId 3221 is logged at Information. With an `Idempotency-Key`, the insert and the stored response commit together, and a retry with the same key and body replays the 202.

### Build a Background Export

`SurveyResponseExportHostedService` runs on every pod: first 10 s after startup, then every 10 s. Each run builds at most one export, in its own scope, with no request token.

| Step | Where | Query | Result |
| --- | --- | --- | --- |
| Find due exports | `SurveyResponseExportService.RunDueAsync` → `GetDueAsync` | `TOP (5)` of `SurveyResponseExport` with `Status IN ('Queued', 'Running')` and `NextAttemptAt <= now`, by `NextAttemptAt` (`IX_SurveyResponseExport_Pending`) | Nothing due: the run ends |
| Claim one | `TryClaimAsync` | `UPDATE` setting `Status = 'Running'`, `Attempts + 1`, `NextAttemptAt` = now + 15 minutes, only while it is still due | Another pod claimed it first: try the next one |
| Too many attempts | `RunAsync` | The claim made it attempt 4 (each earlier attempt's pod stopped without an outcome) | `Failed`, "The export stopped 3 times."; nothing built |
| The survey is active, with its questions | `GetDetailAsync`, `ISurveyQuestionService.GetAsync` | As for download now | `Failed`, "The survey no longer exists." |
| Build the file | `BuildAsync` | As for download now | See below |
| Store it | `CompleteAsync` | `UPDATE` setting `Status = 'Ready'`, `FileName`, `Content`, `ResponseCount`, `CompletedAt`, `LastError = NULL` | EventId 3222 at Information |

- **A failed build** (MIS down, a database error) is logged at Warning (EventId 3223, with the exception). It is then queued again with `LastError` "MIS could not be reached." or "The export could not be built.", due a minute after it failed, however long the build ran. The third failed attempt is `Failed`, with `CompletedAt` = when it failed.
- **Only the attempt holding the export records a failure.** `RecordFailureAsync` writes only while the row is `Running` with `Attempts` equal to its claim. So a slow pod whose lease ran out can't undo a newer attempt or a ready file. Its build may still finish and store the file; the file is the same survey's export, so the later write wins.
- **A pod that stops while building** (shutdown cancels the build) records nothing. The export stays `Running` until its 15-minute lease runs out, then any pod claims it again as the next attempt.
- **A run that throws** outside a build (for example the database is down while finding due exports) is logged at Error (EventId 2221), and the next run tries again; the host keeps running.

### Cleanup

The same hosted service deletes expired exports on its first run, then once an hour, on each pod. `DeleteExpiredAsync` runs `DELETE TOP (500)` over `ExpiresAt <= now` (`IX_SurveyResponseExport_ExpiresAt`) and logs the count at Information (EventId 2220). Expired exports are already hidden from the list and the download, which filter on `ExpiresAt > now`.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET .../exports` | 404 for a survey outside the scope or deleted. Otherwise `responseCount` (the active responses now), the two limits, and the caller's exports of the survey with `ExpiresAt > now`, newest first, failed ones included. The query reads every column except `Content`. |
| `GET .../exports/{exportId}/file` | The file of the export with that ID, survey and `RequestedBy` = the caller, `Status = 'Ready'`, `ExpiresAt > now` and a stored `Content`. Anything else is 404 "Response export not found", so another user's export, a queued or failed one, and another survey's ID look the same. |

No read carries `[ClientCache]`: the list, the files and every error are sent with `Cache-Control: no-store`, so a browser never keeps a file or a stale status.

### Rows and Columns

- **Columns**: `#` (place in arrival order, from 1), `Submitted (UTC)`, `Last changed (UTC)`, `Name`, `For`, `Entity`, then one column per current question in survey order, headed by the question's text (trimmed).
- **Rows**: the survey's active responses in arrival order (`SurveyResponseId`).
- **Dates**: `Created` and `LastUpdated`, written as UTC as stored.

### People and Anonymity

The survey's anonymity comes from its `SurveyAnonymousTypeId` code name, as in [survey-responses-feature.md](survey-responses-feature.md#anonymity).

| Column | Named response | Anonymous response |
| --- | --- | --- |
| `Name` | MIS name of the respondent: `CreatedBy`, or `PersonId` when `CreatedBy` is 0. `Name not found` when MIS has no name; empty when neither ID is set. | `Anonymous` |
| `For` | MIS name of `PersonId` when it is set and differs from the respondent; else empty | Empty |
| `Entity` | The `dbo.MisEntity` name of `EntityId`, or of `PersonEntityId` when `EntityId` is null; empty without a row | Empty |
| `Submitted (UTC)`, `Last changed (UTC)` | Date and time | The UTC day only |

- A response is anonymous when the survey is `Yes`, or `Optional` with no `PersonId`. Its people are never sent to MIS.
- No person, position or role ID is ever written.
- **Names come from MIS, looked up once per export.** Each batch asks only for the people not asked before; a person MIS doesn't know is `Name not found`. If MIS fails, there is no file: download now answers with the external-service status (502/503/504), and a background export is tried again. A file never leaves names out.

### Answers

Each cell holds the first active answer per question (the lowest `SurveyResponseAnswerId`), as the answer form reads them, by the question's current type. A blank `Value` counts as no value, and a question with no answer is an empty cell. [survey-results-feature.md](survey-results-feature.md#how-each-control-stores-its-answer) shows how each type stores its answer.

| Question type | Cell |
| --- | --- |
| Drop Down, Multiple Radio Button, Rating Options, Single Checkbox with a legacy option ID, any type with a `ResponseId` not listed below | The option's name: from the question's current options, else `dbo.Response` (deleted options too), else `#<id>` |
| Multiple CheckBox, Ranking | Each item's option name, named the same way, joined by `;` and a space; Ranking in the stored order. Empty items are skipped and an item that is not an ID is written as it is. |
| Single Checkbox (`true`/`false`) | `Checked` / `Unchecked`; any other value as stored |
| Rating Star | The number of stars as a number; `0` is an empty cell; a value that is not a whole number as stored |
| Rating Slider or Rating Options without a `ResponseId` | Its position as a number, else as stored |
| Number, Decimal, Currency | A number when the value parses as one (`-12`, `1234.50`); else the text |
| Region, Center, Zone Drop Down | The `dbo.MisEntity` name, else `#<id>` |
| KathaSevak, Pujya Saint Name Drop Down | The MIS name, else `#<id>` |
| Consent | As stored (`Agreed`) |
| Signature | `Signed` (the image is never written) |
| Anything else (text, email, phone, date, time) | As stored |

Option, organization and person names are looked up only for IDs a batch's answers need and the questions don't already name, each ID once per export.

### File Formats

- **Excel**:
  - One sheet, `Responses`, with a bold, frozen header row and an auto filter. The first column is 8 wide and the others 24.
  - Numbers are number cells. Dates are date cells: `yyyy-mm-dd hh:mm`, or `yyyy-mm-dd` for anonymous responses.
  - Text is inline (no shared strings). Characters XML 1.0 can't hold are dropped, and text is cut to Excel's 32,767-character cell limit.
  - Written row by row with the Open XML SDK (`DocumentFormat.OpenXml` 3.5.1, `OpenXmlWriter`), and checked by its `OpenXmlValidator` in the unit tests.
- **CSV**:
  - UTF-8 with a byte order mark, so Excel shows Gujarati and Hindi; CRLF line ends; RFC 4180 quoting.
  - Text starting with `=`, `+`, `-`, `@`, tab or CR gets a leading `'`, so a spreadsheet doesn't run it as a formula. The headers get the same guard.
  - Numbers in invariant culture. Dates `yyyy-MM-dd HH:mm:ss`, or `yyyy-MM-dd` for anonymous responses.
- **File name**: `<survey name> - responses - <yyyy-MM-dd>.<xlsx|csv>`, with the UTC date of the build.
  - `\ / : * ? " < > |` and control characters become `_`, and the survey name is cut to 100 characters.
  - A blank survey name becomes `Survey`.

### Performance

A build reads the responses once: one query with their entity names, through `IX_SurveyResponse_SurveyId_IsDeleted`. Then, 500 responses at a time (`BatchSize`):

1. Read the batch's answers by response ID (`IX_SurveyResponseAnswer_SurveyResponseId`); 10 or more IDs go as one `STRING_SPLIT` parameter.
2. Look up the option, organization and person names the batch adds.
3. Write the rows.

So a build never holds every answer at once. The file is built in a `MemoryStream`. A background export's file is then stored in `Content`, and its download reads it whole.

The MIS calls run one after another, 100 people per call, and are the slowest part of a large named export. An anonymous survey asks MIS nothing.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| Download now, list exports, queue an export, download an export's file | View |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)).

- A survey of another department answers 404, the same as a missing ID, so IDs cannot be probed (`SurveyScopedControllerBase.RejectSurveyAsync`).
- Exports belong to their requester. The list and the file are filtered by `RequestedBy` = the caller's MIS person ID, so another user's export ID answers 404 even inside the same department.
- Anyone with `SUR` View on the survey's department can export every response of it, named as the survey's anonymity allows; there is no per-owner restriction.
- A caller without a numeric person ID (`pid`) can't export: the service throws, which is a 500. SSO always sets it.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.

## Request and Response Examples

Illustrative values; headers other than `Idempotency-Key` are omitted.

Queue an Excel export:

```http
POST /api/v1/surveys/42/responses/exports
Idempotency-Key: 5d1b0c1e-8f3a-4c2e-9b71-2a6e0d4c8f15
Content-Type: application/json

{ "format": "xlsx" }
```

```json
{
  "succeeded": true,
  "message": "Response export queued",
  "data": {
    "exportId": 7,
    "format": "xlsx",
    "status": "Queued",
    "requestedAt": "2026-12-08T10:00:00Z",
    "completedAt": null,
    "responseCount": null,
    "fileName": null,
    "expiresAt": "2026-12-15T10:00:00Z"
  }
}
```

The caller's exports, once it is built:

```http
GET /api/v1/surveys/42/responses/exports
```

```json
{
  "succeeded": true,
  "message": "Response exports retrieved successfully",
  "data": {
    "responseCount": 12840,
    "downloadNowLimit": 5000,
    "backgroundLimit": 100000,
    "exports": [
      {
        "exportId": 7,
        "format": "xlsx",
        "status": "Ready",
        "requestedAt": "2026-12-08T10:00:00Z",
        "completedAt": "2026-12-08T10:01:12Z",
        "responseCount": 12840,
        "fileName": "Youth Feedback - responses - 2026-12-08.xlsx",
        "expiresAt": "2026-12-15T10:00:00Z"
      }
    ]
  }
}
```

A CSV downloaded now (a named and an anonymous response):

```text
#,Submitted (UTC),Last changed (UTC),Name,For,Entity,Comments,Hall
1,2026-12-01 09:00:00,2026-12-01 09:00:00,Ramesh Patel,Mira Patel,Bochasan,More seating,Main
2,2026-12-01,2026-12-01,Anonymous,,,,Main; Annex
```

Download now on a large survey:

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "The survey has more than 5,000 responses; prepare the export in the background.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "The survey has more than 5,000 responses; prepare the export in the background." }]
}
```

An unknown format:

```http
HTTP/1.1 400 Bad Request

{
  "succeeded": false,
  "message": "Validation failed",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 400, "message": "Format: Format must be xlsx or csv." }]
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyResponseExport.cs](../../src/GSS.Core/Models/SurveyResponseExport.cs) (`SurveyResponseExportRecord`, `SurveyResponseExportStatus`, `SurveyResponseExportFile`), [ExportCell.cs](../../src/GSS.Core/Models/ExportCell.cs) (`ExportCell`, `ExportFormats`), [ISurveyResponseExportRepository.cs](../../src/GSS.Core/Interfaces/ISurveyResponseExportRepository.cs), [ITableFileWriterFactory.cs](../../src/GSS.Core/Interfaces/Services/ITableFileWriterFactory.cs) |
| Infrastructure | [SurveyResponseExportRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResponseExportRepository.cs), registered in `DataAccessExtensions`; [CsvTableFileWriter.cs](../../src/GSS.Infrastructure/Services/Export/CsvTableFileWriter.cs), [XlsxTableFileWriter.cs](../../src/GSS.Infrastructure/Services/Export/XlsxTableFileWriter.cs), [TableFileWriterFactory.cs](../../src/GSS.Infrastructure/Services/Export/TableFileWriterFactory.cs) (a singleton, registered in `DependencyInjection`); entity names through [SurveyResponseBrowseRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResponseBrowseRepository.cs); migration [20261208-100000-GSS-023-Survey-Response-Export.sql](../../src/GSS.Infrastructure/DbUp/Migrations/20261208-100000-GSS-023-Survey-Response-Export.sql) |
| Business | [SurveyResponseExportService.cs](../../src/GSS.Business/Services/SurveyResponseExportService.cs), [ISurveyResponseExportService.cs](../../src/GSS.Business/Services/Interfaces/ISurveyResponseExportService.cs) (the limits), [SurveyExportValues.cs](../../src/GSS.Business/Helpers/SurveyExportValues.cs) (headers, rows, cells), [SurveyRespondents.cs](../../src/GSS.Business/Helpers/SurveyRespondents.cs), [SurveyResultKinds.cs](../../src/GSS.Business/Helpers/SurveyResultKinds.cs), [SurveyResponseExportDto.cs](../../src/GSS.Business/DTOs/SurveyResponseExportDto.cs), [CreateSurveyExportDtoValidator.cs](../../src/GSS.Business/Validators/CreateSurveyExportDtoValidator.cs) |
| Api | [SurveyResponseExportsController.cs](../../src/GSS.Api/Controllers/SurveyResponseExportsController.cs) (on `SurveyScopedControllerBase`), [SurveyResponseExportHostedService.cs](../../src/GSS.Api/HostedServices/SurveyResponseExportHostedService.cs) (registered in `ServiceExtensions`), [SurveyExportQuery.cs](../../src/GSS.Api/Models/SurveyExportQuery.cs), [SurveyExportQueryValidator.cs](../../src/GSS.Api/Validators/SurveyExportQueryValidator.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators are discovered by assembly scanning.

## Testing

- Unit, `TableFileWriterTests`:
  - CSV: the byte order mark, quoting and CRLF; the formula guard; negative numbers; invariant dates and the day only; Gujarati round-trips.
  - Excel: one sheet with the header and typed cells; frozen and filtered header and date formats; passes `OpenXmlValidator`; characters XML cannot hold dropped and the cell limit.
  - An unknown format throws.
- Unit, `SurveyExportValuesTests`:
  - The headers.
  - Every answer kind: option names, lists in stored order, Single Checkbox (and its legacy option ID), stars and 0, slider position, numbers and unparsable numbers, text, signature, consent, organization and person drop downs, no answer.
  - The IDs to name.
  - Rows: who and for whom, the respondent's own row, an unknown name, no filler with and without a person, anonymous rows.
- Unit, `SurveyResponseExportServiceTests`:
  - Download now: missing survey 404; over the limit 409 without building; a row per response named from MIS; anonymous asks MIS nothing; answers in batches and MIS once per person; options the questions no longer list; MIS down gives no file; Excel is a workbook.
  - Queue: adds the caller's export; returns a pending one instead; over the background limit 409; missing survey 404.
  - The list with the limits; the caller's file, else 404.
  - The worker: claim, build and store; take the next when another pod claimed one; nothing due; a failure retried a minute after it failed, even after a slow build; the last attempt fails for good, stamped when it failed; a lease run out after the last attempt fails without building; a deleted survey fails.
  - Delete expired.
- Unit, `SurveyResponseExportHostedServiceTests`: a due export built every run; expired exports deleted once an hour.
- Integration (needs SQL Server), `SurveyResponseExportRepositoryIntegrationTests`:
  - Responses in arrival order with the entity; active answers in order; option names including deleted ones.
  - Exports added, found while pending and listed for their requester.
  - A claim only once until the lease runs out.
  - A completed file only for its requester until it expires.
  - A failure queued again or final; a failure of an attempt whose lease was taken over changes nothing; a failure after another attempt completed keeps the file.
  - Cleanup up to the limit.
- Integration, `SurveyResponseExportsApiIntegrationTests`:
  - A CSV with a row per response named from MIS, and an Excel workbook.
  - A bad format 400 (download now and POST); a missing survey 404.
  - Queue, build and download; another survey's file 404.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No filters.** An export always holds every response (gap A6).
- **Current questions only.** Answers to questions removed from the survey are not exported.
- **English words.** The fixed headers and the words written for answers (`Checked`, `Signed`, `Anonymous`, `Name not found`) are English.
- **No email.** A background export is seen only in the Results page's export list.
- **Anonymity hides the time, not the order.** Anonymous rows keep arrival order (`#`) and their day, as the Responses tab does ([survey-responses-feature.md](survey-responses-feature.md#anonymity)).
- **Limits are checked once.** The response count is checked before a download is built and when a background export is queued, so responses that arrive meanwhile are included, and a queued export may build somewhat over 100,000.
- **A pending export is not locked.** Two POSTs at once without the same `Idempotency-Key` can both find no pending export and queue two; both are built.
- **A deleted survey's file stays.** The file download checks the department and the requester, not `IsDeleted`, so a ready export of a survey deleted since stays downloadable until it expires.
- **Whole files in memory and in the database.** A file is built in memory, stored whole in `varbinary(max)` and read whole to download. Up to 100,000 responses keeps that bounded, but a wide survey's file can still be large.
- **One build at a time per pod.** Each pod builds one export per run and waits for it to finish; many large exports queued at once wait their turn.
- **Legacy times.** `Created` and `LastUpdated` are legacy `datetime` values that legacy rows may hold in server-local time; they are written as UTC as stored.

## References

- [survey-responses-feature.md](survey-responses-feature.md) for the Responses tab, the response tables and the anonymity rule
- [survey-results-feature.md](survey-results-feature.md) for the summary and how each control stores its answer
- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md) for gap A3
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [Open XML SDK](https://github.com/dotnet/Open-XML-SDK)
