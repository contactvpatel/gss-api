# Survey Response Export (gap A3): Design

Approved 2026-12-08. Builds on A1 (summary, answer decoding) and A2 (respondents, anonymity).

## Intent

Survey owners take every response out of GSS as one file, Excel or CSV, as Microsoft Forms and Google Forms do: one row
per response, one column per question. Two ways to get it, both offered to the user:

- **Download now**: the file is built during the request and downloaded at once. For surveys up to 5,000 responses.
- **Prepare in background**: a job builds the file; the Results page lists the caller's exports with their state and a
  Download button once ready. For any survey up to 100,000 responses.

## Non-goals

Filters (A6), questions removed from the survey, email notice (GSS has no mail service), other people's exports, live
sync (A7), PDF (A10).

## Approaches considered

1. gss-api builds the file (chosen, together with 3).
2. The browser builds it from the A2 endpoints: one call per response and the answer decoding twice. Rejected.
3. Background job (chosen with 1; the user wants both offered). Without a mail service the ready notice is an in-app
   Exports list (the user's choice).

## The file

- Columns: `#`, `Submitted (UTC)`, `Last changed (UTC)`, `Name`, `For`, `Entity`, then one per current question in
  survey order, headed by the question text. Rows in arrival order (`SurveyResponseId`).
- Values, the first answer per question (as A2):
  - option answers (`ResponseId`): the option's name (`dbo.Response`, deleted ones too), else `#<id>`;
  - Multiple CheckBox and Ranking (`Value` = comma list of option IDs): names joined with `; `, Ranking in the stored
    order;
  - Single Checkbox `true`/`false`: `Checked`/`Unchecked`;
  - Rating Star: the number (1 or more; `0` is no answer); a slider without options: its position;
  - Number, Decimal, Currency: a number cell when the value parses (invariant), else the text;
  - Region, Center, Zone: the `dbo.MisEntity` name; KathaSevak, Pujya Saint Name: the MIS name; else `#<id>`;
  - Consent: `Agreed`; Signature: `Signed` (never the image); anything else as stored.
- People: `Name` is who filled it in (MIS), `For` whom it is about when someone else; `Name not found` when MIS has no
  name. Anonymous responses (A2's rule): `Name` = `Anonymous`, `For` and `Entity` blank, dates cut to the UTC day. No
  person, position or role ID is ever written.
- Excel: one sheet `Responses`, bold frozen header row with an auto filter, dates as date cells (`yyyy-mm-dd hh:mm`,
  the day only for anonymous), text cut to Excel's 32,767-character cell limit. Written with the Open XML SDK
  (`DocumentFormat.OpenXml`, MIT, Microsoft) through `OpenXmlWriter`.
- CSV: UTF-8 with BOM, CRLF, RFC 4180 quoting; a cell starting `=`, `+`, `-`, `@`, tab or CR gets a leading `'`
  (formula injection). Dates `yyyy-MM-dd HH:mm:ss`, or `yyyy-MM-dd`.
- File name `<survey name> - responses - <yyyy-MM-dd>.<xlsx|csv>`, characters invalid in file names replaced by `_`.
- MIS unreachable: no file. Download now fails with the external-service status (502/503/504); a job retries.

## API

All need ASM `SUR` View and the survey's department in scope (else 404), like A1 and A2.

- `GET /surveys/{id}/responses/export?format=xlsx|csv`: the file. 409 above 5,000 responses.
- `GET /surveys/{id}/responses/exports`: `{ responseCount, downloadNowLimit, exports[] }`, the caller's exports of the
  survey not yet expired, newest first: `exportId`, `format`, `status` (`Queued`, `Running`, `Ready`, `Failed`),
  `requestedAt`, `completedAt`, `responseCount`, `fileName`, `expiresAt`.
- `POST /surveys/{id}/responses/exports` `{ format }`: 202 with the export. The caller's queued or running export of
  the same survey and format is returned instead of a second one. 409 above 100,000 responses. `[Idempotent]`.
- `GET /surveys/{id}/responses/exports/{exportId}/file`: the file of a ready export of the caller; else 404.

## Background job

- Table `dbo.SurveyResponseExport` (one migration): survey, format, status, requested by (MIS person ID from the
  token), requested at, attempts, next attempt at (also the lease), completed at, response count, file name, content
  (`varbinary(max)`), last error, expires at (requested + 7 days).
- `SurveyResponseExportHostedService` every 10 s: claims one due export (queued and due, or running with its 15-minute
  lease run out) by a conditional update, so two pods never build one export; builds it; stores the file. A failure is
  retried after a minute, up to 3 attempts, then `Failed` with a short reason. Hourly it deletes expired exports.
- The file is built in memory (bounded by the 100,000 cap) and stored in SQL, like design images.

## Logging

Each Download now and each built export: survey, format, rows, requester (Information).

## UI (gss-ui)

An Export button in the Results page header (Summary and Responses) opens a dialog: format (Excel, CSV), Download now
(disabled above the limit, saying why), Prepare in background, and the caller's exports with state and Download. The
dialog refreshes the list every 5 s while it is open and an export is pending.

## Left to the builder

Column widths, exact log text, the dialog's look within the app's patterns.
