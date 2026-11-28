# Survey Wizard Phase 3 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** REST API for a Karyakar Report survey's schedule, owners and coverage, with those steps blocking publishing.

**Architecture:** Three slices over `SurveySchedule`, `SurveyOwner` and `SurveyEntity`, none an `EntityServiceBase` service. MIS data is read through the existing two-layer MIS service, always before the Unit of Work, which then locks the survey row. Geo level classification and coverage expansion are pure static helpers. One index migration.

**Tech Stack:** .NET 10, ASP.NET Core controllers, Dapper, SQL Server, DbUp, Caching.NET, FluentValidation, Mapster, xUnit, Moq, FluentAssertions.

**Spec:** [`docs/superpowers/specs/2026-11-26-survey-wizard-design.md`](../specs/2026-11-26-survey-wizard-design.md) (Phase 3 and Shared Behavior). Read it, [the surveys feature doc](../../../.docs/features/surveys-feature.md) and the root `CLAUDE.md` before starting.

## Global Constraints

- Copy the phase 2 slices: `SurveyFieldRule*` service, controller, repositories, validators and tests.
- Every endpoint returns `Response<T>`; services return `Result<T>`; no exceptions for expected outcomes.
- Controllers extend `SurveyScopedControllerBase`. GET: `[ClientCache]`, `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`. Every write: `AccessType.Update`.
- No action here is `[Idempotent]`: `POST coverage` calls MIS, and skipping existing rows makes a retry harmless.
- Every `int` route value `{x:int:min(1)}`. A survey outside `ManageableDepartmentIds`, or a coverage row of another survey, is 404.
- MIS is called before `ExecuteInTransactionAsync`, never inside it. No `Task.WhenAll`.
- Writes: lock the survey first (`LockAndGetAsync`), then 409 `The survey changed meanwhile. Try again.` if its department differs from the one MIS data was read for, then 409 `Only a Karyakar Report survey has this step.`
- A department MIS does not know: 400 `The survey's department is not known to MIS.` on writes and options; GETs answer with empty lists and null names.
- Geo level names, matched ignoring case: `Region`; `Center`, `Center/Hari Mandir`; `Zone`, `Parasabha`.
- Limits: 1000 (`BatchLimits.MaxBatchSize`) per selection list and per coverage add; at most 999 secondary owners.
- Existing data stays editable: check referenced values only on new or changed ones.
- MIS wire names: `divId`, `geoLevelId`, `geoLevel`, `entityTypeId`, `entityType`, `entityId`, `name`, `typeId`.
- Injected dependencies are required; `ConfigureAwait(false)` in Business and Infrastructure; reads use a fixed number of queries.
- Controller and DTO `///` comments are public OpenAPI text: no doc links, signatures or implementation notes.
- DTOs are `sealed record`s with `init`; repositories are `sealed`; repository SQL members use constants only.
- Keep each edited file's line endings (most are CRLF; new `.cs` files CRLF).
- Commit steps run only if the user authorized commits for this execution.

## Review Focus

1. A stored schedule at a geo level the API cannot select saves when only its dates change. (Task 3)
2. A stored owner whose role left the department is kept when sent unchanged. (Task 4)
3. Posting the same coverage selection twice adds nothing the second time. (Task 6)
4. MIS answering 404 for child entities gives empty lists, not 502. (Task 2)
5. A coverage row whose entity MIS no longer knows is listed with a null name. (Task 6)

## File Structure

| Layer | New files |
| --- | --- |
| Core | `Entities/SurveySchedule.cs`, `SurveyOwner.cs`, `SurveyEntity.cs`; `Interfaces/ISurveyScheduleRepository.cs`, `ISurveyOwnerRepository.cs`, `ISurveyEntityRepository.cs`; `Models/MisGeoLevelModel.cs`, `MisEntityTypeModel.cs`, `MisEntityModel.cs` |
| Infrastructure | `Repositories/SurveyScheduleRepository.cs`, `SurveyOwnerRepository.cs`, `SurveyEntityRepository.cs`; `DbUp/Migrations/20261126-150000-GSS-007-Survey-Report-Step-Indexes.sql` |
| Business | `DTOs/*` (Tasks 2, 3, 4, 5, 6); `Models/SurveyCoverageLevels.cs`, `SurveyCoverageKey.cs`; `Helpers/SurveyGeoLevels.cs`, `SurveyReport.cs`, `SurveyDivision.cs`, `SurveyCoverageExpansion.cs`; `Services/SurveyScheduleService.cs`, `SurveyOwnerService.cs`, `SurveyCoverageService.cs` and interfaces; one validator per request DTO |
| Api | `Controllers/SurveyScheduleController.cs`, `SurveyOwnerController.cs`, `SurveyCoverageController.cs` |

All paths are under `src/GSS.<Layer>/`. Tests mirror them under `tests/GSS.UnitTests/` and `tests/GSS.IntegrationTests/`.

Test commands (`<F>` is a class name):

```bash
dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --no-restore
```

**Baseline:** all checks in `CLAUDE.md` pass at commit `eaa98a4` (unit 1365, architecture 146, integration 195).

---

### Task 1: Report step tables, repositories and indexes

**Files:**

- Create: the Core entity and repository interface files, the three repositories, the migration
- Modify: `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs`, `tests/GSS.ArchitectureTests/RepositorySqlTests.cs` (add the three names), `MigrationScriptTests.cs` (script and SHA-256), `tests/GSS.IntegrationTests/Persistence/SchemaDesignIntegrationTests.cs` (remove `FK_SurveyEntity_Survey`, `FK_SurveyOwner_Survey`, `FK_SurveySchedule_Survey`)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyReportRepositoryIntegrationTests.cs`

**Interfaces:**

- Produces entities (each `: EntityBase`, `Id` mapped to its identity):
  - `SurveySchedule { int SurveyScheduleId; int SurveyId; int GeoLevelId; DateTime StartDate; DateTime EndDate; int SurveyFrequencyTypeId; bool AllowOnDemandSurveyCreation }` (batch columns `StartDate`, `EndDate` with sqlType `DATE`)
  - `SurveyOwner { int SurveyOwnerId; int SurveyId; int SurveyOwnerTypeId; int RoleId }`
  - `SurveyEntity { int SurveyEntityId; int SurveyId; int GeoLevelId; int? EntityTypeId; int? EntityId }`
- Produces repositories, each `: IRepository<T>` with `Task<IReadOnlyList<T>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)` (active rows by ID). `ISurveyEntityRepository` adds `Task<bool> BelongsToSurveyAsync(int surveyEntityId, int surveyId, CancellationToken cancellationToken = default)` (deleted or not).
- Migration: guarded `CREATE NONCLUSTERED INDEX [IX_<Table>_SurveyId]` on `([SurveyId])` for the three tables.

- [ ] **Step 1: Write the failing tests** (seed as `SurveyFieldRuleRepositoryIntegrationTests`)

| Test | Asserts |
| --- | --- |
| `AddAndUpdate_RoundTripEveryScheduleColumn` | dates `2026-01-31` and `2030-12-31` read back; update changes every column but `SurveyId` |
| `AddRangeAsync_RoundTripsOwnersAndNullableEntityColumns` | coverage rows with null and set type and entity |
| `GetBySurveyAsync_SkipsDeletedAndOtherSurveys_OrderedById` | all three repositories |
| `BelongsToSurveyAsync_CountsDeleted_NotOtherSurveys` | true, false, false |

Remove the three names from the schema test's list.

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyReportRepositoryIntegrationTests`, then `SchemaDesignIntegrationTests`). Expected: compile failure; then the schema test fails naming the three foreign keys.
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** both classes and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey schedule, owner and coverage repositories`

---

### Task 2: MIS geo levels, entity types, entities and role levels

**Files:**

- Create: the three Core models; `DTOs/MisGeoLevelDto.cs`, `MisEntityTypeDto.cs`, `MisEntityDto.cs`
- Modify: Core `IMisService`, Infrastructure `Services/External/MisService.cs`, `Helpers/JsonContext.cs`, `Util/Models/MisServiceEndpoints.cs`, `src/GSS.Api/appsettings.json` (`"EntityType": "Division/EntityType"`, `"EntityChildren": "Entity/Children"`), `Core/Helpers/CacheKeys.cs`, Business `IMisService` and `MisService`, `Mappings/ExternalServiceMappingConfig.cs`, `Core/Models/RoleModel.cs`, `DTOs/RoleDto.cs`
- Test: both `MisServiceTests`, `CacheKeys` tests beside the existing ones, `ServiceOptionsValidationTests` (add the two settings)

**Interfaces:**

- Produces models: `MisGeoLevelModel { int DivisionId; int GeoLevelId; string Name }` (`Name` is wire `geoLevel`); `MisEntityTypeModel { int DivisionId; int GeoLevelId; int EntityTypeId; string Name }` (`entityType`); `MisEntityModel { int DivisionId; int EntityId; int GeoLevelId; int EntityTypeId; string Name }` (`typeId`, `name`). DTOs have the same members.
- Produces `RoleModel`/`RoleDto`: `int GeoLevelId`, `string? GeoLevel`.
- Produces Core `IMisService`: `GetGeoLevelsAsync(ct)`, `GetEntityTypesAsync(ct)`, `GetEntitiesAsync(int divisionId, ct)`, `GetEntityChildrenAsync(IReadOnlyList<int> entityIds, int childGeoLevelId, IReadOnlyList<int> childTypeIds, ct)`.
- Produces Business `IMisService`: `GetGeoLevelsAsync(int divisionId, ct)` → `IReadOnlyList<MisGeoLevelDto>` by `GeoLevelId`; `GetEntityTypesAsync(int divisionId, ct)` and `GetEntitiesAsync(int divisionId, ct)` by name (ordinal); `GetEntityChildrenAsync(...)` same parameters as Core.
- Cache keys: `CacheKeys.GeoLevels` = `geo-levels`, `CacheKeys.EntityTypes` = `entity-types`, `CacheKeys.Entities(divisionId)` = `entities-division-{id}`; 24 h, fail-safe 48 h. Children are not cached.

Behavior:

- URLs: `{GeoLevel}`, `{EntityType}`, `{Entity}?divId=5`, `{EntityChildren}?entityId=1&entityId=2&childGeoLevelId=3&childTypeId=7`.
- Children: no `entityIds` returns empty without a call; IDs go 100 per request, one request after another, results distinct by `EntityId`; a 404 is an empty result; other failures throw.
- Business filters every list to the division, and children to `childGeoLevelId`.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `GetGeoLevelsAsync_MisWireJson_Maps` (and entity types, entities) | every member from raw wire JSON |
| `GetEntitiesAsync_SendsTheDivision` | request path and query |
| `GetEntityChildrenAsync_RepeatsIds_AndChunksByHundred` | 101 IDs make two requests; exact query of a small one |
| `GetEntityChildrenAsync_NoIds_MakesNoCall` | empty |
| `GetEntityChildrenAsync_NotFound_IsEmpty` (Review Focus 4) | empty |
| `GetEntityChildrenAsync_ServerError_Throws` | `ExternalServiceException` |
| `GetRoleByIdAsync_MisWireJson_Maps...` (extend) | `GeoLevelId` 2, `GeoLevel` `Region` |
| Business: `GetGeoLevelsAsync_FiltersByDivision_AndCallsMisOnce` | same for types and entities |
| Business: `GetEntitiesAsync_CachesPerDivision` | two divisions, two calls |
| Business: `GetEntityChildrenAsync_FiltersByDivisionAndLevel_Uncached` | two calls for two requests |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `MisServiceTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `MisServiceTests`, `ServiceOptionsValidationTests`, `HttpClientRegistrationTests` and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: read MIS geo levels, entity types and entities`

---

### Task 3: Schedule

**Files:**

- Create: `Models/SurveyCoverageLevels.cs`, `Helpers/SurveyGeoLevels.cs`, `SurveyReport.cs`, `SurveyDivision.cs`; `DTOs/SurveyScheduleStepDto.cs`, `SurveyScheduleDto.cs`, `SaveSurveyScheduleDto.cs`; `Validators/SaveSurveyScheduleDtoValidator.cs`; `Services/SurveyScheduleService.cs` and interface; `Controllers/SurveyScheduleController.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs`, `Services/SurveyProgressService.cs` (use `SurveyReport`)
- Test: `SurveyGeoLevelsTests`, `SurveyScheduleServiceTests`, `SaveSurveyScheduleValidatorTests`, `SurveyScheduleControllerTests`

**Interfaces:**

- Consumes: Tasks 1 and 2; `ISurveyRepository.LockAsync`/`GetByIdAsync`/`GetCodesAsync`; Business `IMisService.GetDepartmentByIdAsync`.
- Produces:
  - `enum CoverageLevel { Region, Center, Zone }`; `record SurveyCoverageLevels(CoverageLevel Kind, int ScheduleGeoLevelId, int? RegionGeoLevelId, int? CenterGeoLevelId, int? ZoneGeoLevelId)`
  - `SurveyGeoLevels.Selectable(IReadOnlyList<MisGeoLevelDto>)` → the levels with one of the five names; `SurveyGeoLevels.ForSchedule(IReadOnlyList<MisGeoLevelDto>, int geoLevelId)` → `SurveyCoverageLevels?` (null when the level is not selectable). The schedule's own ID fills its kind's slot; each other slot is the lowest ID with a matching name.
  - `SurveyReport.IsKaryakar(Survey survey, IReadOnlyList<SurveyCode> codes)`, `SurveyReport.NotReport` and `SurveyReport.Changed` (the two 409 messages)
  - `SurveyDivision.UnknownDepartment` (message); `Task<IReadOnlyList<MisGeoLevelDto>?> GetDivisionGeoLevelsAsync(this IMisService mis, int departmentId, CancellationToken ct)` (null: unknown department); `Task<int?> FindDivisionAsync(this IMisService mis, int departmentId, CancellationToken ct)`
  - `SurveyScheduleStepDto { SurveyScheduleDto? Schedule; IReadOnlyList<MisGeoLevelDto> GeoLevels }`
  - `SurveyScheduleDto { int SurveyScheduleId; int GeoLevelId; DateOnly StartDate; DateOnly EndDate; int SurveyFrequencyTypeId; bool AllowOnDemandSurveyCreation }`; `SaveSurveyScheduleDto` the same without the ID
  - `ISurveyScheduleService`: `GetAsync(int surveyId, ct)` → `Result<SurveyScheduleStepDto>`; `SaveAsync(int surveyId, SaveSurveyScheduleDto dto, ct)` → `Result<int>`
- Routes: `GET`/`PUT /surveys/{id}/schedule`.

Behavior:

- Validator: IDs above 0; both dates required; `Start date must be before end date.`
- Save order: survey (`NotFound`), division levels (`UnknownDepartment`), then in the transaction the Global Constraints checks, then:
  - frequency, when new or changed, an active `SurveyFrequencyTypeId` code: `Frequency {id} does not exist.`
  - geo level, when new or changed, selectable: `Geo level {id} cannot be used for a schedule.`
  - geo level changed while coverage rows exist: 409 `Remove the survey's coverage before changing the geo level.`
- The lowest-ID schedule is the survey's; a save deletes the others. Nothing changed and no extras writes nothing.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `Selectable_KeepsTheFiveNames_IgnoringCase` | `Division` dropped |
| `ForSchedule_FillsItsOwnSlot_AndLowestOthers` | `Center/Hari Mandir` schedule with a lower `Center` level keeps its own ID; zone schedule takes the lowest center |
| `ForSchedule_UnsupportedOrUnknown_IsNull` | both |
| `GetAsync_NoSchedule_ReturnsNullWithLevels` / `_UnknownDepartment_HasNoLevels` / `_TwoSchedules_ReturnsLowestId` / `_MissingSurvey_IsNotFound` | results |
| `SaveAsync_CallsMisBeforeLocking` | call order `mis`, `lock` |
| `SaveAsync_New_Inserts` / `_Changed_UpdatesKeptRow` / `_Unchanged_WritesNothing` / `_Extras_AreDeleted` | repository calls |
| `SaveAsync_LegacyLevel_DatesChanged_Succeeds` (Review Focus 1) | update |
| `SaveAsync_LegacyFrequency_Unchanged_Succeeds` | success |
| `SaveAsync_BadFrequency_Or_BadLevel_Fails` / `_UnknownDepartment_Fails` | exact messages, no write |
| `SaveAsync_LevelChangeWithCoverage_IsConflict` / `_WithoutCoverage_Succeeds` | results |
| `SaveAsync_NotKaryakar_IsConflict` / `_DepartmentChanged_IsConflict` / `_MissingSurvey_IsNotFound` | exact messages |
| Validator: end equal to or before start fails; missing dates fail | messages |
| Controller: 403, 404 of another department without a service call, 200, 204, 400, 409 | as `SurveyLanguageControllerTests` |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveySchedule`, then `SurveyGeoLevelsTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** those, `SurveyProgressServiceTests` and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey schedule endpoints`

---

### Task 4: Owners

**Files:**

- Create: `DTOs/SurveyOwnersDto.cs`, `SaveSurveyOwnersDto.cs`; `Validators/SaveSurveyOwnersDtoValidator.cs`; `Services/SurveyOwnerService.cs` and interface; `Controllers/SurveyOwnerController.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs`
- Test: `SurveyOwnerServiceTests`, `SaveSurveyOwnersValidatorTests`, `SurveyOwnerControllerTests`

**Interfaces:**

- Consumes: Task 1; `SurveyReport` (Task 3); Business `IMisService.GetRolesByDepartmentIdAsync(int departmentId, ct)` → `RoleDto.Id`.
- Produces:
  - `SurveyOwnersDto { int? PrimaryRoleId; IReadOnlyList<int> SecondaryRoleIds }`; `SaveSurveyOwnersDto { int PrimaryRoleId; IReadOnlyList<int> SecondaryRoleIds }`
  - `ISurveyOwnerService`: `GetAsync(int surveyId, ct)` → `Result<SurveyOwnersDto>`; `SaveAsync(int surveyId, SaveSurveyOwnersDto dto, ct)` → `Result<int>`
- Routes: `GET`/`PUT /surveys/{id}/owners`.

Behavior:

- Owner types are the `Primary` and `Secondary` codes of group `SurveyOwnerTypeId`; if either is missing: failure `Survey owner types are not configured.`
- `GetAsync`: primary is the lowest-ID primary row; secondaries distinct. No MIS call.
- Validator: primary above 0; secondaries required, 1 to 999, above 0, distinct, not containing the primary.
- Save: read roles of the survey's department before the transaction. Match requested (type, role) pairs to stored rows one to one; unmatched requested pairs need a role of the department (`Role {id} is not a role of the survey's department.`); unmatched stored rows are deleted. No difference writes nothing.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `GetAsync_NoOwners_HasNullPrimary_AndNoMisCall` | result |
| `GetAsync_ReturnsPrimaryAndDistinctSecondaries` | values |
| `SaveAsync_CallsMisBeforeLocking` | order |
| `SaveAsync_New_AddsBothTypes` | type IDs and role IDs |
| `SaveAsync_KeepsMatching_DeletesRest_AddsNew` | exact removed row IDs and new rows |
| `SaveAsync_RolePromoted_IsANewPair` | secondary to primary deletes and adds |
| `SaveAsync_StoredRoleOutsideDepartment_Unchanged_IsKept` (Review Focus 2) | success, row kept |
| `SaveAsync_NewRoleOutsideDepartment_Fails` | message, no write |
| `SaveAsync_DuplicateStoredRows_ExtraDeleted` / `_Unchanged_WritesNothing` | calls |
| `SaveAsync_OwnerTypesMissing_Fails` / `_NotKaryakar_IsConflict` / `_DepartmentChanged_IsConflict` / `_MissingSurvey_IsNotFound` | results |
| Validator: each rule, one case | messages |
| Controller: 403, 404 of another department, 200, 204, 400, 409 | as above |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyOwner`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey owner endpoints`

---

### Task 5: Coverage expansion

**Files:**

- Create: `Models/SurveyCoverageKey.cs`, `DTOs/SurveyCoverageSelectionDto.cs`, `Helpers/SurveyCoverageExpansion.cs`
- Test: `SurveyCoverageExpansionTests`

**Interfaces:**

- Consumes: `SurveyCoverageLevels` (Task 3); `MisEntityDto`, `MisEntityTypeDto` (Task 2); `RuleViolation`.
- Produces:
  - `record SurveyCoverageKey(int GeoLevelId, int? EntityTypeId, int? EntityId)`
  - `SurveyCoverageSelectionDto { IReadOnlyList<int>? RegionIds; IReadOnlyList<int>? CenterTypeIds; IReadOnlyList<int>? CenterIds; IReadOnlyList<int>? ZoneIds }`
  - `SurveyCoverageExpansion.Expand(SurveyCoverageLevels levels, SurveyCoverageSelectionDto selection, IReadOnlyList<MisEntityDto> entities, IReadOnlyList<MisEntityTypeDto> entityTypes)` → `(IReadOnlyList<SurveyCoverageKey> Rows, RuleViolation? Violation)`; helper visibility as `SurveyFieldRuleCheck`.

Behavior (checks in this order, all `Invalid`):

1. A list the level does not take: Region `The schedule's geo level does not take center types, centers or zones.`; Center `The schedule's geo level does not take zones.`
2. Picked IDs exist at their level, first missing named: `Region {id} does not exist.`, `Center type {id} does not exist.`, `Center {id} does not exist.`, `Zone {id} does not exist.` A level the division lacks makes its IDs missing.
3. Zone level, center types without regions, centers or zones: `Also pick regions, centers or zones: center types alone assign nobody on a zone schedule.`
4. More than 1000 rows: `The selection makes {count} rows; the most is 1000.`

Then the first matching line of the spec's expansion table.

- [ ] **Step 1: Write the failing table test.** Levels: Region 2, Center 3, Zone 8. Regions 20, 21; center type 40, 41; centers 30, 31; zones 80, 81.

| Schedule | Regions | Types | Centers | Zones | Rows (level, type, entity) |
| --- | --- | --- | --- | --- | --- |
| Region | - | - | - | - | (2,-,-) |
| Region | 20,21 | - | - | - | (2,-,20) (2,-,21) |
| Center | - | - | - | - | (3,-,-) |
| Center | 20 | 40 | 30,31 | - | (3,-,30) (3,-,31) |
| Center | - | 40,41 | - | - | (3,40,-) (3,41,-) |
| Center | 20,21 | 40,41 | - | - | (2,40,20) (2,41,20) (2,40,21) (2,41,21) |
| Center | 21 | - | - | - | (2,-,21) |
| Zone | - | - | - | - | (8,-,-) |
| Zone | 20 | 40 | 30 | 80,81 | (8,-,80) (8,-,81) |
| Zone | 20 | 40 | 30 | - | (3,-,30) |
| Zone | 20 | 40 | - | - | (2,40,20) |
| Zone | 20 | - | - | - | (2,-,20) |
| Zone | - | 40 | - | 80 | (8,-,80) |

Further tests: `ListNotTakenByLevel_Fails` (Region with each other list; Center with zones), `UnknownOrWrongLevelId_Fails` (a center ID sent as a region), `ZoneScheduleWithTypesOnly_Fails`, `EmptyListsEqualMissing`, `TooManyRows_Fails` (50 regions x 21 types = 1050), `DivisionWithoutCenterLevel_FailsOnCenterIds`.

- [ ] **Step 2: Run to verify it fails** (`<F>` = `SurveyCoverageExpansionTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey coverage expansion`

---

### Task 6: Coverage service

**Files:**

- Create: `DTOs/SurveyCoverageDto.cs`, `SurveyCoverageRowDto.cs`, `SurveyCoverageOptionsDto.cs`, `SurveyPickDto.cs`, `SurveyCoverageAddedDto.cs`; `Services/SurveyCoverageService.cs` and interface
- Modify: `src/GSS.Business/DependencyInjection.cs`
- Test: `SurveyCoverageServiceTests`

**Interfaces:**

- Consumes: Tasks 1, 2, 3 and 5.
- Produces:
  - `SurveyCoverageDto { int? ScheduleGeoLevelId; IReadOnlyList<SurveyCoverageRowDto> Rows }`
  - `SurveyCoverageRowDto { int SurveyEntityId; int GeoLevelId; string? GeoLevelName; int? EntityTypeId; string? EntityTypeName; int? EntityId; string? EntityName }`
  - `SurveyPickDto { int Id; string Name }`; `SurveyCoverageOptionsDto { IReadOnlyList<SurveyPickDto> Regions; ... CenterTypes; ... Centers; ... Zones }`; `SurveyCoverageAddedDto { int Added; int Skipped }`
  - `ISurveyCoverageService`: `GetAsync(int surveyId, ct)` → `Result<SurveyCoverageDto>`; `GetOptionsAsync(int surveyId, SurveyCoverageSelectionDto selection, ct)` → `Result<SurveyCoverageOptionsDto>`; `AddAsync(int surveyId, SurveyCoverageSelectionDto selection, ct)` → `Result<SurveyCoverageAddedDto>`; `DeleteAsync(int surveyId, int surveyEntityId, ct)` → `Result<int>`

Behavior:

- `GetAsync`: rows by geo level ID, entity name, row ID. No rows means no MIS call.
- No usable schedule (options and add): 409 `The survey needs a schedule with a Region, center or zone geo level.`
- Options: `Regions` always. Center level adds `CenterTypes` and `Centers`; zone level adds `Zones` too. Zone list never uses the request's `ZoneIds`.
  - `Centers`: no regions picked: center-level entities, limited to picked types. Regions picked: their children at the center level with the picked types.
  - `Zones`: centers picked: their children. Else types picked: children of the narrowed `Centers`. Else regions picked: the regions' children. Else all zone-level entities.
- Add: MIS data first; in the transaction the Global Constraints checks, usable schedule, expansion, then insert the rows whose (level, type, entity) no active row has.
- Delete: lock, not a Karyakar Report 409; an already deleted row of this survey succeeds; another survey's or unknown ID is `NotFound`. No MIS call.

- [ ] **Step 1: Write the failing tests**

| Test | Asserts |
| --- | --- |
| `GetAsync_NamesRows_AndOrdersThem` | names and order |
| `GetAsync_UnknownEntity_HasNullName` (Review Focus 5) | null, success |
| `GetAsync_NoRows_MakesNoMisCall` / `_UnknownDepartment_HasNullNames` / `_MissingSurvey_IsNotFound` | results |
| `GetOptionsAsync_RegionLevel_OnlyRegions` | other lists empty, no children call |
| `GetOptionsAsync_CenterLevel_TypesNarrowCentersWithoutChildrenCall` | filtered |
| `GetOptionsAsync_RegionsPicked_AsksForChildren` | exact arguments |
| `GetOptionsAsync_ZoneLevel_Narrowing` (centers; types; regions; nothing) | children arguments per case |
| `GetOptionsAsync_NoSchedule_OrUnsupportedLevel_IsConflict` | message |
| `AddAsync_CallsMisBeforeLocking` | order |
| `AddAsync_SkipsExistingRows` | counts and inserted rows |
| `AddAsync_SameSelectionTwice_AddsNothing` (Review Focus 3) | `Added` 0, no insert |
| `AddAsync_BadSelection_Fails_WithoutWriting` | message from expansion |
| `AddAsync_NoSchedule_IsConflict` / `_UnknownDepartment_Fails` / `_NotKaryakar_IsConflict` / `_DepartmentChanged_IsConflict` / `_MissingSurvey_IsNotFound` | results |
| `DeleteAsync_Deletes` / `_AlreadyDeleted_Succeeds` / `_OtherSurveyOrUnknown_IsNotFound` / `_NotKaryakar_IsConflict` | results |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyCoverageServiceTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey coverage service`

---

### Task 7: Coverage endpoints

**Files:**

- Create: `Validators/SurveyCoverageSelectionDtoValidator.cs`, `Controllers/SurveyCoverageController.cs`
- Test: `SurveyCoverageSelectionValidatorTests`, `SurveyCoverageControllerTests`

**Interfaces:**

- Consumes: Task 6.
- Routes: `GET /surveys/{id}/coverage`, `GET .../coverage/options` (`[FromQuery]` selection), `POST .../coverage` (200 with `SurveyCoverageAddedDto`), `DELETE .../coverage/{surveyEntityId:int:min(1)}`.
- Validator: each present list at most 1000, IDs above 0, distinct; message names the list.

- [ ] **Step 1: Write the failing tests:** validator (null and empty lists pass; 1001 items, 0 and a repeat fail per list); controller (every action: 403, 404 of another department without a service call; 200, 200, 200, 204; 400, 409; delete of an unknown row 404 naming `Coverage row`).
- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyCoverage`).
- [ ] **Step 3: Implement.** Use `GetByPropertyOrNotFoundAsync` for options and the POST.
- [ ] **Step 4: Run** the same and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey coverage endpoints`

---

### Task 8: Karyakar steps block publishing

**Files:**

- Modify: `src/GSS.Business/Services/SurveyProgressService.cs`, `SurveyPublishController.cs` and DTO comments that say the steps only warn
- Test: `SurveyProgressServiceTests`

Behavior: a report step's `BlocksPublishing` equals its `Applicable`. Issues and statuses are unchanged.

- [ ] **Step 1: Change the tests.** Replace `KaryakarReportWithoutScheduleOwnerOrCoverage_CanPublish` with `..._CannotPublish`: `CanPublish` false, the three steps `(true, true, "incomplete")`, publish is a conflict whose message holds the three issue texts, no write. Add `CompleteKaryakarReport_CanPublish` (1 schedule, 1 primary, 1 row) and assert a non-report survey's three steps are `(false, false, "optional")`. Fix `PublishAsync_Blocked_...` for the added issues.
- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyProgressServiceTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the same. Expected: PASS.
- [ ] **Step 5: Commit** `feat: block publishing on missing Karyakar Report steps`

---

### Task 9: End to end and documentation

**Files:**

- Create: `tests/GSS.IntegrationTests/Fixtures/FakeMisService.cs`, `tests/GSS.IntegrationTests/API/SurveyReportApiIntegrationTests.cs`
- Modify: `tests/GSS.IntegrationTests/Fixtures/SurveyApi.cs` (register the fake as Core `IMisService`), `.docs/features/surveys-feature.md`, `.docs/README.md` if its summary changes, `CLAUDE.md` (entity list)

`FakeMisService`: department 30 in division 5; geo levels Region 2, Center 3; region 20, center type 40, center 30; roles 500, 501.

- [ ] **Step 1: Write the end-to-end test** `KaryakarReport_GetsScheduleOwnersAndCoverage_ThenIsPublished`: publish 409 naming the three steps; add a question; schedule `PUT` 204 and `GET` returns the dates; owners `PUT`/`GET`; options list center 30; coverage `POST` answers `added` 1, again `skipped` 1; `GET` shows the center name; changing the geo level is 409; publish 204; delete the coverage row twice, both 204; unpublish. Plus a theory of malformed bodies answering 400: `{}` to schedule and owners, `{"regionIds":[0]}` to coverage.
- [ ] **Step 2: Run** (`<F>` = `SurveyReportApiIntegrationTests`). Expected: PASS; a failure here is a defect in an earlier task.
- [ ] **Step 3: Update the docs:** tables (now written), endpoints, schedule, owner and coverage rules, MIS settings, publishing, column and known limits (drop "Karyakar steps only warn"; add the `Entity?divId=` size check, and that legacy rows of a level other than the schedule's are listed as stored).
- [ ] **Step 4: Run every check in `CLAUDE.md`** including integration tests. Expected: all pass, 0 warnings.
- [ ] **Step 5: Commit** `docs: cover survey schedule, owners and coverage`
