# Survey Response Export Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Differences from the Legacy MVC Controller](#differences-from-the-legacy-mvc-controller)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A survey's responses can be taken out as one Excel (`.xlsx`) or CSV file, one row per response and one column per question, as Microsoft Forms and Google Forms export them. Gap A3 of the [survey feature gap analysis](../architecture/survey-feature-gap-analysis.md). Two ways, both offered by the gss-ui Results page:

- **Download now**: `GET /surveys/{id}/responses/export` builds the file during the request. Up to 5,000 responses (`ISurveyResponseExportService.DownloadNowLimit`).
- **Prepare in background**: `POST /surveys/{id}/responses/exports` queues an export; a hosted service builds it and the caller downloads it from their exports. Up to 100,000 responses (`BackgroundLimit`).

The limits exist because names come from MIS 100 people per call, one call after another, and the file is built in memory.

## Data Model

`dbo.SurveyResponseExport` (migration `GSS-023`) holds the background exports. The file itself is read from the legacy `dbo.SurveyResponse`, `dbo.SurveyResponseAnswer`, `dbo.Response` and `dbo.MisEntity` tables, read only.

| Column | Meaning |
| --- | --- |
| `SurveyId` | The survey exported (foreign key) |
| `Format` | `xlsx` or `csv` |
| `Status` | `Queued`, `Running`, `Ready` or `Failed` |
| `RequestedBy` | The caller's MIS person ID (the token's `pid`); only they see the export |
| `RequestedAt`, `CompletedAt`, `ExpiresAt` | UTC; `ExpiresAt` is 7 days after the request |
| `Attempts`, `NextAttemptAt` | Starts so far; when it is due, or, while running, when the building pod's lease runs out |
| `ResponseCount`, `FileName`, `Content` | The built file (`varbinary(max)`) |
| `LastError` | A short reason for the list (never an exception message) |

Indexes: `(SurveyId, RequestedBy)` for the list (also the foreign key), `NextAttemptAt` filtered to queued and running rows for the worker, `ExpiresAt` for the cleanup.

## Endpoints

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/responses/export?format=xlsx\|csv` | View | 200, the file (`Content-Disposition: attachment`) | 400 (format), 403, 404, 409 (over 5,000 responses), 502/503/504 (MIS) |
| `GET /surveys/{id}/responses/exports` | View | 200, `{ responseCount, downloadNowLimit, backgroundLimit, exports }` | 403, 404 |
| `POST /surveys/{id}/responses/exports` `{ "format": "xlsx" }` | View; `[Idempotent]` | 202, the export | 400 (format), 403, 404, 409 (over 100,000 responses) |
| `GET /surveys/{id}/responses/exports/{exportId}/file` | View | 200, the file | 403, 404 (not the caller's, not ready, expired, or another survey's) |

`format` is lower case, exactly. An export is `exportId`, `format`, `status`, `requestedAt`, `completedAt`, `responseCount`, `fileName`, `expiresAt`. Files are sent with `Cache-Control: no-store`.

## Business Rules

### Columns

`#` (place in arrival order, from 1), `Submitted (UTC)`, `Last changed (UTC)`, `Name`, `For`, `Entity`, then one column per current question in survey order, headed by the question's text. Rows are the survey's active responses in arrival order (`SurveyResponseId`).

### People

- `Name` is the MIS name of the respondent (`CreatedBy`, or `PersonId` when `CreatedBy` is 0); `For` the MIS name of `PersonId` when it is set and differs from the respondent; `Entity` the `dbo.MisEntity` name of `EntityId`, else `PersonEntityId` (as [survey-responses-feature.md](survey-responses-feature.md)).
- A person MIS has no name for is `Name not found`; a response with neither `CreatedBy` nor `PersonId` leaves `Name` empty.
- Anonymous responses (the survey is `Yes`, or `Optional` with no `PersonId`) have `Name` = `Anonymous`, `For` and `Entity` empty, and both dates cut to their UTC day; their people are never sent to MIS.
- No person, position or role ID is ever written.
- Every name is asked of MIS once per export. If MIS fails, there is no file: Download now answers with the external-service status, and a background export is tried again. A file never leaves names out.

### Answers

The first active answer per question (as the answer form reads them):

| Question type | Cell |
| --- | --- |
| Drop Down, Multiple Radio Button, Rating Options, Single Checkbox (legacy option ID) | The option's name: from the question, else `dbo.Response` (deleted options too), else `#<id>` |
| Multiple CheckBox, Ranking | The options' names joined with `; `, Ranking in the stored order; an item that is not an ID is written as it is |
| Single Checkbox (`true`/`false`) | `Checked` / `Unchecked` |
| Rating Star | The number of stars; `0` is no answer |
| Rating Slider without options | Its position, as a number |
| Number, Decimal, Currency | A number when the value parses (`-12`, `1234.50`); else the text |
| Region, Center, Zone Drop Down | The `dbo.MisEntity` name, else `#<id>` |
| KathaSevak, Pujya Saint Name Drop Down | The MIS name, else `#<id>` |
| Consent | As stored (`Agreed`) |
| Signature | `Signed` (the image is never written) |
| Anything else | As stored |

### Files

- **Excel**: one sheet, `Responses`; a bold, frozen header row with an auto filter; numbers as number cells; dates as date cells (`yyyy-mm-dd hh:mm`, or `yyyy-mm-dd` for anonymous responses); text inline, with characters XML cannot hold dropped and cut to Excel's 32,767-character cell limit. Written row by row with the Open XML SDK (`DocumentFormat.OpenXml`, `OpenXmlWriter`), validated by its `OpenXmlValidator` in the unit tests.
- **CSV**: UTF-8 with a byte order mark (so Excel shows Gujarati and Hindi), CRLF, RFC 4180 quoting. Text starting with `=`, `+`, `-`, `@`, tab or CR gets a leading `'` so a spreadsheet does not run it as a formula. Dates `yyyy-MM-dd HH:mm:ss`, or `yyyy-MM-dd`.
- **Name**: `<survey name> - responses - <yyyy-MM-dd>.<xlsx|csv>` (UTC date; `\ / : * ? " < > |` and control characters become `_`, the survey name is cut to 100 characters).

### Reading

The responses are read once (with entity names), then answers 500 responses at a time by response ID, with the option, organization and person names each batch adds, so an export never holds every answer at once. The file is built in a `MemoryStream`.

### Background Exports

- `POST` returns the caller's queued or running export of the same survey and format instead of adding a second.
- `SurveyResponseExportHostedService` runs every 10 s on every pod. It reads up to 5 due exports (queued and due, or running with an expired lease) and claims one with a conditional update (`Status`, `NextAttemptAt` and `Attempts` change only while it is still due), so two pods start the same export only after its lease runs out. The claim holds it for 15 minutes. A build that outlives its lease may still finish and complete the export, but only the attempt that holds the export records a failure (`Status = Running` and `Attempts` equal to its claim), so a slow pod's failure never undoes a newer attempt or a ready file.
- A built export becomes `Ready` with its file and response count. A failure is queued again after a minute; the third failed attempt is `Failed`. An export whose pod stopped (lease ran out) three times is `Failed` without another build. A survey deleted since the request is `Failed`.
- Every hour it deletes up to 500 exports past `ExpiresAt` (7 days).
- Logs (Information): Download now (EventId 3220), queued (3221), built (3222) with survey, format, count and requester; a failed attempt at Warning (3223) with the exception.

## Authorization and Department Scoping

All four need ASM `SUR` View on the selected position, and the survey's department in the caller's scope (own plus ASM grants); another department's survey is answered 404 (`SurveyScopedControllerBase`). Exports belong to the caller: the list and the file are filtered by `RequestedBy`.

## Request and Response Examples

Illustrative values.

```http
POST /api/v1/surveys/42/responses/exports
Idempotency-Key: 5d1b0c1e-export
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

A CSV file:

```text
#,Submitted (UTC),Last changed (UTC),Name,For,Entity,Comments,Hall
1,2026-12-01 09:00:00,2026-12-01 09:00:00,Atma Swami,,North Center,More seating,Main
2,2026-12-01,2026-12-01,Anonymous,,,,"Main; Annex"
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [ExportCell.cs](../../src/GSS.Core/Models/ExportCell.cs), [SurveyResponseExport.cs](../../src/GSS.Core/Models/SurveyResponseExport.cs), [ISurveyResponseExportRepository.cs](../../src/GSS.Core/Interfaces/ISurveyResponseExportRepository.cs), [ITableFileWriterFactory.cs](../../src/GSS.Core/Interfaces/Services/ITableFileWriterFactory.cs) |
| Infrastructure | [SurveyResponseExportRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResponseExportRepository.cs), [Services/Export/](../../src/GSS.Infrastructure/Services/Export/) (CSV and Excel writers), migration `20261208-100000-GSS-023-Survey-Response-Export.sql` |
| Business | [SurveyResponseExportService.cs](../../src/GSS.Business/Services/SurveyResponseExportService.cs), [SurveyExportValues.cs](../../src/GSS.Business/Helpers/SurveyExportValues.cs), [SurveyResponseExportDto.cs](../../src/GSS.Business/DTOs/SurveyResponseExportDto.cs), [CreateSurveyExportDtoValidator.cs](../../src/GSS.Business/Validators/CreateSurveyExportDtoValidator.cs) |
| Api | [SurveyResponseExportsController.cs](../../src/GSS.Api/Controllers/SurveyResponseExportsController.cs), [SurveyResponseExportHostedService.cs](../../src/GSS.Api/HostedServices/SurveyResponseExportHostedService.cs), [SurveyExportQueryValidator.cs](../../src/GSS.Api/Validators/SurveyExportQueryValidator.cs) |

## Differences from the Legacy MVC Controller

New in GSS. The legacy data-dump procedures stay as they are; `SurveyDataExport`, for one, exports a single event, keeps the latest response per person, and heads columns with question names (so two questions of one name collide). This export takes every active response of the survey, one column per question, names people from MIS, and follows the anonymity rules.

## Testing

- Unit: `TableFileWriterTests` (CSV quoting, BOM, formula guard, dates; the Excel sheet, cells, styles, frozen and filtered header, validator, cell limit), `SurveyExportValuesTests` (every question type, people, anonymity), `SurveyResponseExportServiceTests` (limits, batching, MIS once per person, MIS down, queue, list, file, claim, retries), `SurveyResponseExportHostedServiceTests`.
- Integration: `SurveyResponseExportRepositoryIntegrationTests` (responses, answers, option names, the export lifecycle, the claim and its lease, a failure only from the attempt holding the export, cleanup), `SurveyResponseExportsApiIntegrationTests` (CSV and Excel download, bad format, 404, queue-build-download, another survey's file).

## Known Limits

- **No filters**: always every response (gap A6).
- **Current questions only**: answers to questions removed from the survey are not exported.
- **English headers**: the fixed column headers and the words written for answers (`Checked`, `Signed`, `Anonymous`) are English.
- **No email**: GSS has no mail service; a background export is seen in the Results page's export list.
- **Order still matches**: anonymous rows keep arrival order and their day, as the Responses tab does ([survey-responses-feature.md](survey-responses-feature.md)).
- **Legacy times**: `Created` and `LastUpdated` are legacy `datetime` values written as UTC.

## References

- [Survey feature gap analysis](../architecture/survey-feature-gap-analysis.md)
- [Survey responses feature](survey-responses-feature.md)
- [Survey results feature](survey-results-feature.md)
- [Open XML SDK](https://github.com/dotnet/Open-XML-SDK)
