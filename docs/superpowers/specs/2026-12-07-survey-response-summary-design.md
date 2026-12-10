# Survey Response Summary (Gap A1) Design

Gap A1 of [survey-feature-gap-analysis.md](../../../.docs/architecture/survey-feature-gap-analysis.md): a response summary with live charts per question. Spans gss-api and gss-ui.

## Intent

Today nobody can see the answers a survey has collected except through legacy data dumps. A1 is the first gap of roadmap phase 2, "See the answers": an owner opens a survey's results and sees, question by question, how people answered, kept current while the page is open. It follows what Microsoft Forms and Google Forms do (decided): one summary of everything the survey has collected, a card per question in survey order, a chart for choice questions, an average for ratings and numbers, the latest few typed answers, and no filters.

## Goals

- One read-only page per survey: the number of responses, when the last one was saved, and a card per question.
- Choice questions drawn as charts with counts and percentages; ratings and numbers as averages; typed answers as the latest few values.
- Answers saved by the legacy app and by GSS both count: they share `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer`.
- Stays current: refreshes on its own while open, and on a Refresh button.
- Fast and small whatever the survey's size: the server aggregates and returns a bounded payload.

## Non-goals

These are separate gaps, built later:

- Filters or segments by event, occurrence, entity, department or date (A6). The summary is always the whole survey.
- Browsing individual responses or seeing every typed answer (A2). The summary shows only the latest few per question.
- Export to CSV or Excel (A3); completion status per assignee (A4); deleting responses (A5); cross-tabs and dashboards (A8).
- Sharing the summary with respondents or by public link.

## Anti-goals

The feature fails, even if it works, if:

- the page is slow or times out for a survey with a large legacy history;
- it sends every respondent's typed answers to the browser;
- it changes a legacy table, view or procedure, or anything the legacy app reads;
- the 30-second refresh puts noticeable load on the shared database.

## Constraints

- **Read only, legacy tables.** `dbo.SurveyResponse` (one row per saved set of answers; `IsDeleted`, legacy `datetime` audit columns) and `dbo.SurveyResponseAnswer` (`QuestionId`, `ResponseId`, `Value nvarchar(max)`, `IsDeleted`). No migration is planned. A new index is allowed only if measurement shows the need, and then as a new idempotent script per the migration rules.
- **Existing indexes:** `IX_SurveyResponse_SurveyId_IsDeleted (SurveyId, IsDeleted) INCLUDE (EventId, EntityId)`, `IX_SurveyResponseAnswer_SurveyResponseId`, `IX_SurveyResponseAnswer_QuestionId`.
- **How answers are stored**, per question type (the renderer's `readAnswer` and the legacy form agree):

  | Control (type names) | Stored as |
  | --- | --- |
  | `dropdown` (Drop Down), `radios` (Multiple Radio Button, Rating Options), `slider` (Rating Slider) | `ResponseId` = chosen option |
  | `checkboxes` (Multiple CheckBox) | `Value` = comma list of option IDs |
  | `switch` (Single Checkbox) | `Value` = `true` / `false` |
  | `stars` (Rating Star) | `Value` = number of stars, `0` for none |
  | `ordered` (Ranking) | `Value` = comma list of option IDs in the respondent's order |
  | `number`, `decimal`, `currency` | `Value` = the number as text |
  | `text`, `textarea`, `email`, `phone` | `Value` = the text |
  | `date`, `time`, `datetime` | `Value` in the legacy date/time text forms |
  | `consent` | `Value` = `Agreed` |
  | `signature` | `Value` = the drawn image as text |
  | `external-dropdown` (Region, Center, Zone, KathaSevak, Pujya Saint Name Drop Down) | `ResponseId` = MIS entity or person ID |

- **API conventions** (CLAUDE.md): `Response<T>` envelope, `Result<T>` from services, ASM `[AsmAuthorize]`, department scope through `SurveyScopedControllerBase.RejectSurveyAsync`, Dapper SQL in a repository, `[ClientCache]` for a cacheable GET, no `Task.WhenAll`, no HTTP call inside a Unit of Work.
- **UI conventions** (gss-ui README): standalone components, `injectQuery`, PrimeNG, every string through `$localize` with Gujarati and Hindi drafts, design-system tokens for colour.

## Approaches

### Where Answers Are Aggregated

| Approach | Trade-off | Picked |
| --- | --- | --- |
| Server aggregates in SQL and returns counts, averages and the latest few values | Bounded payload and fast for any size; typed answers never leave in bulk. More SQL to write and test | **Yes** |
| Server returns every answer, browser aggregates | Simplest API; payload grows with the survey and ships every typed answer to the browser | No |

### How Charts Are Drawn

| Approach | Trade-off | Picked |
| --- | --- | --- |
| Chart.js through PrimeNG's `p-chart` | Pie, doughnut and bar charts as MS and Google show, with tooltips; one new dependency (about 70 KB gzipped), loaded only on the results route | **Yes** |
| Own CSS/SVG bars | No dependency, design-system native; bars only, less polished | No |

**How it stays live**: the page polls every 30 seconds while visible, plus a Refresh button. A server push was dropped: the legacy app also saves answers and would never notify.

The user chose the recommended option on both (2026-12-07).

## Design

### API

`GET api/v1/surveys/{id}/results/summary`, in a new `SurveyResultsController : SurveyScopedControllerBase`.

- `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`; `RejectSurveyAsync` first (403 / 404 as the other survey routes).
- `[ClientCache]`: an unchanged summary answers the 30-second poll with 304 and no body.
- 404 for a missing or out-of-scope survey; 200 with `responseCount: 0` and every question at zero for a survey without answers.

Response `SurveyResultsSummaryDto`:

```text
{
  surveyId, responseCount, lastResponseAt (UTC, null when none),
  questions: [ {
    surveyTemplateId, questionId, name, questionTypeName, sectionId, sectionName,
    answeredCount,                    // responses with a non-blank answer to this question
    kind,                             // see the table below
    options:  [ { responseId, name, count, offered } ],   // choice, multi-choice, switch, rating scale, external
    otherCount,                       // external drop downs: answers outside the top 10
    stars:    { count, average, distribution: [n1..nCount] },   // Rating Star only
    ranking:  [ { responseId, name, averagePosition } ],        // Ranking only, best first
    numbers:  { average, min, max },  // Number, Decimal, Currency
    latest:   [ string ]              // up to 5 newest typed values
  } ]
}
```

What counts:

- A response is a `dbo.SurveyResponse` row of the survey with `IsDeleted = 0`, from any application, event, occurrence or person.
- An answer is a `dbo.SurveyResponseAnswer` row with `IsDeleted = 0`, of such a response, with a non-blank `ResponseId` or `Value`. A star rating of `0` is no answer.
- Questions are the survey's current questions (`dbo.SurveyTemplate`, not deleted), in survey order, with their section. Answers to a question no longer on the survey are not shown.
- Percentages are of `answeredCount`, so a question that was hidden or skipped is not counted against its options. The UI works them out; the API sends counts.

Per kind:

| `kind` | Question controls | Returned | Drawn |
| --- | --- | --- | --- |
| `Choice` | `dropdown`, `radios` (not Rating Options) | `options`: every offered option in display order (zero counts kept), then answered options no longer offered (`offered: false`) | Doughnut + count table |
| `Scale` | Rating Options, `slider` | `options` as above | Vertical bars in option order + count table |
| `MultiChoice` | `checkboxes` | `options`; a response counts once per ticked option, so percentages add up to more than 100 | Horizontal bars + count table |
| `Switch` | `switch` | `options`: Checked, Unchecked | Doughnut + count table |
| `Stars` | `stars` | `stars`: average of non-zero answers, count per star 1..ratingCount (the question's setting, default 5) | Average in large text + vertical bars |
| `Ranking` | `ordered` | `ranking`: average position (1 = first) per option | Horizontal bars, best first |
| `Number` | `number`, `decimal`, `currency` | `numbers` (currency and decimal places from the question's settings) + `latest` | Average, lowest, highest; latest values |
| `Text` | `text`, `textarea`, `email`, `phone`, `date`, `time`, `datetime` | `latest` (newest by response `LastUpdated`) | Latest values list |
| `Consent` | `consent` | `answeredCount` only | "N agreed" |
| `Signature` | `signature` | `answeredCount` only, never the image | "N signed" |
| `External` | `external-dropdown` | `options`: top 10 by count with names, `otherCount` for the rest | Horizontal bars + count table |
| `Other` | anything else (no renderer control) | `answeredCount` only | "N answered" |

`latest` values are sent as stored (every text-like type stores plain text), cut to 200 characters plus `…`.

External drop-down names: Center, Zone and Region names come from `dbo.MisEntity` (as `GetResponseValue` does). KathaSevak and Pujya Saint Name answers show `#<id>`; no MIS call is made (decided in the plan).

### Persistence

One read repository (`ISurveyResultsRepository`, Dapper, read connection) with set-based queries over the survey's responses. It does not return rows per answer, except the bounded latest values. Suggested shape (the builder may merge or split):

1. The response count and `MAX(LastUpdated)`.
2. Counts per question and `ResponseId` (choice, scale, external).
3. Counts per question and option ID for comma lists (`checkboxes`), through `STRING_SPLIT`.
4. Average position per question and option for Ranking, through `OPENJSON` on the list turned into a JSON array. `[key]` is the position, and it works at compatibility level 130, where `STRING_SPLIT` has no ordinal.
5. Stars: counts per question and value.
6. Numbers: `COUNT`, `AVG`, `MIN`, `MAX` of `TRY_CONVERT(decimal(38, 6), Value)` per question; values that don't convert are left out.
7. Latest 5 values per text-like question: `ROW_NUMBER() OVER (PARTITION BY QuestionId ORDER BY sr.LastUpdated DESC)`.
8. `answeredCount` per question.

Every query filters by the survey's ID first, through `IX_SurveyResponse_SurveyId_IsDeleted`. The integration tests seed a few thousand answers and check the results. If the plan finds a query scanning `SurveyResponseAnswer`, it adds a covering index script.

### Business

`ISurveyResultsService.GetSummaryAsync(surveyId, ct)` returns `Result<SurveyResultsSummaryDto>`. It loads the survey's questions, options and settings (existing repositories), runs the aggregates, and maps them per kind (one pure mapper, unit-tested per kind). NotFound for a missing survey.

### UI (gss-ui)

- **Route:** `/surveys/:id/results`, outside the workspace steps, like `:id/preview`.
- **Links:** a "Results" row action in the survey list, and a "Results" link in the workspace header. Shown to everyone who can view the survey.
- **Data:** `SurveyResultsApi.summary(id)` through `injectQuery`. It refetches every 30 seconds while `document.visibilityState === 'visible'`, stops while the tab is hidden, and refetches when the tab is shown again. A 304 keeps the current data.
- **Charts:** PrimeNG `ChartModule` with `chart.js` (new dependency), imported only by the results page so it stays in that lazy chunk. Colours come from design-system custom properties (read once with `getComputedStyle`), and fit light and dark themes. Every chart has `role="img"` and an `aria-label` summary, plus a visible count table (option, count, percent) below it, so nothing depends on seeing the chart.
- **Language:** question and option names in English, as the builder shows them. Page text through `$localize`, with drafts in `gu.json` and `hi.json`.

```text
┌──────────────────────────────────────────────────────────────┐
│ ← Surveys   Seva Survey 2026 · Results                        │
│ 1,284 responses · Last response 7 Dec 2026, 10:39  [Refresh]  │
├──────────────────────────────────────────────────────────────┤
│ Section: Daily Niyams                                         │
│ ┌──────────────────────────────────────────────────────────┐ │
│ │ 1. Daily read or listen to Vachanamrut   1,201 answered  │ │
│ │   (doughnut)      Yes  ███████████ 912  76%              │ │
│ │                   No   ███ 289  24%                      │ │
│ └──────────────────────────────────────────────────────────┘ │
│ ┌──────────────────────────────────────────────────────────┐ │
│ │ 2. How satisfied are you?   ★ 4.2 average · 1,150 answered│ │
│ │   1★ ▂  2★ ▃  3★ ▅  4★ ███  5★ █████                     │ │
│ └──────────────────────────────────────────────────────────┘ │
│ ┌──────────────────────────────────────────────────────────┐ │
│ │ 3. Comments                               412 answered    │ │
│ │   "Very well organised"  ·  "More seating" ... (latest 5) │ │
│ └──────────────────────────────────────────────────────────┘ │
└──────────────────────────────────────────────────────────────┘
```

- **Empty state:** "No responses yet", with the question list still shown at zero.
- **Errors:** the shared page error; a 404 goes back to the survey list, as Preview does. If a background refresh fails, the last data stays with a small "Could not refresh" note, and the next poll retries.

### Tests

- **API unit:**
  - the mapper per kind (offered and no-longer-offered options, zero counts, stars average without zeros, ranking order, numbers with bad values left out, latest truncated);
  - the service's NotFound;
  - the validator-free controller through `ApiLayerDependencyTests`.
- **API integration:**
  - the repository aggregates on seeded answers of every kind, deleted responses and answers excluded;
  - the endpoint's 200, 404, 403 and 304.
- **Architecture:** `RepositorySqlTests` inventory, `OpenApiIntegrationTests` summary text.
- **UI specs:**
  - the page draws each kind and the empty state;
  - polling pauses while hidden;
  - Refresh refetches;
  - count tables match the data;
  - the list row action and workspace link route correctly;
  - the routes spec.

### Docs

- New `.docs/features/survey-results-feature.md`, listed in `.docs/README.md`.
- Gap analysis: A1 Built and tracking row Done.
- gss-ui README and `docs/api-contract.md`.

## Calls Made in This Design (Not Discussed)

- **Access:** ASM `SUR` View plus department scope, the same as Preview. No new permission.
- **Anonymity:** typed answers are shown for anonymous surveys too. The summary never shows who answered, and legacy data dumps already show the values.
- **Removed questions:** answers to a question removed from the survey are left out, as MS Forms does. Answers to removed options are kept, marked as no longer offered.
- **Draft surveys:** the Results link shows for drafts too; they simply have no responses.
- **Single Checkbox:** counts `Value` `true`/`false`, and also a `ResponseId` of the question's Checked or Unchecked option, in case legacy rows stored it that way. The builder checks real rows.
- **Times:** `lastResponseAt` is read as stored and sent as UTC, as `SurveyResponseRecord` already does. Legacy rows may hold server-local times; the shown "Last response" date inherits that.
- **Latest values:** 5 per question (MS Forms shows 3; Google lists all), each up to 200 characters.

## Left to the Builder

- The exact SQL split into queries, and whether an index is needed (measured).
- The DTO's C# shape (nested records per kind, or nullable members as sketched).
- Chart options (legend position, tooltip text) within the design-system look.
