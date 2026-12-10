# Survey Response Summary (Gap A1) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** a read-only Results page per survey: response count, last response, and a card per question with charts, averages and latest typed answers, refreshed every 30 seconds.

**Architecture:** gss-api aggregates the legacy `dbo.SurveyResponse` / `dbo.SurveyResponseAnswer` rows in SQL (one multi-result read) and maps them per question kind into a bounded DTO, served by `GET api/v1/surveys/{id}/results/summary`. gss-ui loads it with `injectQuery`, polls while visible, and draws Chart.js charts through PrimeNG `p-chart`, with a count table under each chart.

**Tech Stack:** .NET 10, Dapper, xUnit/Moq/FluentAssertions; Angular 21, PrimeNG 21 `ChartModule`, `chart.js` 4, Vitest.

**Spec:** [docs/superpowers/specs/2026-12-07-survey-response-summary-design.md](../specs/2026-12-07-survey-response-summary-design.md)

## Global Constraints

- Read only: no write, migration or change to any legacy table, view or procedure. Add an index script only if Task 1's measurement shows a scan, and then also follow the migration rules (append-only, idempotent, SHA-256 in `KnownScripts`, `verify-scaffold.ps1` allowlist).
- A response is a `dbo.SurveyResponse` row of the survey with `IsDeleted = 0`. An answer is a `dbo.SurveyResponseAnswer` row with `IsDeleted = 0` of such a response, with a non-null `ResponseId` or a non-blank `Value`. For stars, `0` is no answer.
- Questions are the survey's current questions in survey order (`ISurveyQuestionService.GetAsync`). Answers to other questions are not shown.
- Latest values: at most 5 per question, newest by response `LastUpdated` (then answer ID), each cut to 200 characters plus `…` when longer.
- External drop downs: the top 10 by count, plus `otherCount`. Names come from `dbo.MisEntity` (Center, Zone, Region); otherwise `#<id>` (KathaSevak and Pujya Saint: decided, no MIS call).
- Access: `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`, `RejectSurveyAsync` first, `[ClientCache]`.
- API files are CRLF; UI files are LF. Every UI string goes through `$localize`, with drafts in `public/i18n/gu.json` and `hi.json`, and `npm run i18n:extract` fresh.
- Chart colours: `--color-chart-series1` to `--color-chart-series4` from the design system, repeated at 60% opacity for series 5 to 8, then cycled.
- Commit only when the user asks (repository rule). The last task runs every required check in both repositories.

## Review Focus

1. Malformed legacy lists in `Value` (`3,,4`, `1, 2`, `abc`, a trailing comma) are ignored item by item, never a 500. Pinned in Task 1.
2. Non-numeric values in a Number, Decimal or Currency question (`12abc`, `1,000`) are left out of the stats, never a 500. Pinned in Task 1.
3. Deleted responses and deleted answers count nowhere. Pinned in Task 1.
4. A survey with questions but no responses returns 200, every count 0 and `lastResponseAt` null; the page says "No responses yet" and still lists the questions. Pinned in Tasks 3 and 6.
5. A huge typed value (a 5,000-character comment, a signature image) is never returned whole. Pinned in Tasks 1 and 2.

---

### Task 1: Aggregate read (gss-api, Core + Infrastructure)

**Files:**
- Create: `src/GSS.Core/Models/SurveyResultsAggregate.cs`
- Create: `src/GSS.Core/Interfaces/ISurveyResultsRepository.cs`
- Create: `src/GSS.Infrastructure/Repositories/SurveyResultsRepository.cs`
- Modify: `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs` (register beside `ISurveyResponseRepository`)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyResultsRepositoryIntegrationTests.cs`

**Interfaces:**
- Produces, in `GSS.Core.Models`. These are classes with `{ get; set; }`, so Dapper maps them, the same as `SurveyResponseRecord`:
  - `SurveyResultsQuery(int SurveyId, IReadOnlyList<int> ValueCountQuestionIds, IReadOnlyList<int> ListQuestionIds, IReadOnlyList<int> RankingQuestionIds, IReadOnlyList<int> NumberQuestionIds, IReadOnlyList<int> LatestQuestionIds)`, a sealed record.
  - `SurveyResultsAggregate { int ResponseCount; DateTime? LastResponseAt; IReadOnlyList<QuestionCountRow> Answered; IReadOnlyList<OptionCountRow> Responses; IReadOnlyList<ValueCountRow> Values; IReadOnlyList<OptionCountRow> ListItems; IReadOnlyList<PositionRow> Positions; IReadOnlyList<NumberStatsRow> Numbers; IReadOnlyList<LatestValueRow> Latest }`
  - `QuestionCountRow { int QuestionId; int Count }`
  - `OptionCountRow { int QuestionId; int ResponseId; int Count; string? ResponseName; string? EntityName }`. The names come from a `LEFT JOIN` to `dbo.Response` (any `IsDeleted`) and `dbo.MisEntity`.
  - `ValueCountRow { int QuestionId; string Value; int Count }`. The value is trimmed and lower-cased.
  - `PositionRow { int QuestionId; int ResponseId; decimal AveragePosition; int Count; string? ResponseName }`
  - `NumberStatsRow { int QuestionId; int Count; decimal Average; decimal Min; decimal Max }`
  - `LatestValueRow { int QuestionId; string Value }`. `Value` is `LEFT(Value, 201)`, already ordered newest first, at most 5 per question.
- Produces `ISurveyResultsRepository.GetAsync(SurveyResultsQuery query, CancellationToken cancellationToken = default) : Task<SurveyResultsAggregate>`.

- [ ] **Step 1: Write the failing integration tests.** Seed with `SurveyApi.InsertAsync`: one survey, two `SurveyResponse` rows (plus one with `IsDeleted = 1`), and answers covering every row type. Tests:
  - `CountsResponses_AndLastResponse`: `ResponseCount == 2`; `LastResponseAt` = the later `LastUpdated`.
  - `CountsChosenOptions_WithNames`: `Responses` holds `(q, r, 2, "Yes", null)`. A Center question's `ResponseId` joined to a seeded `dbo.MisEntity` row gives `EntityName == "North Center"`.
  - `CountsListItems_IgnoringMalformedItems`: values `1,2`, `2, 3`, `3,,4`, `abc`, `5,` give counts {1:1, 2:2, 3:2, 4:1, 5:1}, with no error.
  - `AveragesRankingPositions`: values `7,8` and `8,7` give 1.5 for both; `7,8` alone gives 7 → 1 and 8 → 2.
  - `SummarisesNumbers_SkippingNonNumbers`: values `10`, `20.5`, `12abc`, `1,000` give `Count 2, Average 15.25, Min 10, Max 20.5`.
  - `CountsValues_ForSwitchAndStars`: `true`, `TRUE `, `false` give {`true`: 2, `false`: 1}.
  - `ListsLatestValues_NewestFirst_AtMostFive_Cut`: with 6 answers, 5 come back newest first. A 5,000-character value comes back with 201 characters.
  - `IgnoresDeletedResponsesAndAnswers`: an answer with `IsDeleted = 1`, or of the deleted response, counts nowhere, including in `Answered`.
  - `AnsweredCountsNonBlank`: a blank `Value` with no `ResponseId` is not counted.
- [ ] **Step 2: Run them and watch them fail.** `dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~SurveyResultsRepositoryIntegrationTests"` fails to compile (no repository).
- [ ] **Step 3: Implement `SurveyResultsRepository`.** Model it on `SurveyResponseRepository`: no base class, the constructor takes `IDapperConnectionFactory` and `IDapperTransactionManager`, calls `DapperSettings.EnsureConfigured()`, and reads through `DapperCalls.ReadAsync`. Use one `QueryMultipleAsync` over a `const string` of statements:
  - Every statement starts from `#r`, filled first with `SELECT SurveyResponseId, LastUpdated FROM dbo.SurveyResponse WHERE SurveyId = @SurveyId AND IsDeleted = 0`.
  - Lists: keep values matching `NOT LIKE '%[^0-9, ]%'`, then `TRY_CAST(LTRIM(s.value) AS int)` over `STRING_SPLIT(Value, ',')`, skipping nulls.
  - Ranking: keep values with only digits and commas (`NOT LIKE '%[^0-9,]%'`) and no empty item (`NOT LIKE '%,,%'`, no leading or trailing comma), then `OPENJSON('[' + Value + ']')`. `[key] + 1` is the position.
  - Numbers: `TRY_CONVERT(decimal(38, 6), Value)`, skipping nulls.
  - Latest: `ROW_NUMBER() OVER (PARTITION BY QuestionId ORDER BY r.LastUpdated DESC, a.SurveyResponseAnswerId DESC) <= 5`.
  - Question ID lists are passed as `IN @Ids`.
- [ ] **Step 4: Run the tests and watch them pass.** Same command: PASS.
- [ ] **Step 5: Measure.** With 5,000 responses × 10 answers seeded in a scratch test (not committed), look at the actual plan (`SET STATISTICS PROFILE ON`) for a scan of `SurveyResponseAnswer`. If there is one, add `20261207-160000-GSS-023-SurveyResponseAnswer-Results-Index.sql` with `IX_SurveyResponseAnswer_SurveyResponseId_QuestionId` (keys `SurveyResponseId, QuestionId`, include `ResponseId, IsDeleted`), plus its `KnownScripts` hash and verify-scaffold allowlist entry. Otherwise note "no index needed" in the feature doc.

### Task 2: Summary DTO, kinds and mapper (gss-api, Business)

**Files:**
- Create: `src/GSS.Business/DTOs/SurveyResultsSummaryDto.cs` (all the result records)
- Create: `src/GSS.Business/Helpers/SurveyResultKinds.cs`
- Create: `src/GSS.Business/Helpers/SurveyResultsMapper.cs`
- Test: `tests/GSS.UnitTests/Business/Helpers/SurveyResultsMapperTests.cs`

**Interfaces:**
- Consumes the Task 1 types.
- Produces these DTOs, as sealed records with `init`:
  - `SurveyResultsSummaryDto { int SurveyId; int ResponseCount; DateTime? LastResponseAt; IReadOnlyList<SurveyResultQuestionDto> Questions }`
  - `SurveyResultQuestionDto { int SurveyTemplateId; int QuestionId; string Name; string QuestionTypeName; int? SectionId; string? SectionName; int AnsweredCount; string Kind; IReadOnlyList<SurveyResultOptionDto> Options; int OtherCount; SurveyResultStarsDto? Stars; IReadOnlyList<SurveyResultRankDto> Ranking; SurveyResultNumbersDto? Numbers; string? CurrencyCode; int? DecimalPlaces; IReadOnlyList<string> Latest }`
  - `SurveyResultOptionDto { int ResponseId; string Name; int Count; bool Offered }`
  - `SurveyResultStarsDto { decimal Average; IReadOnlyList<int> Distribution }`
  - `SurveyResultRankDto { int ResponseId; string Name; decimal AveragePosition }`
  - `SurveyResultNumbersDto { decimal Average; decimal Min; decimal Max }`
- Produces `SurveyResultKinds`. It has `const string` members `Choice, Scale, MultiChoice, Switch, Stars, Ranking, Number, Text, Consent, Signature, External, Other`, and `static string For(string questionTypeName)`, mapped from the spec's table:
  - Rating Options and Rating Slider → `Scale`
  - Drop Down and Multiple Radio Button → `Choice`
  - the five MIS drop downs (reuse `SurveyExternalOptionsService`'s type list if it is public, else move it to this helper) → `External`
  - Text Box, Text Area, Email, Phone, Date, Time, Date Time → `Text`
  - an unknown type → `Other`
- Produces `SurveyResultKinds.Query(int surveyId, IEnumerable<SurveyQuestionDto> questions) : SurveyResultsQuery`:
  - Switch and Stars → `ValueCountQuestionIds`
  - MultiChoice → `ListQuestionIds`
  - Ranking → `RankingQuestionIds`
  - Number → `NumberQuestionIds` and `LatestQuestionIds`
  - Text → `LatestQuestionIds`
- Produces `SurveyResultsMapper.Map(int surveyId, IReadOnlyList<SurveyQuestionDto> questions, IReadOnlyDictionary<int, string> sectionNames, SurveyResultsAggregate aggregate) : SurveyResultsSummaryDto`.

- [ ] **Step 1: Write the failing unit tests.** Use one small aggregate per kind:
  - `Choice_ListsOfferedOptionsInOrder_ThenRemovedOnes`: offered options A(2) and B(0) in `DisplayOrder`, then removed option X(1) named from `ResponseName` with `Offered false`. An unnamed removed option is called `#<id>`.
  - `Switch_CountsTrueAsChecked_AndCheckedResponseIds`: a `true` value and a `ResponseId` equal to the question's "Checked" option both count for Checked. Option names come from the question's responses ("Checked", "Unchecked").
  - `Stars_AveragesNonZero_DistributionToRatingCount`: values {`0`:3, `2`:1, `4`:1} with `RatingCount 4` give `Average 3`, `Distribution [0,1,0,1]` and `AnsweredCount 2`. With no setting, 5 slots.
  - `Ranking_BestFirst`: average 2.0 and 1.5 order as 1.5 then 2.0, rounded to 2 places.
  - `Number_CarriesStatsAndSettings`: `CurrencyCode` and `DecimalPlaces` come from `Settings`. Without rows, `Numbers` is null.
  - `Text_LatestCutTo200`: a 201-character row gives 200 characters + `…`.
  - `External_Top10WithOther`: 12 entities give 10 options, ordered by count then ID, named by `EntityName`, else `#<id>`. `OtherCount` is the sum of the other 2.
  - `MultiChoice_AnsweredCountFromAnswered`: `AnsweredCount` comes from `Answered`, not from the sum of items.
  - `Signature_NeverCarriesValues`: `Latest` is empty and `Options` empty.
  - `QuestionsKeepSurveyOrder_WithSectionNames`.
  - `Kinds_For` theory over every type name in the spec table.
- [ ] **Step 2: Run them and watch them fail.** `dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore --filter "FullyQualifiedName~SurveyResultsMapperTests"` fails to compile.
- [ ] **Step 3: Implement the DTOs, `SurveyResultKinds` and `SurveyResultsMapper`.** Pure static code, no I/O. `///` comments are public API text (no C# names, no doc links).
- [ ] **Step 4: Run the tests and watch them pass.** Same command: PASS.

### Task 3: Service, endpoint and docs (gss-api)

**Files:**
- Create: `src/GSS.Business/Services/Interfaces/ISurveyResultsService.cs`, `src/GSS.Business/Services/SurveyResultsService.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs` (register the service)
- Create: `src/GSS.Api/Controllers/SurveyResultsController.cs`
- Test: `tests/GSS.UnitTests/Business/Services/SurveyResultsServiceTests.cs`
- Test: `tests/GSS.IntegrationTests/API/SurveyResultsApiIntegrationTests.cs`
- Create: `.docs/features/survey-results-feature.md`
- Modify: `.docs/README.md`, `tests/GSS.ArchitectureTests/DocumentationTests.cs` (`ApprovedTopics`), `.docs/architecture/survey-feature-gap-analysis.md` (A1 row: GSS today = "Built: response summary (survey-results-feature.md)"; tracking row `| A1 | Done | Response summary (no migration) |`, or GSS-023 if Task 1 added one)

**Interfaces:**
- Consumes `ISurveyResultsRepository.GetAsync`, `SurveyResultKinds.Query`, `SurveyResultsMapper.Map`, `ISurveyService.GetDetailAsync`, `ISurveyQuestionService.GetAsync`, `ISectionRepository.FindByIdsAsync`.
- Produces `ISurveyResultsService.GetSummaryAsync(int surveyId, CancellationToken cancellationToken = default) : Task<Result<SurveyResultsSummaryDto>>`.
- Produces `GET api/v1/surveys/{id:int:min(1)}/results/summary` → `Response<SurveyResultsSummaryDto>`.

- [ ] **Step 1: Write the failing tests.**
  - Unit, `SurveyResultsServiceTests`:
    - `MissingSurvey_IsNotFound`: the survey detail is NotFound, so the result is NotFound and the repository is never called.
    - `QuestionsGone_IsNotFound`.
    - `PassesTheQuestionKindsToTheRepository`: the query lists match `SurveyResultKinds.Query`.
    - `NamesSections`.
  - Integration, `SurveyResultsApiIntegrationTests`. Set up as `SurveyPublishApiIntegrationTests` does: a survey with a Drop Down and a Text Box, then two responses inserted with answers.
    - `Summary_CountsAnswers`: 200, `ResponseCount 2`, option counts, `Latest`.
    - `Summary_WithoutResponses_IsZero`: 200, `ResponseCount 0`, `LastResponseAt` null, questions listed with `AnsweredCount 0`.
    - `Summary_UnknownSurvey_Is404`.
    - `Summary_SameData_Is304`: a second GET with the first response's `ETag` in `If-None-Match` gets 304.
- [ ] **Step 2: Run them and watch them fail.** Both filters fail to compile.
- [ ] **Step 3: Implement the service, the DI registration and the controller.**
  - Service: no Unit of Work, read only.
  - Controller: `SurveyResultsController(ISurveyService, ISurveyResultsService, IDepartmentAccessScopeProvider) : SurveyScopedControllerBase`, `[Route("api/v{version:apiVersion}/surveys/{id:int:min(1)}/results")]`, action `[HttpGet("summary")]` with `[ClientCache]` and `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`. It returns `RejectSurveyAsync` first, then `GetByIdOrNotFoundAsync(id, resultsService.GetSummaryAsync, SurveyEntityName, "Survey results summary retrieved successfully", ct)`.
  - Summary text: "Gets a survey's response summary: the number of responses and, per question, counts, averages and the latest answers."
- [ ] **Step 4: Run the tests and watch them pass.** Run the unit filter, then the integration filter. `OpenApiIntegrationTests` also passes.
- [ ] **Step 5: Write the feature doc.** `.docs/features/survey-results-feature.md` follows `.docs/documentation-standards.md`: title, back link, Overview, endpoint, what counts, the kinds table, limits (no filters, latest 5, KathaSevak/Pujya Saint `#<id>`, legacy local times), code map, testing, references. Then update the index, `ApprovedTopics` and the gap analysis.
- [ ] **Step 6: Run the gss-api checks.** Run format verify, build, unit, architecture, `pwsh scripts/verify-scaffold.ps1` and integration. Expected: 0 warnings, all pass.

### Task 4: Results data and chart specs (gss-ui)

**Files:**
- Create: `src/app/features/surveys/data/survey-results.model.ts`
- Create: `src/app/features/surveys/data/survey-results.api.ts` (+ `.spec.ts`)
- Create: `src/app/features/surveys/results/result-charts.ts` (+ `.spec.ts`)

**Interfaces:**
- Produces TS interfaces mirroring Task 2's DTOs in camelCase:
  - `SurveyResultsSummary`, `SurveyResultQuestion`, `SurveyResultOption`, `SurveyResultStars`, `SurveyResultRank`, `SurveyResultNumbers`
  - `type SurveyResultKind = 'Choice' | 'Scale' | 'MultiChoice' | 'Switch' | 'Stars' | 'Ranking' | 'Number' | 'Text' | 'Consent' | 'Signature' | 'External' | 'Other'`
- Produces `SurveyResultsApi.summary(surveyId: string): Observable<SurveyResultsSummary>`. It calls `/v1/surveys/{id}/results/summary` with `callerContext({ quiet: true })` and `unwrap`, like `SurveyRenderApi`.
- Produces `percent(count: number, answered: number): number`, an integer from 0 to 100, 0 when `answered` is 0.
- Produces `CountRow { label: string; count: number; percent: number; offered: boolean }` and `countRows(q: SurveyResultQuestion): CountRow[]`:
  - option kinds: `options` with `percent(count, answeredCount)`;
  - Stars: one row per slot, labelled `"1"` to `"n"`;
  - Ranking: `label`, with `count` 0 and `percent` 0. Not used for a table; the ranking list shows the average instead.
  - External: adds an "Others" row when `otherCount > 0`.
- Produces `ChartSpec { type: 'doughnut' | 'bar'; horizontal: boolean; labels: string[]; values: number[] }` and `chartSpec(q: SurveyResultQuestion): ChartSpec | null`:
  - doughnut: Choice, Switch;
  - vertical bar: Scale, Stars;
  - horizontal bar: MultiChoice, External, Ranking (values = average positions);
  - null: everything else, or `answeredCount === 0`.
- Produces `seriesColors(count: number, read: (name: string) => string): string[]`, following the colour rule in Global Constraints.

- [ ] **Step 1: Write the failing specs.**
  - The API spec: URL, unwrap, quiet context. Follow the `HttpTestingController` pattern of `field-rules.api.spec.ts`.
  - `result-charts.spec.ts`:
    - `percent` rounds, and is 0 for nothing answered;
    - `countRows` for Choice keeps the removed option with `offered false`;
    - External adds "Others";
    - `chartSpec` returns the right type per kind, and null for Text and for zero answered;
    - `seriesColors(10, read)` gives series1..4, then the same with alpha 0.6, then series1 again.
- [ ] **Step 2: Run them and watch them fail.** `npx ng test --watch=false --include='src/app/features/surveys/{data/survey-results.api,results/result-charts}.spec.ts'` fails.
- [ ] **Step 3: Implement the model, the API and the pure helpers.**
- [ ] **Step 4: Run them and watch them pass.** Same command: PASS.

### Task 5: Question result card (gss-ui)

**Files:**
- Modify: `package.json` / `package-lock.json` (`npm install chart.js@^4`)
- Create: `src/app/features/surveys/results/result-chart.component.ts` (wraps `p-chart`)
- Create: `src/app/features/surveys/results/result-question.component.ts` + `.html` + `.scss` + `.spec.ts`

**Interfaces:**
- Consumes `chartSpec`, `countRows`, `seriesColors`, `SurveyResultQuestion`.
- Produces `<app-result-chart [spec]="ChartSpec" [label]="string" />`:
  - `role="img"` and `[attr.aria-label]="label"` on its host;
  - reads colours with `getComputedStyle(document.documentElement).getPropertyValue`;
  - legend only for doughnuts; no animation when `prefers-reduced-motion: reduce`.
- Produces `<app-result-question [question]="SurveyResultQuestion" [index]="number" />`. Per kind:
  - **heading:** `{index}. {name}`, with "{n} answered" beside it.
  - **Chart kinds:** `<app-result-chart>`, plus a `<table>` from `countRows` with the columns Answer / Count / Percent. A no-longer-offered option shows "(no longer offered)" after its label.
  - **Stars:** "{average} average" in large text, the chart and the table.
  - **Ranking:** an ordered list "{name} · average position {x}".
  - **Number:**
    - Average, Lowest and Highest, formatted with `DecimalPipe` to `decimalPlaces` (default 2, 0 for Number);
    - for Currency, `CurrencyPipe` with `currencyCode`;
    - then the latest list.
  - **Text:** "Latest answers" list, or "No answers yet" when it is empty.
  - **Consent:** "{n} agreed".
  - **Signature:** "{n} signed".
  - **Other:** "{n} answered".
  - The chart's `aria-label` reads "{name}: " followed by the rows as "{label} {count} ({percent}%)", joined by ", ".

- [ ] **Step 1: Write the failing spec `result-question.component.spec.ts`.** Override `ResultChartComponent` with a stub, since jsdom has no canvas. Tests:
  - Choice: the table rows "A 2 67%", "B 0 0%" and "X (no longer offered) 1 33%", and the stub receives a doughnut spec;
  - Stars: the average text "3.0 average";
  - Ranking: the order in the list;
  - Currency: an amount formatted with the code;
  - Text: the latest values;
  - Signature: "2 signed", with no list;
  - a question with 0 answered draws no chart.
- [ ] **Step 2: Run it and watch it fail.** `npx ng test --watch=false --include='src/app/features/surveys/results/result-question.component.spec.ts'` fails.
- [ ] **Step 3: Install and implement.** Run `npm install chart.js@^4`, then implement both components. Import `ChartModule` from `primeng/chart` only in `result-chart.component.ts`.
- [ ] **Step 4: Run it and watch it pass.** Same command: PASS.

### Task 6: Results page, route, links, i18n and docs (gss-ui)

**Files:**
- Create: `src/app/features/surveys/results/survey-results.page.ts` + `.html` + `.scss` + `.spec.ts`
- Create: `src/app/features/surveys/results/poll-while-visible.ts` (+ `.spec.ts`)
- Modify: `src/app/features/surveys/surveys.routes.ts` (+ `surveys.routes.spec.ts`)
- Modify: `src/app/features/surveys/list/survey-list.page.ts` (row action), `survey-list.page.spec.ts`
- Modify: `src/app/features/surveys/workspace/survey-workspace.page.html` (+ spec)
- Modify: `src/locale/messages.json` (extract), `public/i18n/gu.json`, `public/i18n/hi.json`
- Modify: `README.md`, `docs/api-contract.md`

**Interfaces:**
- Consumes `SurveyResultsApi.summary`, `<app-result-question>`.
- Produces `pollWhileVisible(reload: () => void, everyMs = 30_000): void`, called in an injection context. It runs `reload` every `everyMs` while `document.visibilityState === 'visible'`, runs it at once when the tab becomes visible again, and stops on destroy (`DestroyRef`).
- Produces the route `:id/results`. It sits above `:id`, like `:id/preview`, with `canActivate: [requirePermission(ModuleCode.surveys, 'view')]`, title "Results" (`@@surveys.route.results`), loading `SurveyResultsPage`.

- [ ] **Step 1: Write the failing specs.**
  - `poll-while-visible.spec.ts`, with fake timers:
    - calls at 30 s and at 60 s;
    - none while `visibilityState` is `hidden`;
    - one call right away on `visibilitychange` to visible;
    - none after the fixture is destroyed.
  - `survey-results.page.spec.ts`, with `SurveyResultsApi` and `SurveysApi` faked and `ResultQuestionComponent` stubbed:
    - the header shows "{n} responses" and the last response date;
    - one card per question, grouped under section names;
    - with 0 responses, "No responses yet" and the questions still listed;
    - Refresh calls `summary` again;
    - a failed refresh keeps the cards and shows "Could not refresh";
    - a first-load failure shows `app-load-error`;
    - a 404 redirects to `/surveys` (`redirectOnNotFound`).
  - The routes spec: `:id/results` is above `:id` and needs `view`.
  - The list spec: the row menu has "Results" linking to `['/surveys', id, 'results']` for a viewer.
  - The workspace spec: the header has a "Results" link.
- [ ] **Step 2: Run them and watch them fail.** `npx ng test --watch=false --include='src/app/features/surveys/{results,list,workspace}/**/*.spec.ts' --include='src/app/features/surveys/surveys.routes.spec.ts'` fails.
- [ ] **Step 3: Implement the page.**
  - Loading: `injectQuery(this.id, (id) => api.summary(id), { keepPreviousValue: true })`, plus a `lastSummary` signal set from each value, so an error after a success keeps the cards. `pollWhileVisible(() => this.summary.reload())`.
  - Header: `app-page-header` with Surveys crumbs, the survey name (`SurveysApi.get`) and a Refresh button. Then the line "{n} responses · Last response {date}", using `DatePipe` `medium`, or "No responses yet". Then "Updated {time}", the client time of the last success.
  - Body: question cards in API order, with a section heading whenever `sectionName` changes.
  - Links: the list row action "Results" (icon `pi pi-chart-bar`) after Preview, for everyone who can view. In the workspace header, a text `pButton` link "Results" before "Review and publish".
- [ ] **Step 4: Run them and watch them pass.** Same command: PASS.
- [ ] **Step 5: Handle the text.** Run `npm run i18n:extract`. Add every new id to `public/i18n/gu.json` and `hi.json` as draft translations.
- [ ] **Step 6: Update the docs.**
  - README: a "Survey results" paragraph covering the route, what each kind shows, polling, the chart.js dependency and the count tables.
  - `docs/api-contract.md`: the endpoint and response shape.
- [ ] **Step 7: Run every gss-ui check.** Run `npm run lint`, `npm run format:check`, `npm test -- --watch=false` and `npx ng build`. Expected: all pass, and the build shows `chart.js` only in the results lazy chunk (check the lazy chunk names in the build output).
- [ ] **Step 8: Re-run the gss-api checks from Task 3 Step 6, then report.** No commit unless the user asks.
