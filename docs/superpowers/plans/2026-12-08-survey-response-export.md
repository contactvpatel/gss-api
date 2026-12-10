# Survey Response Export (A3) Implementation Plan

**Goal:** Export a survey's responses to Excel or CSV, at once (up to 5,000) or as a background job (up to 100,000).

**Spec:** `docs/superpowers/specs/2026-12-08-survey-response-export-design.md`

**Tech:** .NET 10, Dapper, DbUp, DocumentFormat.OpenXml 3.5.1; Angular, PrimeNG.

## Global Constraints

- API `.cs` files CRLF; UI and docs LF. No credentials in tracked files.
- No person, position or role ID in any export output or response.
- Anonymous rows: `Anonymous`, no subject or entity, day-only dates.
- Tests first for every behavior.

## Review Focus

1. A list value with blanks or non-numbers (`3,,x`): kept item by item, never a crash.
2. Two pods polling at once: one export built once (conditional claim).
3. A job that crashes mid-build: its lease runs out, it is retried, and stops after 3 attempts.
4. A cell starting with `=` in CSV: written with a leading `'`.
5. MIS down: no file, never a file with missing names.

## Tasks

1. **Core + Infrastructure writers**: `ExportCell` model, `ITableFileWriterFactory` / `ITableFileWriter`;
   `CsvTableFileWriter`, `XlsxTableFileWriter` (OpenXml). Unit tests read the output back (CSV text; xlsx via OpenXml).
2. **Cell values**: `SurveyExportValues` (Business helper, pure) turning an answer into a cell by question kind; unit
   tests per kind.
3. **Repository + migration**: `dbo.SurveyResponseExport` (`GSS-023`), `ISurveyResponseExportRepository` (respondents,
   answers by response IDs, option names, job rows: add, find pending, list, file, due, claim, complete, fail, delete
   expired); `KnownScripts`; integration tests.
4. **Service**: `SurveyResponseExportService` (build, download now, queue, list, file, run due, delete expired); unit
   tests with mocks.
5. **API**: controller endpoints, format/body validators, hosted service; integration tests (download, 409, queue,
   list, file, scope).
6. **Docs**: feature doc `survey-response-export-feature.md`, README index, `DocumentationTests`, gap analysis A3.
7. **UI**: API client, export dialog on both Results pages, specs, i18n, README and api-contract.
8. **Review**: self-review of the whole change (no subagent), fix findings with tests, full checks.
