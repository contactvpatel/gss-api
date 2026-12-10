# Browse Individual Responses (Gap A2) Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Owners page through a survey's responses one at a time, each drawn read-only as the survey with that respondent's answers, with "n of N" arrows, a respondent picker and who/when, never revealing an anonymous respondent.

**Architecture:** gss-api adds a read-only repository over `dbo.SurveyResponse` (a page of respondents; one response with its place and neighbours), a service that applies the anonymity rules and asks MIS for names once per request, and `SurveyResponsesController` with two GETs. gss-ui adds Summary/Responses tabs to the Results page and a Responses page that loads the survey render once and draws each response with `HostedSurveyComponent` in `View` mode.

**Tech Stack:** .NET 10, Dapper, SQL Server, xUnit/Moq/FluentAssertions; Angular (signals, `injectQuery`), PrimeNG, Vitest.

**Spec:** `docs/superpowers/specs/2026-12-07-survey-individual-responses-design.md`

## Global Constraints

- Read only: no migration, no change to any legacy table, view or procedure. An index only if measured as needed, as a new idempotent script.
- No DTO, log message or response carries `CreatedBy`, `LastUpdatedBy`, `PersonId`, `PositionId`, `RoleId`, `PersonEntityId`, `EventId` or `SurveyOccurrenceId`.
- Anonymous = survey anonymity `Yes`, or `Optional` with `PersonId` null. Anonymous rows: `name`, `subjectName`, `entityName` null, and their IDs never go to MIS.
- `name` = MIS name of `CreatedBy` (null when 0 or unknown); `subjectName` = MIS name of `PersonId` when set and different from `CreatedBy`; `entityName` = `dbo.MisEntity` name of `EntityId`, else `PersonEntityId`.
- Arrival order = `SurveyResponseId` ascending over active rows (`IsDeleted = 0`); `number` from 1.
- `pageSize` 1 to 100, default 50; `page` from 1.
- MIS failure: names null, `namesUnavailable: true`, one Warning log; the request still succeeds.
- API conventions (CLAUDE.md): CRLF in API files, `Response<T>`, `Result<T>`, `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`, `RejectSurveyAsync`, `[ClientCache]`, `{id:int:min(1)}`, `ConfigureAwait(false)`, no `Task.WhenAll`, MIS outside any Unit of Work.
- UI conventions: LF, OnPush standalone components, `$localize` with ids `surveys.responses.*`, Gujarati and Hindi drafts, `injectQuery`.
- Commit only when the user asks (no per-task commits).

## Review Focus

1. An `Optional` survey whose rows mix `PersonId` null and set: only the null ones are anonymous, and no ID of theirs reaches MIS. Test in Task 2.
2. `CreatedBy = 0` (link without `uid`): named response with `name` null, never a MIS call for 0. Test in Task 2.
3. A response ID of another survey, or a deleted one: 404, not someone else's answers. Test in Task 1 (repository) and Task 3 (API).
4. Going to a number beyond the total, 0, or text: the box refuses it and nothing loads. Test in Task 5.
5. A response with an answer to a question no longer on the survey: the response still draws (the renderer ignores it). Test in Task 5.

---

### Task 1: Read repository

**Files:**
- Create: `src/GSS.Core/Models/SurveyResponseBrowse.cs` (`SurveyResponseRow`, `SurveyResponsePageRows`, `SurveyResponsePlace`)
- Create: `src/GSS.Core/Interfaces/ISurveyResponseBrowseRepository.cs`
- Create: `src/GSS.Infrastructure/Repositories/SurveyResponseBrowseRepository.cs`
- Modify: `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs` (register)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyResponseBrowseRepositoryIntegrationTests.cs`

**Interfaces:**
- Produces:
  - `SurveyResponseRow { int SurveyResponseId; int CreatedBy; int? PersonId; string? EntityName; DateTime Created; DateTime LastUpdated }` (Core, internal to the server; never a DTO)
  - `SurveyResponsePageRows { IReadOnlyList<SurveyResponseRow> Rows; int Total }`
  - `SurveyResponsePlace { SurveyResponseRow Row; int Number; int Total; int? PreviousId; int? NextId }`
  - `ISurveyResponseBrowseRepository.GetPageAsync(int surveyId, int page, int pageSize, CancellationToken) → Task<SurveyResponsePageRows>`
  - `ISurveyResponseBrowseRepository.GetPlaceAsync(int surveyId, int surveyResponseId, CancellationToken) → Task<SurveyResponsePlace?>` (null when not an active response of the survey)
  - `ISurveyResponseBrowseRepository.GetEntityNamesAsync(IReadOnlyList<int> entityIds, CancellationToken) → Task<IReadOnlyDictionary<int, string>>`

- [ ] **Step 1: Write failing integration tests** (seed helpers as in `SurveyResultsRepositoryIntegrationTests`; responses also set `CreatedBy`, `PersonId`, `EntityId`, `PersonEntityId`; seed two `dbo.MisEntity` rows):
  - `GetPage_ListsActiveResponsesInArrivalOrder_WithTotal`: 5 active + 1 deleted + 1 of another survey; page 2 size 2 → the 3rd and 4th IDs, `Total == 5`.
  - `GetPage_NamesEntity_FromEntityId_ElsePersonEntityId`: `EntityId` set → its name; `EntityId` null, `PersonEntityId` set → that name; neither → null.
  - `GetPlace_GivesNumberTotalAndNeighbours`: 3rd of 5 → `Number 3, Total 5, PreviousId = 2nd, NextId = 4th`; first → `PreviousId null`; last → `NextId null`; deleted responses skipped as neighbours.
  - `GetPlace_OtherSurveyOrDeleted_IsNull`.
  - `GetEntityNames_ReturnsKnownOnly`.
- [ ] **Step 2: Run** `dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~SurveyResponseBrowseRepository"`. Expected: build error (types missing).
- [ ] **Step 3: Implement** with `DapperCalls.ReadAsync` as `SurveyResultsRepository` does. Page: `OFFSET (@Page - 1) * @PageSize ROWS FETCH NEXT @PageSize ROWS ONLY` over `SurveyId = @SurveyId AND IsDeleted = 0 ORDER BY SurveyResponseId`, `LEFT JOIN dbo.MisEntity` on `COALESCE(EntityId, PersonEntityId)`, plus `COUNT(*)` in the same batch (`QueryMultipleAsync`). Place: one batch with the row, `COUNT(*)` of active IDs `<=` it, total, `MAX(id) <` and `MIN(id) >`.
- [ ] **Step 4: Run** the same filter. Expected: PASS. Then time both reads on the A1 seed size (25,000 responses) if seeded data is available; record the reads in the ledger.

### Task 2: Service, identity rules and DTOs

**Files:**
- Create: `src/GSS.Business/DTOs/SurveyResponseBrowseDto.cs` (`SurveyResponsePageDto`, `SurveyResponseListItemDto`, `SurveyResponseDetailDto`)
- Create: `src/GSS.Business/Helpers/SurveyRespondents.cs`
- Create: `src/GSS.Business/Services/Interfaces/ISurveyResponsesService.cs`, `src/GSS.Business/Services/SurveyResponsesService.cs`
- Modify: `src/GSS.Business/Helpers/SurveyLaunchValues.cs` (add `SurveyAnonymity.FromCodeName(string?)`), `src/GSS.Business/Services/SurveyLaunchService.cs` (use it), `src/GSS.Business/DependencyInjection.cs`
- Test: `tests/GSS.UnitTests/Business/Helpers/SurveyRespondentsTests.cs`, `tests/GSS.UnitTests/Business/Services/SurveyResponsesServiceTests.cs`

**Interfaces:**
- Consumes: Task 1; `ISurveyService.GetDetailAsync`/`GetLookupsAsync`; `ISurveyQuestionService.GetAsync`; `ISurveyResponseRepository.GetAnswersAsync`; Core `IMisService.GetPersonProfilesAsync`; `SurveyExternalOptionsService` type-name constants.
- Produces:
  - `SurveyResponseListItemDto { int SurveyResponseId; int Number; bool Anonymous; string? Name; string? SubjectName; string? EntityName; DateTime Created; DateTime LastUpdated }` (dates `DateTimeKind.Utc`)
  - `SurveyResponsePageDto { IReadOnlyList<SurveyResponseListItemDto> Items; int Page; int PageSize; int Total; bool HasMore; bool NamesUnavailable }`
  - `SurveyResponseDetailDto` = the list item's fields + `int Total; int? PreviousId; int? NextId; IReadOnlyList<SurveyLaunchAnswerDto> Answers; IReadOnlyDictionary<int, IReadOnlyList<SurveyExternalOptionDto>> ExternalOptions; bool NamesUnavailable`
  - `SurveyRespondents.IsAnonymous(string anonymity, int? personId) → bool`; `SurveyRespondents.PersonIdsToName(IEnumerable<SurveyResponseRow>, string anonymity) → IReadOnlyList<int>`; `SurveyRespondents.FullName(MisPersonModel) → string?`
  - `ISurveyResponsesService.GetPageAsync(int surveyId, int page, int pageSize, CancellationToken) → Task<Result<SurveyResponsePageDto>>`; `GetAsync(int surveyId, int surveyResponseId, CancellationToken) → Task<Result<SurveyResponseDetailDto>>`

- [ ] **Step 1: Failing helper tests** (`SurveyRespondentsTests`): `IsAnonymous("Yes", 5) == true`; `("Optional", null) == true`; `("Optional", 5) == false`; `("No", null) == false`. `PersonIdsToName` on rows `{CreatedBy 7, PersonId null}`, `{CreatedBy 0, PersonId 9}`, `{CreatedBy 7, PersonId 7}` with `"No"` → `[7, 9]` (distinct, no 0); with `"Yes"` → `[]`; with `"Optional"` → only rows whose `PersonId` is set contribute (`[9, 7]` here, set-equal). `FullName({First "Ramesh", Middle " ", Last "Patel"}) == "Ramesh Patel"`; all blank → null.
- [ ] **Step 2: Failing service tests** (Moq repositories and MIS; real helper):
  - `GetPage_MissingSurvey_IsNotFound`.
  - `GetPage_NamesRespondentAndSubject`: row `CreatedBy 7, PersonId 9` on a `No` survey, MIS returns 7 and 9 → `Name "A B"`, `SubjectName "C D"`; row `CreatedBy 7, PersonId 7` → `SubjectName null`; `Number`s are `(page-1)*pageSize + i + 1`; `HasMore` when `page*pageSize < Total`.
  - `GetPage_OptionalSurvey_HidesAnonymousRows_AndNeverSendsTheirIds`: rows `{CreatedBy 7, PersonId null, EntityName "X"}` and `{CreatedBy 8, PersonId 8}` → first `Anonymous`, all names and entity null; MIS called with exactly `[8]`.
  - `GetPage_CreatedByZero_NoName_NoMisCall` (no named IDs → MIS not called).
  - `GetPage_MisFails_NamesNullAndFlagged` (`ExternalServiceException` → `NamesUnavailable`, names null, still success).
  - `Get_UnknownResponse_IsNotFound`; `Get_GivesAnswersFirstPerQuestion_AndPlace`.
  - `Get_LabelsExternalAnswers`: a Center Drop Down answer `ResponseId 40` → `ExternalOptions[q] == [{40, entity name}]`; a Pujya Saint Name answer → the MIS name (same MIS call as the respondent's); unknown → `"#41"`.
- [ ] **Step 3: Run** `dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore --filter "FullyQualifiedName~SurveyRespondents|FullyQualifiedName~SurveyResponsesService"`. Expected: build error.
- [ ] **Step 4: Implement.** Anonymity from the survey detail's `SurveyAnonymousTypeId` and lookups through `SurveyAnonymity.FromCodeName` (the launch service's switch moved there). One MIS call per request with the respondent IDs plus external person IDs; catch only `ExternalServiceException`, log Warning (`[LoggerMessage]`) without IDs.
- [ ] **Step 5: Run** the filter and `--filter "FullyQualifiedName~SurveyLaunchService"`. Expected: PASS.

### Task 3: Controller, validation, API tests, API docs

**Files:**
- Create: `src/GSS.Api/Controllers/SurveyResponsesController.cs`, `src/GSS.Api/Models/SurveyResponsesQuery.cs` (`Page = 1`, `PageSize = 50`), `src/GSS.Api/Validators/SurveyResponsesQueryValidator.cs`
- Create: `.docs/features/survey-responses-feature.md` (template headings as `survey-results-feature.md`); Modify: `.docs/README.md`, `tests/GSS.ArchitectureTests/DocumentationTests.cs` (`ApprovedTopics`)
- Test: `tests/GSS.IntegrationTests/API/SurveyResponsesApiIntegrationTests.cs`

**Interfaces:**
- Consumes: Task 2 service.
- Produces: `GET api/v1/surveys/{id}/responses?page=&pageSize=` → `Response<SurveyResponsePageDto>`; `GET api/v1/surveys/{id}/responses/{responseId:int:min(1)}` → `Response<SurveyResponseDetailDto>`.

- [ ] **Step 1: Failing API tests** (pattern of `SurveyResultsApiIntegrationTests`, `FakeMisService` for names):
  - `List_ReturnsPage` (200, items in order, total).
  - `List_BadPageSize_Is400` (`pageSize=0`, `pageSize=101`, `page=0`).
  - `Get_ReturnsResponseWithNeighbours` (200).
  - `Get_ResponseOfAnotherSurvey_Is404`.
  - `Get_NeverReturnsIdsOfPeople`: the raw JSON of list and detail has none of the property names `createdBy`, `personId`, `positionId`, `roleId`, `personEntityId`, `eventId`, `surveyOccurrenceId`.
- [ ] **Step 2: Run** `dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~SurveyResponsesApi"`. Expected: FAIL (404 route).
- [ ] **Step 3: Implement** the controller like `SurveyResultsController` (`RejectSurveyAsync`, `[ClientCache]`, `ErrorResponse`/`HandleNotFound` for the two-ID route); write the feature doc (what counts, anonymity rules, identity columns, MIS failure, performance) and register it.
- [ ] **Step 4: Run** the filter, then `dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --no-restore`. Expected: PASS (OpenAPI summaries, route constraints, documentation topics).

### Task 4: UI data layer and labels

**Files (gss-ui):**
- Create: `src/app/features/surveys/data/survey-responses.model.ts`, `survey-responses.api.ts` (+ `.spec.ts`)
- Create: `src/app/features/surveys/results/respondent-label.ts` (+ `.spec.ts`)

**Interfaces:**
- Produces: `SurveyResponsesApi.page(surveyId: string, page: number, pageSize?: number): Observable<SurveyResponsePage>`; `SurveyResponsesApi.get(surveyId: string, responseId: string): Observable<SurveyResponseDetail>`; `respondentName(r: { anonymous; name; subjectName }): string` ("Anonymous", "Name not found", "A (for B)"); `respondentOption(r: SurveyResponseListItem, locale: string): string` ("12 · Ramesh Patel · Bochasan · Dec 7, 2026"; entity skipped when null).

- [ ] **Step 1: Failing specs**: the api builds `/v1/surveys/7/responses?page=2&pageSize=50` and `/v1/surveys/7/responses/31` and unwraps `data`; label cases above.
- [ ] **Step 2: Run** `npx ng test --watch=false --include='src/app/features/surveys/data/survey-responses.api.spec.ts' --include='src/app/features/surveys/results/respondent-label.spec.ts'`. Expected: FAIL (missing modules).
- [ ] **Step 3: Implement** as `survey-results.api.ts` does.
- [ ] **Step 4: Run** the same. Expected: PASS.

### Task 5: Responses page, tabs and routes

**Files (gss-ui):**
- Create: `src/app/features/surveys/results/results-tabs.component.ts` (two router links styled as tabs, `aria-current="page"` on the active one)
- Create: `src/app/features/surveys/results/survey-responses.page.ts/.html/.scss` (+ `.spec.ts`)
- Create: `src/app/features/surveys/results/respondent-picker.component.ts` (+ `.spec.ts`): PrimeNG `p-select` with lazy virtual scroll over `SurveyResponsesApi.page`, 50 per page
- Modify: `survey-results.page.html` (tabs), `surveys.routes.ts` (+ spec): `:id/results/responses` and `:id/results/responses/:responseId`, both above `:id`, view permission

**Interfaces:**
- Consumes: Task 4; `SurveyRenderApi.get`; `HostedSurveyComponent` (`form: HostedSurveyForm` with `mode: 'View'`, `save` never called).

- [ ] **Step 1: Failing specs** (`survey-responses.page.spec.ts`, stubbed APIs):
  - `opens the first response when none is named` (navigates, replacing the URL, to page 1's first item; "No responses yet" when the page is empty).
  - `shows n of N, the respondent and when` ("12 of 1,284"; "Ramesh Patel (for Mira Patel) · Bochasan"; "Submitted …", and "Last changed …" only when it differs).
  - `steps with the arrows, disabled at the ends`.
  - `goes to a number` (valid number → the page holding it → navigates; `0`, `N+1` and text are refused with a message and nothing loads).
  - `draws the response read-only` (`app-hosted-survey` gets `mode: 'View'`, the answers and external options; an answer to a question not in the render still draws).
  - `says a deleted response no longer exists` (404 → message with a link to the first response) and `offers Retry when loading fails`.
  - `notes missing names` when `namesUnavailable`.
  - Picker spec: lists "n · name · entity · date" and choosing one navigates.
  - Routes spec: both new paths load the Responses page with view permission; tabs link Summary ↔ Responses.
- [ ] **Step 2: Run** `npx ng test --watch=false --include='src/app/features/surveys/results/**/*.spec.ts' --include='src/app/features/surveys/surveys.routes.spec.ts'`. Expected: FAIL.
- [ ] **Step 3: Implement.** The render loads once per survey id; the response query is keyed on `responseId`; arrows and picker navigate with `replaceUrl: true` (so Back leaves the Responses tab); Refresh reloads the current response.
- [ ] **Step 4: Run** the same. Expected: PASS.

### Task 6: Translations, docs, full checks

**Files:**
- Modify (gss-ui): `src/locale/messages.json` (extract), `public/i18n/gu.json`, `public/i18n/hi.json` (drafts for every new `surveys.responses.*` id), `README.md` (Results paragraph), `docs/api-contract.md` (Survey responses section)
- Modify (gss-api): `.docs/architecture/survey-feature-gap-analysis.md` (A2 row Built, intro, tracking row Done)

- [ ] **Step 1:** `npm run i18n:extract`; add drafts; run `npm run lint`, `npm run format:check`, `npm test`, `npx ng build`. Expected: all pass.
- [ ] **Step 2:** gss-api required checks: `dotnet format GSS.slnx --no-restore --verify-no-changes`, `dotnet build GSS.slnx --no-restore`, unit, architecture, `pwsh scripts/verify-scaffold.ps1`, integration. Expected: all pass, 0 warnings.
