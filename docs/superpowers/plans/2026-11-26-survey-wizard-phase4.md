# Survey Wizard Phase 4 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** REST API for the survey list's Clone and Assign actions.

**Architecture:** Clone is one Business service that copies a survey's rows through the existing repositories in one transaction. Assign reads MIS, works out periods, covered entities, owners and missing rows in pure static helpers, then writes `SurveyAssignment`, `SurveyAssignmentOwner` and `SurveyOccurrence` under the survey lock. Preview runs the same path without writing. One index migration.

**Tech Stack:** .NET 10, ASP.NET Core controllers, Dapper, SQL Server, DbUp, FluentValidation, Mapster, xUnit, Moq, FluentAssertions.

**Spec:** [`docs/superpowers/specs/2026-11-26-survey-wizard-design.md`](../specs/2026-11-26-survey-wizard-design.md) (Phase 4 and Shared Behavior). Read it, [the surveys feature doc](../../../.docs/features/surveys-feature.md) and the root `CLAUDE.md` before starting.

## Global Constraints

- Copy the phase 3 slices: `SurveyCoverage*` and `SurveyOwner*` service, controller, repositories, validators and tests.
- Every endpoint returns `Response<T>`; services return `Result<T>`; no exceptions for expected outcomes.
- Permissions: `ModuleCode.CloneSurvey` (`SURCLON`) and `ModuleCode.SurveyAssignment` (`SURASG`), both `AccessType.Access`.
- Every `int` route value `{x:int:min(1)}`. A survey outside `ManageableDepartmentIds` is 404.
- `POST clone` is `[Idempotent]`. The assignment routes call MIS, so they are not.
- MIS is called before `ExecuteInTransactionAsync`, never inside it. No `Task.WhenAll`.
- Every write locks the survey first (`LockAndGetAsync`). Batch writes are chunked at `BatchLimits.MaxBatchSize` (1000).
- Assignment rows are only added: never updated or removed. Due date is end date plus 5 days.
- Periods are `yyyy-MM`, worked out for at most 600 months from the schedule's start month.
- Clone name: required, at most 250 characters, the messages of `CreateSurveyDtoValidator`.
- MIS wire names: `positionId`, `roleId`, `entityId`, `personId`, `assignedEntity`, `hierarchyName`.
- Injected dependencies are required; `ConfigureAwait(false)` in Business and Infrastructure; reads use a fixed number of queries.
- Controller and DTO `///` comments are public OpenAPI text: no doc links, signatures or implementation notes.
- DTOs are `sealed record`s with `init`; repositories are `sealed`; repository SQL members use constants only.
- Keep each edited file's line endings (most are CRLF; new `.cs` files CRLF).
- Commit steps run only if the user authorized commits for this execution.

Exact messages:

| Case | Result | Message |
| --- | --- | --- |
| Not a Karyakar Report | 409 | `Only a Karyakar Report survey can be assigned.` |
| Not active | 409 | `Publish the survey before assigning it.` |
| No schedule | 409 | `The survey needs a schedule.` |
| Unknown frequency | 409 | `The survey's schedule has an unknown frequency.` |
| Owner type codes missing | 400 | `Survey owner types are not configured.` |
| No primary owner | 409 | `The survey needs a primary owner.` |
| No coverage | 409 | `The survey needs coverage.` |
| Period not offered | 400 | `Periods {list} can't be assigned.` |
| Department unknown to MIS | 400 | `SurveyDivision.UnknownDepartment` |
| Schedule level not Region, center or zone | 409 | `The survey's schedule has a geo level that can't be assigned.` |
| No primary position (assign only) | 409 | `Nobody can be assigned: no covered entity has a primary owner position.` |
| Data changed between MIS read and lock | 409 | `SurveyReport.Changed` |

## Review Focus

1. Assigning the same periods twice adds no rows. (Tasks 7 and 10)
2. A schedule ending `9999-12-31` lists periods without an exception or an endless response. (Task 5)
3. A legacy survey with more than 1000 rows in one table clones completely. (Task 1)
4. A coverage row that covers nothing is counted as ignored and does not fail the preview. (Task 6)
5. An MIS position with no `assignedEntity`, a blank hierarchy name or no person is handled, not a 500. (Tasks 4 and 7)

## File Structure

| Layer | New files |
| --- | --- |
| Core | `Entities/SurveyAssignment.cs`, `SurveyAssignmentOwner.cs`, `SurveyOccurrence.cs`; `Interfaces/ISurveyAssignmentRepository.cs`, `ISurveyAssignmentOwnerRepository.cs`, `ISurveyOccurrenceRepository.cs`; `Models/MisOwnerPositionModel.cs`, `MisAssignedEntityModel.cs` |
| Infrastructure | `Repositories/SurveyAssignmentRepository.cs`, `SurveyAssignmentOwnerRepository.cs`, `SurveyOccurrenceRepository.cs`; `DbUp/Migrations/20261126-180000-GSS-008-Survey-Assignment-Indexes.sql` |
| Business | `DTOs/CloneSurveyDto.cs`, `MisOwnerPositionDto.cs`, `SurveyAssignment*Dto.cs`; `Models/SurveyPeriod.cs`, `SurveyCoveragePlan.cs`, `SurveyAssignmentPlanModels.cs`; `Helpers/SurveyAssignmentCalendar.cs`, `SurveyCoveredEntities.cs`, `SurveyOwnerMatching.cs`, `SurveyAssignmentPlan.cs`; `Services/SurveyCloneService.cs`, `SurveyAssignmentService.cs` and interfaces; two validators |
| Api | `Controllers/SurveyAssignmentController.cs` |

All paths are under `src/GSS.<Layer>/`. Tests mirror them under `tests/GSS.UnitTests/` and `tests/GSS.IntegrationTests/`.

Test commands (`<F>` is a class name):

```bash
dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --no-restore
```

**Baseline:** all checks in `CLAUDE.md` pass at commit `1650083` (unit 1522, architecture 146, integration 206).

---

### Task 1: Clone service

**Files:**

- Create: `DTOs/CloneSurveyDto.cs`, `Validators/CloneSurveyDtoValidator.cs`, `Services/SurveyCloneService.cs`, `Services/Interfaces/ISurveyCloneService.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs`
- Test: `SurveyCloneServiceTests`, `CloneSurveyDtoValidatorTests`

**Interfaces:**

- Consumes: `ISurveyRepository` (`LockAndGetAsync`, `AddAsync`, `GetDetailAsync`); `GetBySurveyAsync` of the template, field rule, schedule, owner and entity repositories; `ISurveyTemplateRegularExpressionRepository.GetByTemplatesAsync`; `GetByRulesAsync` of the condition and action repositories; `AddRangeAsync` of all; `IUnitOfWork`.
- Produces: `CloneSurveyDto { string Name }`; `ISurveyCloneService.CloneAsync(int surveyId, CloneSurveyDto dto, CancellationToken ct = default)` → `Result<SurveyDto>`.

Behavior:

- All reads and writes inside one `ExecuteInTransactionAsync`, source locked first.
- New survey: every source column, with `Name` from the request and `IsActive` false.
- Child rows are new objects (ID 0) copying every business column; foreign keys point to the new survey, template and rule IDs. Only the first schedule (lowest ID) is copied.
- `GetByTemplatesAsync` and `GetByRulesAsync` are not called with an empty list; empty lists are not written.
- No validation of stored values. Assignment, occurrence and response tables are not touched.
- Returns the new survey from `GetDetailAsync`; logs one Information line with both IDs.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `CloneAsync_CopiesEverySurveyColumn_AsInactiveDraft` | new name, `IsActive` false, and each of description, sub type, department, assignment type, anonymity, multi-language, primary language, language metadata, data dump flag |
| `CloneAsync_CopiesQuestionsWithLayout_AndRemapsValidations` | question, flags, order, remarks, section, `LayoutRow`; each validation on its new template ID |
| `CloneAsync_CopiesRules_OnNewRuleIds` | rule name and operator; conditions (question, comparison, response, value) and actions (action, question) on new IDs |
| `CloneAsync_CopiesFirstScheduleOwnersAndCoverage` | one schedule (lowest ID), all columns |
| `CloneAsync_SourceEntitiesAreNotModified` | source IDs unchanged |
| `CloneAsync_BareSurvey_AddsOnlyTheSurvey` | no child reads by ID list, no child writes |
| `CloneAsync_MoreThanOneBatch_WritesInChunks` (Review Focus 3) | 1001 templates: writes of 1000 and 1, validations still on the right template |
| `CloneAsync_LocksBeforeReading` / `_MissingSurvey_IsNotFound` / `_ReturnsTheNewSurvey` | order, no write, DTO |
| Validator: empty and 251 characters fail, 250 passes | messages |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyClone`, then `CloneSurveyDtoValidatorTests`). Expected: compile failure.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** those and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey clone service`

---

### Task 2: Clone endpoint

**Files:**

- Modify: `src/GSS.Api/Authorization/AsmPermission.cs` (add `[Description("SURCLON")] CloneSurvey`), `src/GSS.Api/Controllers/SurveyController.cs`
- Test: `SurveyControllerTests`

**Interfaces:**

- Consumes: Task 1.
- Produces: `POST /surveys/{id}/clone`, action `Clone(int id, CloneSurveyDto dto, CancellationToken ct)` with `[Idempotent]`; `SurveyController` gains an `ISurveyCloneService` constructor parameter.

Behavior: scope check (403), source in the manageable departments (404 naming `Survey`), then `CreateResourceOrErrorAsync` with `nameof(GetById)` and the new ID; message `Survey cloned successfully`.

- [ ] **Step 1: Write the failing tests:** `Clone_NoScope_Is403`, `Clone_OtherDepartment_Is404_WithoutCloning`, `Clone_Success_Is201_PointingToTheNewSurvey`, `Clone_NotFoundResult_Is404`, and `Clone_RequiresCloneAccess_AndIsIdempotent` (the action's attributes).
- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyControllerTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same, `ModuleCodeExtensionsTests` and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey clone endpoint`

---

### Task 3: Assignment tables, repositories and indexes

**Files:**

- Create: the three entities, repository interfaces and repositories; the migration
- Modify: `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs`, `tests/GSS.ArchitectureTests/RepositorySqlTests.cs` (add the three names), `MigrationScriptTests.cs` (script and SHA-256), `scripts/verify-scaffold.ps1` (allow the script), `tests/GSS.IntegrationTests/Persistence/SchemaDesignIntegrationTests.cs` (remove `FK_SurveyAssignment_Survey`, `FK_SurveyAssignmentOwner_SurveyAssignment`, `FK_SurveyOccurrence_SurveyAssignment`)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyAssignmentRepositoryIntegrationTests.cs`

**Interfaces:**

- Produces entities (each `: EntityBase`):
  - `SurveyAssignment { int SurveyAssignmentId; int SurveyId; int GeoLevelId; int EntityId; int SurveyOwnerTypeId; int PositionId; int? PersonId }`
  - `SurveyAssignmentOwner { int SurveyAssignmentOwnerId; int SurveyAssignmentId; int SurveyOwnerTypeId; int PositionId; int? PersonId }`
  - `SurveyOccurrence { int SurveyOccurrenceId; int SurveyAssignmentId; DateTime SurveyEndDate; DateTime SurveyDueDate; DateTime? SurveySubmittedDate }` (end and due batch columns `DATE`)
- Produces repositories, each `: IRepository<T>`; reads return active rows of the survey's active assignments, by ID:
  - `ISurveyAssignmentRepository.GetBySurveyAsync(int surveyId, ct)`
  - `ISurveyAssignmentOwnerRepository.GetBySurveyAsync(int surveyId, ct)`
  - `ISurveyOccurrenceRepository.GetBySurveyAsync(int surveyId, DateTime from, DateTime to, ct)` (end date inclusive) and `GetEndDatesAsync(int surveyId, ct)` → `IReadOnlyList<DateTime>`, distinct and ascending
- Migration: guarded nonclustered indexes `IX_SurveyAssignment_SurveyId`, `IX_SurveyAssignmentOwner_SurveyAssignmentId`, `IX_SurveyOccurrence_SurveyAssignmentId`.

- [ ] **Step 1: Write the failing tests** (seed as `SurveyReportRepositoryIntegrationTests`)

| Test | Asserts |
| --- | --- |
| `AddRangeAsync_RoundTripsEveryColumn` | all three, including null person, null submitted date, dates `2026-01-31` and `2026-02-05` |
| `GetBySurveyAsync_SkipsDeletedOtherSurveysAndDeletedAssignments` | all three reads |
| `Occurrences_GetBySurveyAsync_IncludesBothEnds` | dates on, inside and outside the range |
| `GetEndDatesAsync_IsDistinctAndAscending` | two assignments sharing a date |

Remove the three names from the schema test's list.

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyAssignmentRepositoryIntegrationTests`, then `SchemaDesignIntegrationTests`). Expected: compile failure; then the schema test fails naming the three foreign keys.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** both classes, the architecture tests and `pwsh scripts/verify-scaffold.ps1`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey assignment repositories`

---

### Task 4: MIS owner positions

**Files:**

- Create: `Core/Models/MisOwnerPositionModel.cs`, `MisAssignedEntityModel.cs`; `DTOs/MisOwnerPositionDto.cs`
- Modify: Core `IMisService`, Infrastructure `Services/External/MisService.cs`, `Helpers/JsonContext.cs`, Business `IMisService` and `MisService`, `Mappings/ExternalServiceMappingConfig.cs`, `tests/GSS.IntegrationTests/Fixtures/FakeMisService.cs` (stub throwing `NotSupportedException`)
- Test: both `MisServiceTests`

**Interfaces:**

- Produces: `MisOwnerPositionModel { int PositionId; int RoleId; int? EntityId; int? PersonId; List<MisAssignedEntityModel>? AssignedEntities }`; `MisAssignedEntityModel { string? HierarchyName }`.
- Produces: `MisOwnerPositionDto { int PositionId; int RoleId; int? EntityId; int? PersonId; IReadOnlyList<string> HierarchyNames }` (blank names dropped).
- Produces: `GetOwnerPositionsAsync(IReadOnlyList<int> roleIds, CancellationToken ct = default)` on both `IMisService`s; Core returns models, Business DTOs, uncached.

Behavior: URL `{Position}?roleId=1&roleId=2`; no IDs returns empty without a call; 100 IDs per request, one after another; a 404 is an empty result for that request; other failures throw. Follow `GetEntityChildrenAsync`.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `GetOwnerPositionsAsync_MisWireJson_Maps` | every member from raw JSON, `assignedEntity[].hierarchyName` |
| `GetOwnerPositionsAsync_RepeatsRoleIds_AndChunksByHundred` | exact query; 101 IDs make two requests |
| `GetOwnerPositionsAsync_NoIds_MakesNoCall` / `_NotFound_IsEmpty` / `_ServerError_Throws` | empty, empty, `ExternalServiceException` |
| Business: `GetOwnerPositionsAsync_MissingMembers_MapToEmpty` (Review Focus 5) | null `assignedEntity`, null and blank names, null person and entity |
| Business: `GetOwnerPositionsAsync_IsNotCached` | two calls |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `MisServiceTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same, the architecture tests and build the integration tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: read MIS owner positions`

---

### Task 5: Assignment periods

**Files:**

- Create: `Models/SurveyPeriod.cs`, `Helpers/SurveyAssignmentCalendar.cs`
- Test: `SurveyAssignmentCalendarTests`

**Interfaces:**

- Produces: `record SurveyPeriod(string Period, IReadOnlyList<DateOnly> Dates)`; `SurveyAssignmentCalendar.Periods(string frequency, DateOnly start, DateOnly end)` → `IReadOnlyList<SurveyPeriod>?` (null: unknown frequency), oldest first. Names, ignoring case: `Monthly`, `Quarterly`, `Term`, `One Time Only`, `Weekly`, `Bi Weekly`.

Behavior: the spec's Periods table. A term's start advances by `AddMonths(4)` from the previous start, as the legacy loop does. No date arithmetic past `9999-12-31`.

- [ ] **Step 1: Write the failing table test** (dates shown as month-day of 2025 unless a year is given)

| Frequency | Start to end | Periods: dates |
| --- | --- | --- |
| Monthly | 10-05 to 12-28 | `2025-10`: 10-31; `2025-11`: 11-30; `2025-12`: 12-31 |
| Monthly | 2028-02-01 to 2028-02-10 | `2028-02`: 2028-02-29 |
| Quarterly | 02-10 to 08-01 | `2025-03`: 03-31; `2025-06`: 06-30; `2025-09`: 09-30 |
| Term | 01-15 to 12-31 | `2025-05`: 05-31; `2025-09`: 09-30; `2026-01`: 2026-01-31 |
| Term | 01-01 to 03-31 | none |
| One Time Only | 10-05 to 12-10 | `2025-12`: 12-31 |
| Weekly | 10-05 to 11-02 | `2025-10`: 10-05, 10-12, 10-19, 10-26; `2025-11`: 11-02 |
| Weekly | 10-06 to 10-11 | none |
| Bi Weekly | 10-05 to 12-14 | `2025-10`: 10-05, 10-19; `2025-11`: 11-02, 11-16; `2025-12`: 12-07 |
| Bi Weekly | 10-20 to 10-31 | none |

Further tests: `UnknownFrequency_IsNull`; `NamesIgnoreCase`; `FarEnd_IsCappedAt600Months` (Review Focus 2: every frequency from `2025-01-01` to `9999-12-31` returns, no period later than `2074-12`, and from `9999-11-01` to `9999-12-31` does not throw).

- [ ] **Step 2: Run to verify it fails** (`<F>` = `SurveyAssignmentCalendarTests`).
- [ ] **Step 3: Implement.** A period is offered only when its month is within 600 months of the start month.
- [ ] **Step 4: Run** the same. Expected: PASS.
- [ ] **Step 5: Commit** `feat: work out survey assignment periods`

---

### Task 6: Covered entities

**Files:**

- Create: `Models/SurveyCoveragePlan.cs`, `Helpers/SurveyCoveredEntities.cs`
- Modify: `Helpers/SurveyGeoLevels.cs`
- Test: `SurveyCoveredEntitiesTests`, `SurveyGeoLevelsTests`

**Interfaces:**

- Consumes: `SurveyCoverageLevels`, `MisGeoLevelDto`, `MisEntityDto`, Core `SurveyEntity`.
- Produces:
  - `SurveyGeoLevels.KindOf(IReadOnlyList<MisGeoLevelDto> levels, int geoLevelId)` → `CoverageLevel?`
  - `record SurveyChildQuery(int? EntityTypeId, IReadOnlyList<int> ParentIds)`; `record SurveyCoveragePlan(IReadOnlySet<int> EntityIds, IReadOnlyList<SurveyChildQuery> ChildQueries, int IgnoredRows)`
  - `SurveyCoveredEntities.Plan(SurveyCoverageLevels schedule, IReadOnlyList<MisGeoLevelDto> geoLevels, IReadOnlyList<SurveyEntity> rows, IReadOnlyList<MisEntityDto> entities)` → `SurveyCoveragePlan`

Behavior: the spec's Covered Entities table. A row's level kind comes from its name (`KindOf`), so either center name works. "Every" takes entities at `schedule.ScheduleGeoLevelId`. Child queries are grouped: one per distinct type (null included), parents distinct.

- [ ] **Step 1: Write the failing table test.** Levels: Region 2, Center 3, Zone 8, `Division` 1. Region 20, 21; centers 30 (type 40), 31 (type 41); zones 80, 81.

| Schedule | Row (level, type, entity) | Direct IDs | Child query (type: parents) | Ignored |
| --- | --- | --- | --- | --- |
| Region | (2,-,-) | 20, 21 | | 0 |
| Region | (3,40,-) | 20, 21 | | 0 |
| Region | (2,-,21) | 21 | | 0 |
| Center | (2,-,20) | | -: 20 | 0 |
| Center | (2,40,20) | | 40: 20 | 0 |
| Center | (3,-,-) | 30, 31 | | 0 |
| Center | (3,41,-) | 31 | | 0 |
| Center | (3,40,31) | 31 | | 0 |
| Center | (2,-,-), (2,40,-), (8,-,80), (1,-,20) | | | 4 |
| Zone | (2,-,20) | | -: 20 | 0 |
| Zone | (2,40,20) | | 40: 20 | 0 |
| Zone | (3,-,30) | | -: 30 | 0 |
| Zone | (8,-,-) | 80, 81 | | 0 |
| Zone | (8,-,81) | 81 | | 0 |
| Zone | (3,40,-), (3,40,30), (8,40,-), (2,-,-) | | | 4 |

Further tests (Review Focus 4 is the ignored rows): `SameEntityTwice_CountsOnce`; `ChildQueries_AreGroupedByType` (rows (2,-,20), (2,-,21), (3,-,30) under a zone schedule give one untyped query with 20, 21, 30); `KindOf_UsesTheName_AndUnknownIsNull`.

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyCoveredEntitiesTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same and `SurveyGeoLevelsTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: work out survey assignment entities`

---

### Task 7: Owner matching and missing rows

**Files:**

- Create: `Models/SurveyAssignmentPlanModels.cs`, `DTOs/SurveyAssignmentSummaryDto.cs`, `SurveyAssignmentEntityDto.cs`, `Helpers/SurveyOwnerMatching.cs`, `SurveyAssignmentPlan.cs`
- Test: `SurveyOwnerMatchingTests`, `SurveyAssignmentPlanTests`

**Interfaces:**

- Consumes: `MisOwnerPositionDto` (Task 4); Core assignment entities (Task 3).
- Produces:
  - `record SurveyPositionHolder(int PositionId, int? PersonId)`
  - `record SurveyPlannedAssignment(int EntityId, SurveyPositionHolder Primary, IReadOnlyList<SurveyPositionHolder> Secondaries)`
  - `record SurveyAssignmentChange(SurveyPlannedAssignment Planned, int? SurveyAssignmentId, IReadOnlyList<SurveyPositionHolder> NewOwners, IReadOnlyList<DateOnly> NewDates, int ExistingDates)`
  - `SurveyOwnerMatching.Match(IReadOnlySet<int> entityIds, int primaryRoleId, IReadOnlyList<int> secondaryRoleIds, IReadOnlyList<MisOwnerPositionDto> positions)` → `IReadOnlyList<SurveyPlannedAssignment>`
  - `SurveyAssignmentPlan.Compare(IReadOnlyList<SurveyPlannedAssignment> planned, IReadOnlyList<DateOnly> dates, IReadOnlyList<SurveyAssignment> assignments, IReadOnlyList<SurveyAssignmentOwner> owners, IReadOnlyList<SurveyOccurrence> occurrences)` → `IReadOnlyList<SurveyAssignmentChange>`
  - `SurveyAssignmentPlan.Summarize(IReadOnlyList<DateOnly> dates, IReadOnlySet<int> entityIds, IReadOnlyDictionary<int, string> names, int ignoredRows, IReadOnlyList<SurveyAssignmentChange> changes)` → `SurveyAssignmentSummaryDto`
  - `SurveyAssignmentSummaryDto { IReadOnlyList<DateOnly> Dates; int CoveredEntityCount; int AssignableEntityCount; int PrimaryPositionCount; int VacantPositionCount; int NewAssignmentCount; int NewOwnerCount; int NewOccurrenceCount; int ExistingOccurrenceCount; int IgnoredCoverageRowCount; IReadOnlyList<SurveyAssignmentEntityDto> Entities }`
  - `SurveyAssignmentEntityDto { int EntityId; string? Name; int PrimaryPositionCount; int VacantPositionCount; int SecondaryOwnerCount; int NewOccurrenceCount; int ExistingOccurrenceCount }`

Behavior:

- Match: primary = positions of the primary role whose `EntityId` is covered, distinct by (entity, position, person). A secondary-role position is attached when any primary hierarchy name contains (ordinal) any of its names; distinct by (position, person). One position of both roles follows each rule.
- Compare: the existing assignment is the lowest ID with the same entity, position and person. Owners match by (assignment, position, person), dates by (assignment, end date).
- Summarize: every covered entity is listed, ordered by name (ordinal, unnamed last) then ID. `PrimaryPositionCount` counts planned assignments; vacant ones have no person; `SecondaryOwnerCount` counts the entity's distinct matched pairs.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `Match_PrimaryOnlyInCoveredEntities` | uncovered and entity-less positions dropped |
| `Match_SecondaryByContainedHierarchyName` | `/NA/East/Zone 1` takes `/NA/East`, not `/NA/West` |
| `Match_SubstringAlsoMatches_AsLegacy` | `/NA/Zone 10` takes `/NA/Zone 1` |
| `Match_BlankOrMissingNames_NeverMatch_AndVacantIsKept` (Review Focus 5) | no secondaries; null person planned |
| `Match_RepeatedPairs_CountOnce` | two matching names, one owner; repeated MIS rows, one assignment |
| `Compare_NewAssignment_AddsAllOwnersAndDates` | null ID |
| `Compare_Existing_AddsOnlyMissing` | owners, dates, `ExistingDates` |
| `Compare_DifferentPerson_IsNew` / `_Duplicates_UseLowestId` | results |
| `Compare_AfterApplyingTheChanges_FindsNothingNew` (Review Focus 1) | empty `NewOwners` and `NewDates` |
| `Summarize_CountsAndOrdersEntities` | every count, an entity without primary has zeros |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyOwnerMatchingTests`, then `SurveyAssignmentPlanTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** both. Expected: PASS.
- [ ] **Step 5: Commit** `feat: plan survey assignment rows`

---

### Task 8: Assignment service

**Files:**

- Create: `DTOs/SurveyAssignmentPeriodDto.cs`, `SurveyAssignmentRequestDto.cs`, `Services/SurveyAssignmentService.cs`, `Services/Interfaces/ISurveyAssignmentService.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs`
- Test: `SurveyAssignmentServiceTests`

**Interfaces:**

- Consumes: Tasks 3 to 7; schedule, owner and entity repositories; `SurveyReport.IsKaryakar`/`Changed`; `SurveyDivision.FindDivisionAsync`; `SurveyGeoLevels.ForSchedule`.
- Produces:
  - `SurveyAssignmentPeriodDto { string Period; IReadOnlyList<DateOnly> Dates; IReadOnlyList<DateOnly> AssignedDates }`; `SurveyAssignmentRequestDto { IReadOnlyList<string> Periods }`
  - `ISurveyAssignmentService`: `GetPeriodsAsync(int surveyId, ct)` → `Result<IReadOnlyList<SurveyAssignmentPeriodDto>>`; `PreviewAsync(int surveyId, SurveyAssignmentRequestDto request, ct)` and `AssignAsync(...)` → `Result<SurveyAssignmentSummaryDto>`

Behavior:

- Eligibility, in the order of the Global Constraints table down to `No coverage`; missing survey is `NotFound`. Used by all three methods. The schedule is the lowest ID; the primary owner is the lowest-ID primary row.
- Preview: eligibility, periods offered, division, geo levels, `ForSchedule`, entities, `Plan`, one children call per child query (`childGeoLevelId` = schedule level, types = the query's type or none), owner positions for the primary and secondary roles, existing rows over the chosen dates, `Compare`, `Summarize`. Writes nothing.
- Assign: the same up to the MIS data; nobody matched is the 409 before any transaction. Inside it: `LockAndGetAsync`, eligibility again, then compare with what MIS data was read for (department, schedule ID, geo level, dates and frequency, owner (type, role) set, coverage (level, type, entity) set): different is `SurveyReport.Changed`. Then read existing rows, `Compare`, write assignments, then owners and occurrences with the new IDs, each in chunks of 1000. Owner types are the `Primary` and `Secondary` codes.
- Assign returns the summary of what it wrote and logs one Information line with the three counts.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `Eligibility_EachMissingPiece_HasItsMessage` (theory) | one case per table line, through all three methods, no MIS call |
| `GetPeriodsAsync_MarksAssignedDates_WithoutMis` | subset per period |
| `PreviewAsync_ReturnsCounts_AndWritesNothing` | no add call, no transaction |
| `PreviewAsync_ChildQueries_AskForTheScheduleLevel` | exact arguments |
| `PreviewAsync_NobodyMatched_IsSuccessWithZeros` | success |
| `PreviewAsync_PeriodNotOffered_Fails` / `_UnknownDepartment_Fails` / `_UnusableLevel_IsConflict` | messages |
| `AssignAsync_CallsMisBeforeLocking` | order |
| `AssignAsync_WritesAssignmentsOwnersAndDates` | geo level, owner type codes, due date +5, new IDs used |
| `AssignAsync_ExistingAssignment_GetsOnlyMissingRows` | no new assignment |
| `AssignAsync_Twice_WritesNothingTheSecondTime` (Review Focus 1) | no add calls |
| `AssignAsync_ManyRows_WritesInChunks` | 1001 occurrences in two writes |
| `AssignAsync_NobodyMatched_IsConflict` | message, no transaction |
| `AssignAsync_ChangedMeanwhile_IsConflict` (theory: department, schedule, owners, coverage) | no write |
| `AssignAsync_UnpublishedMeanwhile_IsConflict` / `_DeletedMeanwhile_IsNotFound` | results |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyAssignmentServiceTests`).
- [ ] **Step 3: Implement.** Keep eligibility and the changed check in a private snapshot record so both reads share one path.
- [ ] **Step 4: Run** the same and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey assignment service`

---

### Task 9: Assignment endpoints

**Files:**

- Create: `Validators/SurveyAssignmentRequestDtoValidator.cs`, `Controllers/SurveyAssignmentController.cs`
- Modify: `src/GSS.Api/Authorization/AsmPermission.cs` (add `[Description("SURASG")] SurveyAssignment`)
- Test: `SurveyAssignmentRequestValidatorTests`, `SurveyAssignmentControllerTests`

**Interfaces:**

- Consumes: Task 8.
- Routes under `/surveys/{id}/assignment`: `GET periods` (`[ClientCache]`), `POST preview`, `POST` (both 200 with `SurveyAssignmentSummaryDto`), all `[AsmAuthorize(ModuleCode.SurveyAssignment, AccessType.Access)]`.
- Validator: 1 to 1000 periods, each matching `yyyy-MM` with month 01 to 12, distinct. Messages: `Pick at least one period.`, `At most 1000 periods.`, `Periods must be months written yyyy-MM.`, `Periods must be distinct.`

- [ ] **Step 1: Write the failing tests:** validator (empty, null, 1001, `2025-13`, `2025-1`, `Oct 2025`, repeats fail; two months pass); controller (every action: 403, 404 of another department without a service call, 200, 400, 409; neither POST is `[Idempotent]`; permission on each).
- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyAssignment`).
- [ ] **Step 3: Implement.** Use `GetByPropertyOrNotFoundAsync`.
- [ ] **Step 4: Run** the same, `ModuleCodeExtensionsTests` and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey assignment endpoints`

---

### Task 10: End to end and documentation

**Files:**

- Create: `tests/GSS.IntegrationTests/API/SurveyCloneAssignApiIntegrationTests.cs`
- Modify: `Fixtures/FakeMisService.cs`, `.docs/features/surveys-feature.md`, `.docs/README.md` if its summary changes, `CLAUDE.md` (entity list), the spec's status lines

`FakeMisService` positions: primary role 500, position 1, entity 30, person 900, name `/North/North Center`; secondary role 501, position 2, person 901, name `/North`. Center 31 has no holder.

- [ ] **Step 1: Write the end-to-end tests**
  - `KaryakarReport_IsPreviewedThenAssigned`: schedule `Monthly` 2026-01-01 to 2026-03-31, owners, coverage "all centers"; periods before publishing is 409; publish; periods lists three months; preview of two months answers covered 2, assignable 1, new occurrences 2 and leaves the tables empty; assign writes 1 assignment, 1 owner, 2 occurrences with due date end + 5; assigning again adds 0 and reports 2 existing; periods marks both dates; `{"periods":[]}` is 400.
  - `Survey_IsClonedWithItsSteps`: clone a survey with two questions in one row, a validation, a field rule, schedule, owners and coverage; 201 with an inactive survey and the new name; its questions, rules, schedule, owners and coverage match the source apart from IDs; it has no assignments; repeating the request with the same `Idempotency-Key` returns the same ID and creates no second survey; changing the clone leaves the source unchanged.
- [ ] **Step 2: Run** (`<F>` = `SurveyCloneAssignApiIntegrationTests`). Expected: PASS; a failure here is a defect in an earlier task.
- [ ] **Step 3: Update the docs:** tables written, endpoints, permissions `SURCLON` and `SURASG`, clone and assignment rules, the MIS position call, differences from the legacy controller, known limits (substring matching, no removal, legacy app takes no lock, 600-month cap, 10 MB MIS response).
- [ ] **Step 4: Run every check in `CLAUDE.md`** including integration tests. Expected: all pass, 0 warnings.
- [ ] **Step 5: Commit** `docs: cover survey clone and assignment`
