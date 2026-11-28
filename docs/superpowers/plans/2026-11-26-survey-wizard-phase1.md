# Survey Wizard Phase 1 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** REST API for the survey list, basic info, lookups, question bank, survey questions with regex validations, and one-or-two-per-row layout.

**Architecture:** Two slices over the existing legacy tables: `Survey` (an `EntityServiceBase` service) and survey questions (a service over `SurveyTemplate`, writing inside a Unit of Work that first locks the survey row). Row grouping and layout rules are a pure static helper. One additive migration adds `SurveyTemplate.LayoutRow`.

**Tech Stack:** .NET 10, ASP.NET Core controllers, Dapper, SQL Server, DbUp, FluentValidation, Mapster, xUnit, Moq, FluentAssertions.

**Spec:** [`docs/superpowers/specs/2026-11-26-survey-wizard-design.md`](../specs/2026-11-26-survey-wizard-design.md) (Phase 1 and Shared Behavior). Read it and the root `CLAUDE.md` before starting.

## Global Constraints

- Copy the closest existing slice: `SurveySubType*` for a CRUD slice, `QuestionResponse*` for multi-row writes in a transaction.
- Every endpoint returns `Response<T>`; services return `Result<T>`; no exceptions for expected outcomes.
- Reads `[ClientCache]`; every `int` route value `{x:int:min(1)}`; create routes `[Idempotent]`.
- ASM module `ModuleCode.Surveys`, `[Description("SUR")]` (placeholder to confirm). GET: `View`. `POST /surveys`: `Create`. `DELETE /surveys/{id}`: `Delete`. Every other write: `Update`.
- A survey outside the caller's `ManageableDepartmentIds`, or a child of another survey, is 404.
- Limits: survey name 250, description 512, remarks 250, validation message 500, at most `BatchLimits.MaxBatchSize` (1000) questions on a survey.
- Existing data must stay editable: validate referenced values only when they are new or changed.
- Injected dependencies are required; `TimeProvider` only; `ConfigureAwait(false)` in Business and Infrastructure; no `Task.WhenAll`.
- Controller and DTO `///` comments are public OpenAPI text: no doc links, signatures or implementation notes.
- DTOs are `sealed record`s with `init`; repositories are `sealed`; repository SQL members use constants only.
- Keep each edited file's line endings (most are CRLF).
- Commit steps run only if the user authorized commits for this execution.

**Known baseline (before any change):** `pwsh scripts/verify-scaffold.ps1` fails with 4 violations (the four `GSS-005` seed scripts are not in its allowlist). Success means no new violation. Do not fix the baseline unasked.

## Review Focus

1. Saving basic info on an old survey whose sub-type or assignment code is now inactive, with those values unchanged, succeeds. (Task 4)
2. Legacy layout data (no `LayoutRow`, tied `QuestionOrder`, a pair split by a legacy reorder, three rows sharing a number) reads as rows of at most two. (Task 2)
3. A layout saved from a stale screen (question added, removed or repeated) is 409 and writes nothing. (Tasks 2 and 9)
4. A question settings `PUT` that omits `isMandatory` or `validations` is 400, never a silent reset. (Task 8)
5. A `null` row or `null` ID list in a layout body is 400, never 500. (Task 9)

## File Structure

| Layer | New files |
| --- | --- |
| Core | `Entities/Survey.cs`, `SurveyTemplate.cs`, `SurveyTemplateRegularExpression.cs`; `Models/SurveyCode.cs`, `SurveySubTypeOwner.cs`, `SurveyQuestionInfo.cs`, `QuestionOption.cs`; `Interfaces/ISurveyRepository.cs`, `ISurveyTemplateRepository.cs`, `ISurveyTemplateRegularExpressionRepository.cs` |
| Business | `DTOs/*` (Tasks 2, 4, 7, 8), `Helpers/SurveyLayout.cs`, `Mappings/SurveyMappingConfig.cs`, `Services/SurveyService.cs`, `SurveyQuestionService.cs` and their interfaces, `Validators/*` |
| Infrastructure | `Repositories/SurveyRepository.cs`, `SurveyTemplateRepository.cs`, `SurveyTemplateRegularExpressionRepository.cs`; one migration |
| Api | `Controllers/SurveyController.cs`, `SurveyQuestionController.cs` |

All paths are under `src/GSS.<Layer>/`. Tests mirror them under `tests/GSS.UnitTests/` and `tests/GSS.IntegrationTests/Persistence/`.

Test commands used below (`<F>` is a class name):

```bash
dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --no-restore
```

---

### Task 1: Baseline and `LayoutRow` migration

**Files:**
- Create: `src/GSS.Infrastructure/DbUp/Migrations/20261126-120000-GSS-006-SurveyTemplate-LayoutRow.sql`
- Modify: `tests/GSS.ArchitectureTests/MigrationScriptTests.cs` (`KnownScripts`, append), `scripts/verify-scaffold.ps1` (`$allowedSqlArtifacts`)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyLayoutMigrationIntegrationTests.cs`

**Interfaces:**
- Produces: column `dbo.SurveyTemplate.LayoutRow int NULL`.

- [ ] **Step 1: Record the baseline**

```bash
docker compose up -d sqlserver
dotnet build GSS.slnx --no-restore
dotnet test GSS.slnx --no-build
pwsh scripts/verify-scaffold.ps1
```

Write down every failing test by name. `SchemaDesignIntegrationTests` is expected to be at risk (legacy `datetime` columns, unindexed foreign keys). Report baseline failures to the user; do not fix them in this plan.

- [ ] **Step 2: Write the failing test**

Same class attributes and `factory` use as `SchemaDesignIntegrationTests`.

```csharp
[Fact]
public async Task SurveyTemplate_HasANullableIntLayoutRow()
{
    _ = factory.Server;
    await using SqlConnection connection = new(TestDatabaseSettings.ConnectionString());

    var column = await connection.QuerySingleOrDefaultAsync<(string Type, bool IsNullable)>(
        """
        SELECT TYPE_NAME(system_type_id), is_nullable FROM sys.columns
        WHERE object_id = OBJECT_ID(N'[dbo].[SurveyTemplate]') AND name = N'LayoutRow'
        """);

    column.Should().Be(("int", true));
}
```

- [ ] **Step 3: Run it** (`<F>` = `SurveyLayoutMigrationIntegrationTests`). Expected: FAIL.

- [ ] **Step 4: Add the migration**, then add its path to `$allowedSqlArtifacts`

```sql
/* GSS-006: questions sharing a LayoutRow are shown side by side. NULL = a row of its own (all existing data). */
IF COL_LENGTH(N'[dbo].[SurveyTemplate]', N'LayoutRow') IS NULL
BEGIN
    ALTER TABLE [dbo].[SurveyTemplate] ADD [LayoutRow] int NULL;
END;
```

- [ ] **Step 5: Add to `KnownScripts`** with any hash, run the architecture tests, then replace it with the `actual` hash the failure prints.

- [ ] **Step 6: Run** the integration test and architecture tests. Expected: PASS (apart from baseline failures).

- [ ] **Step 7: Commit** `feat: add SurveyTemplate.LayoutRow column`

---

### Task 2: Row grouping and layout rules

**Files:**
- Create: `src/GSS.Core/Entities/SurveyTemplate.cs`, `src/GSS.Business/DTOs/SurveyLayoutDto.cs`, `SurveyLayoutRowDto.cs`, `src/GSS.Business/Helpers/SurveyLayout.cs`
- Test: `tests/GSS.UnitTests/Business/Helpers/SurveyLayoutTests.cs`

**Interfaces:**
- Produces:
  - `SurveyTemplate : EntityBase` with `int SurveyTemplateId` (is `Id`), `int SurveyId`, `int QuestionId`, `bool IsMandatory`, `bool IsConditional`, `int QuestionOrder`, `string? Remarks`, `int? SectionId`, `int? LayoutRow`
  - `SurveyLayoutDto { IReadOnlyList<SurveyLayoutRowDto> Rows }`; `SurveyLayoutRowDto { int? SectionId; IReadOnlyList<int> SurveyTemplateIds }` (lists default to `[]`)
  - `static class SurveyLayout`:
    - `IReadOnlyList<IReadOnlyList<SurveyTemplate>> ToRows(IReadOnlyList<SurveyTemplate> templates)`
    - `RuleViolation? Check(SurveyLayoutDto layout, IReadOnlyList<SurveyTemplate> current, IReadOnlySet<int> departmentSectionIds)`
    - `IReadOnlyList<SurveyTemplate> Apply(SurveyLayoutDto layout, IReadOnlyList<SurveyTemplate> current)` (mutates, returns only the changed templates)

- [ ] **Step 1: Write the failing tests**

```csharp
private static SurveyTemplate T(int id, int order, int? row = null, int? section = 1) =>
    new() { SurveyTemplateId = id, QuestionOrder = order, LayoutRow = row, SectionId = section };

private static int[][] Ids(IReadOnlyList<IReadOnlyList<SurveyTemplate>> rows) =>
    [.. rows.Select(r => r.Select(t => t.SurveyTemplateId).ToArray())];

private static SurveyLayoutDto Layout(params (int? Section, int[] Ids)[] rows) =>
    new() { Rows = [.. rows.Select(r => new SurveyLayoutRowDto { SectionId = r.Section, SurveyTemplateIds = r.Ids })] };

[Fact] public void ToRows_NoLayoutRow_IsOnePerRow_InOrderThenId() =>
    Ids(SurveyLayout.ToRows([T(3, 2), T(2, 1), T(1, 2)])).Should().BeEquivalentTo(new int[][] { [2], [1], [3] }, o => o.WithStrictOrdering());

[Fact] public void ToRows_ConsecutiveSameRowAndSection_SharesARow() =>
    Ids(SurveyLayout.ToRows([T(1, 1, 1), T(2, 2, 1), T(3, 3)])).Should().BeEquivalentTo(new int[][] { [1, 2], [3] }, o => o.WithStrictOrdering());

[Fact] public void ToRows_PairSplitByAReorder_IsTwoRows() =>
    Ids(SurveyLayout.ToRows([T(1, 1, 1), T(3, 2), T(2, 3, 1)])).Should().HaveCount(3);

[Fact] public void ToRows_SameRowOtherSection_IsTwoRows() =>
    Ids(SurveyLayout.ToRows([T(1, 1, 1, section: 1), T(2, 2, 1, section: 2)])).Should().HaveCount(2);

[Fact] public void ToRows_ThreeSharingARow_NeverExceedsTwo() =>
    Ids(SurveyLayout.ToRows([T(1, 1, 1), T(2, 2, 1), T(3, 3, 1)])).Should().BeEquivalentTo(new int[][] { [1, 2], [3] }, o => o.WithStrictOrdering());

[Theory]
[InlineData(new[] { 1 })]        // one missing (added meanwhile)
[InlineData(new[] { 1, 2, 9 })]  // one unknown (removed meanwhile)
[InlineData(new[] { 1, 1, 2 })]  // repeated
public void Check_IdsNotExactlyTheSurveys_IsAConflict(int[] ids) =>
    SurveyLayout.Check(Layout([.. ids.Select(i => ((int?)1, new[] { i }))]), [T(1, 1), T(2, 2)], new HashSet<int> { 1 })!
        .IsConflict.Should().BeTrue();

[Theory]
[InlineData(1)]
[InlineData(null)]
public void Check_SectionRowsNotContiguous_IsInvalid(int? section)
{
    var violation = SurveyLayout.Check(Layout((section, [1]), (2, [2]), (section, [3])),
        [T(1, 1), T(2, 2), T(3, 3)], new HashSet<int> { 1, 2 });

    violation!.IsConflict.Should().BeFalse();
}

[Fact] public void Check_SectionOutsideTheDepartment_IsInvalid_UnlessTheQuestionsAlreadyHaveIt()
{
    SurveyLayout.Check(Layout((9, [1])), [T(1, 1, section: 1)], new HashSet<int> { 1 }).Should().NotBeNull();
    SurveyLayout.Check(Layout((9, [1])), [T(1, 1, section: 9)], new HashSet<int> { 1 }).Should().BeNull();
}

[Fact] public void Apply_NumbersOrderAcrossTheSurvey_AndMarksOnlyPairs()
{
    SurveyTemplate[] current = [T(1, 1), T(2, 2), T(3, 3)];

    SurveyLayout.Apply(Layout((1, [3]), (2, [2, 1])), current);

    current.Select(t => (t.SurveyTemplateId, t.QuestionOrder, t.LayoutRow, t.SectionId))
        .Should().Equal(new (int, int, int?, int?)[] { (1, 3, 2, 2), (2, 2, 2, 2), (3, 1, null, 1) });
}

[Fact] public void Apply_ReturnsOnlyChangedTemplates() =>
    SurveyLayout.Apply(Layout((1, [1]), (1, [2])), [T(1, 1), T(2, 2)]).Should().BeEmpty();
```

- [ ] **Step 2: Run** (`SurveyLayoutTests`). Expected: build failure, types missing.

- [ ] **Step 3: Implement the types and `SurveyLayout`**

`ToRows` sorts by `(QuestionOrder, SurveyTemplateId)`; a template joins the previous row only if that row has one item, both `LayoutRow` values are equal and non-null, and the sections match. `Check` tests the ID set first (conflict, "The survey's questions changed. Reload and try again."), then contiguity (use `HashSet<int?>`), then sections. `Apply` assigns `QuestionOrder` 1..n and, for two-ID rows, `LayoutRow` = 1-based row number, else null. `Check` runs only on a validator-approved body (rows of 1 or 2).

- [ ] **Step 4: Run.** Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey layout row rules`

---

### Task 3: `Survey` entity and repository

**Files:**
- Create: `src/GSS.Core/Entities/Survey.cs`, `Models/SurveyCode.cs`, `Models/SurveySubTypeOwner.cs`, `Interfaces/ISurveyRepository.cs`, `src/GSS.Infrastructure/Repositories/SurveyRepository.cs`
- Modify: `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs` (register scoped), `tests/GSS.ArchitectureTests/RepositorySqlTests.cs` (add name to the inspected list)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyRepositoryIntegrationTests.cs`

**Interfaces:**
- Produces:
  - `Survey : EntityBase`: `int SurveyId` (is `Id`), `string Name`, `string Description`, `int SurveySubTypeId`, `int DepartmentId`, `int SurveyAssignmentTypeId`, `int SurveyAnonymousTypeId`, `bool IsActive`, `bool EnableMultiLanguage`, `int? PrimaryLanguageId`, `string? LanguageMetadata`, `bool AllowDeletedQuestionResponseInDataDump`; read-only join values `int? SurveyTypeId`, `string? SurveySubTypeName`, `string? AssignmentTypeName`
  - `SurveyCode { string GroupName; int CodeId; string Name; int DisplayOrder }`, `SurveySubTypeOwner { int SurveySubTypeId; int DepartmentId }`
  - `ISurveyRepository : IRepository<Survey>`:
    - `Task<IReadOnlyList<Survey>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken ct = default)` — active, join values filled, by `Name`, `SurveyId`
    - `Task<Survey?> GetDetailAsync(int surveyId, CancellationToken ct = default)` — active, join values filled
    - `Task<bool> IsInDepartmentsAsync(int surveyId, IReadOnlyList<int> departmentIds, CancellationToken ct = default)` — deleted surveys count
    - `Task<bool> LockAsync(int surveyId, CancellationToken ct = default)` — update-locks an active survey row; false if none
    - `Task<IReadOnlyList<SurveyCode>> GetCodesAsync(CancellationToken ct = default)` — active codes of the eight groups, by group, `DisplayOrder`, `CodeId`
    - `Task<IReadOnlyList<SurveySubTypeOwner>> FindActiveSubTypeOwnersAsync(IReadOnlyList<int> surveySubTypeIds, CancellationToken ct = default)` — sub-type and its survey type both active
    - `Task<IReadOnlyList<int>> FindIdsWithActiveQuestionsAsync(IReadOnlyList<int> surveyIds, CancellationToken ct = default)`

- [ ] **Step 1: Write the failing integration tests**, arranged like `SurveySubTypeRepositoryIntegrationTests` (reset, insert survey type, sub-type, codes with SQL):
  - `AddAndUpdate_RoundTripEveryColumn` — including a Gujarati name and `LanguageMetadata`; update keeps unchanged language columns.
  - `GetByDepartmentsAsync_ReturnsActiveSurveysByName_WithJoinedNames` — two departments, one deleted survey; `[]` departments gives empty.
  - `GetDetailAsync_FillsSurveyTypeId_AndIsNullWhenDeleted`.
  - `IsInDepartmentsAsync_CountsDeletedSurveys`.
  - `GetCodesAsync_SkipsDeletedCodes_AndOtherGroups`.
  - `FindActiveSubTypeOwnersAsync_NeedsActiveSubTypeAndType`.
  - `FindIdsWithActiveQuestionsAsync_IgnoresDeletedTemplates`.
  - `LockAsync_SecondTransactionWaits` — open transaction A with `fixture.CreateTransactionManager()`, lock; a second manager's `LockAsync` task is not completed after 500 ms; commit A; the task returns true. Also false for a deleted survey.

- [ ] **Step 2: Run** (`SurveyRepositoryIntegrationTests`). Expected: build failure.

- [ ] **Step 3: Implement.** `Select` lists real columns only; batch column types `NVARCHAR(250)`, `NVARCHAR(512)`, `NVARCHAR(MAX)`. Join reads use their own `const` select. Group names are SQL literals (the `varchar` column is then not converted): `SurveyAssignmentTypeId`, `SurveyAnonymousTypeId`, `PrimaryLanguageId`, `SurveyFrequencyTypeId`, `SurveyOwnerTypeId`, `ActionId`, `LogicalOperatorId`, `ComparisonOperatorId`. Lock query, read with the base helper so it runs on the transaction connection:

```sql
SELECT [SurveyId] FROM [dbo].[Survey] WITH (UPDLOCK, ROWLOCK) WHERE [SurveyId] = @SurveyId AND [IsDeleted] = 0
```

- [ ] **Step 4: Run** the integration and architecture tests. Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey repository`

---

### Task 4: Survey service (basic info and lookups)

**Files:**
- Create: `src/GSS.Business/DTOs/SurveyDto.cs`, `CreateSurveyDto.cs`, `UpdateSurveyDto.cs`, `SurveyCodeDto.cs`, `SurveyLookupsDto.cs`; `Mappings/SurveyMappingConfig.cs`; `Services/Interfaces/ISurveyService.cs`; `Services/SurveyService.cs`; `Validators/CreateSurveyDtoValidator.cs`, `UpdateSurveyDtoValidator.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs`
- Test: `tests/GSS.UnitTests/Business/Services/SurveyServiceTests.cs`

**Interfaces:**
- Consumes: `ISurveyRepository` (Task 3).
- Produces:
  - `SurveyDto`: `SurveyId`, `Name`, `Description`, `DepartmentId`, `SurveySubTypeId`, `int? SurveyTypeId`, `string? SurveySubTypeName`, `SurveyAssignmentTypeId`, `string? AssignmentTypeName`, `SurveyAnonymousTypeId`, `IsActive`, `AllowDeletedQuestionResponseInDataDump`, `DateTime LastUpdated`
  - `CreateSurveyDto`: `Name`, `Description`, `DepartmentId`, `SurveySubTypeId`, `SurveyAssignmentTypeId`, `SurveyAnonymousTypeId`, `AllowDeletedQuestionResponseInDataDump`; `UpdateSurveyDto`: the same, all nullable
  - `SurveyCodeDto { CodeId, Name, DisplayOrder }`; `SurveyLookupsDto` with `IReadOnlyList<SurveyCodeDto>` `AssignmentTypes`, `AnonymousTypes`, `Languages`, `FrequencyTypes`, `OwnerTypes`, `Actions`, `LogicalOperators`, `ComparisonOperators`
  - `ISurveyService : IEntityService<SurveyDto, CreateSurveyDto, UpdateSurveyDto>` plus `GetByDepartmentsAsync(IReadOnlyList<int>, CancellationToken) : Task<IReadOnlyList<SurveyDto>>`, `GetDetailAsync(int, CancellationToken) : Task<Result<SurveyDto>>`, `IsInDepartmentsAsync(int, IReadOnlyList<int>, CancellationToken) : Task<bool>`, `GetLookupsAsync(CancellationToken) : Task<SurveyLookupsDto>`

- [ ] **Step 1: Write the failing tests** (mock setup as in `SurveySubTypeServiceTests`: sub-type 3 owned by department 30; codes `1` assignment, `62` anonymity)
  - `CreateAsync_Valid_IsInactive_WithMultiLanguageOff` — stored entity `!IsActive && !EnableMultiLanguage && PrimaryLanguageId == null`.
  - `CreateAsync_SubTypeOfAnotherDepartment_FailsWithoutWriting` (and unknown sub-type).
  - `CreateAsync_UnknownAssignmentCode_Fails`, `CreateAsync_UnknownAnonymousCode_Fails`, `CreateAsync_CodeOfAnotherGroup_Fails`.
  - `CreateAsync_DuplicateName_IsAllowed`.
  - `UpdateAsync_UnchangedInactiveValues_Succeeds` — current survey has sub-type 99 and assignment code 3 that no mock returns; the update repeats both and changes `Name`; success and one write.
  - `UpdateAsync_NewSubTypeOfAnotherDepartment_Fails`.
  - `UpdateAsync_DepartmentChangeWithQuestions_IsAConflict`; without questions, with a matching sub-type, succeeds.
  - `UpdateAsync_DepartmentChange_RechecksTheCurrentSubType` — fails when the sub-type belongs to the old department.
  - `UpdateAsync_KeepsLanguageColumns`.
  - `GetDetailAsync_Missing_IsNotFound`.
  - `GetLookupsAsync_PutsEachGroupInItsList`.
  - Validator tests: blank and 251-character name, blank and 513-character description, zero IDs; update with all null passes, blank name fails.

- [ ] **Step 2: Run** (`Survey`). Expected: build failure.

- [ ] **Step 3: Implement.** `SurveyService(ISurveyRepository surveyRepository, ILogger<SurveyService> logger)`, `EntityName => "Survey"`; `OnCreating` forces the inactive defaults; the two validate hooks check codes and sub-type owners with one query each, only for new or changed values. Mapping ignores on create and update: `SurveyId`, `IsActive`, `EnableMultiLanguage`, `PrimaryLanguageId`, `LanguageMetadata`, `SurveyTypeId`, `SurveySubTypeName`, `AssignmentTypeName`.

- [ ] **Step 4: Run** unit and architecture tests. Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey service`

---

### Task 5: Survey controller

**Files:**
- Create: `src/GSS.Api/Controllers/SurveyController.cs`
- Modify: `src/GSS.Api/Authorization/AsmPermission.cs`
- Test: `tests/GSS.UnitTests/API/Controllers/SurveyControllerTests.cs`

**Interfaces:**
- Consumes: `ISurveyService` (Task 4), `IDepartmentAccessScopeProvider`.
- Produces: `SurveyController(ISurveyService surveyService, IDepartmentAccessScopeProvider scopeProvider)`, route `api/v{version:apiVersion}/surveys`, actions `GetAll`, `GetLookups` (`lookups`), `GetById`, `Create`, `Update`, `Delete`; `ModuleCode.Surveys`.

- [ ] **Step 1: Write the failing tests** (pattern: `QuestionResponseControllerTests`)
  - `GetAll_ScopesToTheCallersDepartments`
  - `GetById_OtherDepartment_Is404`
  - `Create_DepartmentNotTheCallers_Is404WithoutCreating`
  - `Create_Valid_Is201PointingAtGetById`
  - `Update_ToADepartmentNotTheCallers_Is404WithoutUpdating`
  - `Delete_InScope_Is204`
  - `Actions_WithoutAScope_Are403`

- [ ] **Step 2: Run** (`SurveyControllerTests`). Expected: build failure.

- [ ] **Step 3: Implement** like `SurveySubTypeController`, with the same `[ProducesResponseType]` and XML comment style. `GetById` uses `GetDetailAsync`. `Create` is `[Idempotent]`.

- [ ] **Step 4: Run** unit, architecture, and `OpenApiIntegrationTests`. Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey endpoints`

---

### Task 6: Survey question repositories

**Files:**
- Create: `src/GSS.Core/Entities/SurveyTemplateRegularExpression.cs`; `Models/SurveyQuestionInfo.cs`, `QuestionOption.cs`; `Interfaces/ISurveyTemplateRepository.cs`, `ISurveyTemplateRegularExpressionRepository.cs`; `src/GSS.Infrastructure/Repositories/SurveyTemplateRepository.cs`, `SurveyTemplateRegularExpressionRepository.cs`
- Modify: `DataAccessExtensions.cs`, `RepositorySqlTests.cs`
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyTemplateRepositoryIntegrationTests.cs`

**Interfaces:**
- Consumes: `SurveyTemplate` (Task 2), column from Task 1.
- Produces:
  - `SurveyTemplateRegularExpression : EntityBase`: `SurveyTemplateRegularExpressionId` (is `Id`), `SurveyTemplateId`, `RegularExpressionId`, `string ValidationMessage`
  - `SurveyQuestionInfo { int QuestionId; string Name; int QuestionTypeId; string QuestionTypeName; int DepartmentId; bool IsDeleted }`, `QuestionOption { int QuestionId; int ResponseId; string Name; int DisplayOrder }`
  - `ISurveyTemplateRepository : IRepository<SurveyTemplate>`:
    - `GetBySurveyAsync(int surveyId, ct) : IReadOnlyList<SurveyTemplate>` — active, by `QuestionOrder`, `SurveyTemplateId`
    - `BelongsToSurveyAsync(int surveyTemplateId, int surveyId, ct) : bool` — deleted rows count
    - `GetAvailableQuestionsAsync(int surveyId, int departmentId, ct) : IReadOnlyList<SurveyQuestionInfo>` — active department questions with no active template on the survey, by `Name`, `QuestionId`
    - `GetQuestionInfosAsync(IReadOnlyList<int> questionIds, ct) : IReadOnlyList<SurveyQuestionInfo>` — deleted questions included
    - `GetQuestionOptionsAsync(IReadOnlyList<int> questionIds, ct) : IReadOnlyList<QuestionOption>` — active links to active responses, by question, `DisplayOrder`
    - `FindRuleNamesUsingQuestionAsync(int surveyId, int questionId, ct) : IReadOnlyList<string>` — active rules of the survey with an active condition or action on the question
  - `ISurveyTemplateRegularExpressionRepository : IRepository<SurveyTemplateRegularExpression>`: `GetByTemplatesAsync(IReadOnlyList<int> surveyTemplateIds, ct)` — active, by template, ID

All methods return `Task<...>` and take `CancellationToken ct = default`. Empty ID lists return `[]` without a query.

- [ ] **Step 1: Write the failing integration tests**
  - `AddRangeAndUpdateRange_RoundTripNullableSectionAndLayoutRow` — set values, then null them.
  - `GetBySurveyAsync_OrdersAndSkipsDeletedAndOtherSurveys`
  - `BelongsToSurveyAsync_CountsDeleted_NotOtherSurveys`
  - `GetAvailableQuestionsAsync_ExcludesUsedDeletedAndOtherDepartments_AndOffersRemovedOnesAgain`
  - `GetQuestionOptionsAsync_SkipsDeletedLinksAndResponses`, with 12 question IDs (the `STRING_SPLIT` path)
  - `FindRuleNamesUsingQuestionAsync_ConditionOrAction_IgnoresDeletedRows`
  - `RegularExpressionLinks_StoreUnicodeMessages`

- [ ] **Step 2: Run** (`SurveyTemplateRepositoryIntegrationTests`). Expected: build failure.

- [ ] **Step 3: Implement.** Batch column types: `Remarks` `VARCHAR(250)`, `ValidationMessage` `NVARCHAR(500)`. Question type name comes from `dbo.Code` joined on `QuestionTypeId`.

- [ ] **Step 4: Run** integration and architecture tests. Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey template repositories`

---

### Task 7: Question bank and survey question list

**Files:**
- Create: `src/GSS.Business/DTOs/SurveyQuestionDto.cs`, `SurveyResponseOptionDto.cs`, `SurveyQuestionValidationDto.cs`, `AvailableQuestionDto.cs`; `Services/Interfaces/ISurveyQuestionService.cs`; `Services/SurveyQuestionService.cs`
- Modify: `src/GSS.Business/DependencyInjection.cs`
- Test: `tests/GSS.UnitTests/Business/Services/SurveyQuestionServiceTests.cs`

**Interfaces:**
- Consumes: Tasks 2, 3, 6.
- Produces:
  - `SurveyResponseOptionDto { ResponseId, Name, DisplayOrder }`
  - `SurveyQuestionValidationDto { SurveyTemplateRegularExpressionId, RegularExpressionId, Name, ValidationMessage }`
  - `SurveyQuestionDto { SurveyTemplateId, QuestionId, Name, QuestionTypeId, QuestionTypeName, IsMandatory, int? SectionId, string? Remarks, Row, Responses, Validations }`
  - `AvailableQuestionDto { QuestionId, Name, QuestionTypeId, QuestionTypeName, Responses }`
  - `ISurveyQuestionService`: `GetAvailableAsync(int surveyId, ct) : Task<Result<IReadOnlyList<AvailableQuestionDto>>>`, `GetAsync(int surveyId, ct) : Task<Result<IReadOnlyList<SurveyQuestionDto>>>`
  - `SurveyQuestionService(ISurveyRepository, ISurveyTemplateRepository, ISurveyTemplateRegularExpressionRepository, ISectionRepository, IRegularExpressionRepository, IUnitOfWork, ILogger<SurveyQuestionService>)`

These DTOs are built in code, so they need no Mapster map.

- [ ] **Step 1: Write the failing tests**
  - `GetAvailableAsync_MissingSurvey_IsNotFound`
  - `GetAvailableAsync_UsesTheSurveysDepartment_AndAttachesResponsesInOrder`
  - `GetAsync_ReturnsLayoutOrder_WithOneBasedRows` — a pair then a single gives rows `1, 1, 2`
  - `GetAsync_AttachesResponsesAndValidations`; a validation whose expression is deleted has an empty `Name`
  - `GetAsync_NoQuestions_IsEmpty`
  - `GetAsync_QueriesEachRepositoryOnce` — `Times.Once` with three templates

- [ ] **Step 2: Run** (`SurveyQuestionServiceTests`). Expected: build failure.

- [ ] **Step 3: Implement** both reads with `SurveyLayout.ToRows` for order and row numbers; one private builder turns templates into DTOs (Task 8 reuses it).

- [ ] **Step 4: Run.** Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey question bank and list`

---

### Task 8: Add, update and delete survey questions

**Files:**
- Create: `src/GSS.Business/DTOs/AddSurveyQuestionsDto.cs`, `UpdateSurveyQuestionDto.cs`, `SurveyQuestionValidationInputDto.cs`; `Validators/AddSurveyQuestionsDtoValidator.cs`, `UpdateSurveyQuestionDtoValidator.cs`
- Modify: `ISurveyQuestionService.cs`, `SurveyQuestionService.cs`
- Test: `SurveyQuestionServiceTests.cs`, `tests/GSS.UnitTests/Business/Validators/SurveyQuestionValidatorTests.cs`

**Interfaces:**
- Produces:
  - `AddSurveyQuestionsDto { IReadOnlyList<int> QuestionIds; int? SectionId }`
  - `SurveyQuestionValidationInputDto { int RegularExpressionId; string ValidationMessage }`
  - `UpdateSurveyQuestionDto { bool? IsMandatory; string? Remarks; IReadOnlyList<SurveyQuestionValidationInputDto>? Validations }`
  - `AddAsync(int surveyId, AddSurveyQuestionsDto dto, ct) : Task<Result<IReadOnlyList<SurveyQuestionDto>>>`
  - `UpdateAsync(int surveyId, int surveyTemplateId, UpdateSurveyQuestionDto dto, ct) : Task<Result<int>>`
  - `DeleteAsync(int surveyId, int surveyTemplateId, ct) : Task<Result<int>>`

Each runs inside `unitOfWork.ExecuteInTransactionAsync`, calling `ISurveyRepository.LockAsync` first (false: `NotFound`).

- [ ] **Step 1: Write the failing tests** (mock `IUnitOfWork` as in `QuestionResponseServiceTests`)
  - Add: `AddAsync_AppendsInRequestOrder_Optional_NotConditional_NoLayoutRow`; `AddAsync_UnknownDeletedOrOtherDepartmentQuestion_Fails`; `AddAsync_QuestionAlreadyOnTheSurvey_IsAConflict`; `AddAsync_SectionNotOfTheDepartment_Fails`; `AddAsync_Beyond1000Questions_Fails` (999 current, 2 added); `AddAsync_ReturnsOnlyTheAddedQuestions_WithTheirRows`; `AddAsync_LocksBeforeReading` (`MockSequence`)
  - Update: `UpdateAsync_TemplateOfAnotherSurvey_IsNotFound`; `UpdateAsync_AddsChangesAndRemovesValidations`; `UpdateAsync_NewInactiveExpression_Fails`; `UpdateAsync_KeepsAnExistingLinkToADeletedExpression`; `UpdateAsync_DuplicateExistingLinks_KeepsOne`; `UpdateAsync_DoesNotTouchSectionOrderOrRow`
  - Delete: `DeleteAsync_RemovesValidationsThenTemplate`; `DeleteAsync_UsedByRules_IsAConflictNamingThem`; `DeleteAsync_AlreadyDeleted_Succeeds`; `DeleteAsync_OtherSurvey_IsNotFound`
  - Validators: empty, duplicate, non-positive or over-1000 `QuestionIds` fail; omitted `IsMandatory` fails; omitted `Validations` fails; empty `Validations` passes; `null` validation item, duplicate expression, blank or 501-character message, 251-character remarks fail

- [ ] **Step 2: Run** (`SurveyQuestion`). Expected: build failure.

- [ ] **Step 3: Implement.** New orders start at the current maximum `QuestionOrder` + 1. Use range writes for several rows. Validators reject `null` items before reading their properties.

- [ ] **Step 4: Run** unit and architecture tests. Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey question writes`

---

### Task 9: Save layout

**Files:**
- Create: `src/GSS.Business/Validators/SurveyLayoutDtoValidator.cs`
- Modify: `ISurveyQuestionService.cs`, `SurveyQuestionService.cs`
- Test: `SurveyQuestionServiceTests.cs`, `SurveyQuestionValidatorTests.cs`

**Interfaces:**
- Consumes: `SurveyLayout.Check`, `SurveyLayout.Apply` (Task 2).
- Produces: `SaveLayoutAsync(int surveyId, SurveyLayoutDto layout, ct) : Task<Result<int>>` (value: the survey ID).

- [ ] **Step 1: Write the failing tests**
  - `SaveLayoutAsync_MissingSurvey_IsNotFound`
  - `SaveLayoutAsync_StaleIds_IsAConflictAndWritesNothing`
  - `SaveLayoutAsync_Valid_UpdatesOnlyChangedRowsInOneCall`
  - `SaveLayoutAsync_Unchanged_WritesNothing`
  - `SaveLayoutAsync_ConcurrentlyDeletedRow_IsAConflict` (`UpdateRangeAsync` returns false)
  - Validator: `null` `Rows`, `null` row, `null` ID list, empty row, three IDs, non-positive ID or section fail; empty `Rows` passes

- [ ] **Step 2: Run** (`SurveyQuestion`). Expected: build failure.

- [ ] **Step 3: Implement** in a transaction: lock, load survey, templates and department sections, `Check`, `Apply`, `UpdateRangeAsync`.

- [ ] **Step 4: Run.** Expected: PASS.

- [ ] **Step 5: Commit** `feat: add survey layout save`

---

### Task 10: Survey question controller

**Files:**
- Create: `src/GSS.Api/Controllers/SurveyQuestionController.cs`
- Test: `tests/GSS.UnitTests/API/Controllers/SurveyQuestionControllerTests.cs`, `tests/GSS.IntegrationTests/API/SurveyQuestionApiIntegrationTests.cs`

**Interfaces:**
- Consumes: `ISurveyService.IsInDepartmentsAsync`, `ISurveyQuestionService` (Tasks 7 to 9).
- Produces: `SurveyQuestionController(ISurveyService, ISurveyQuestionService, IDepartmentAccessScopeProvider)`, route `api/v{version:apiVersion}/surveys/{id:int:min(1)}`:
  `GET available-questions`, `GET questions`, `POST questions` (`[Idempotent]`, 201 via `CreateBatchOrErrorAsync`), `PUT questions/{surveyTemplateId:int:min(1)}`, `DELETE questions/{surveyTemplateId:int:min(1)}`, `PUT layout`. Writes answer 204.

- [ ] **Step 1: Write the failing unit tests**
  - `EveryAction_SurveyOfAnotherDepartment_Is404WithoutCallingTheService` (theory over six actions)
  - `Add_Conflict_Is409`, `Add_Valid_Is201`
  - `SaveLayout_Conflict_Is409`, `SaveLayout_Valid_Is204`
  - `Delete_Valid_Is204`

- [ ] **Step 2: Write the failing API test** `ArrangeTwoQuestions_PairThem_ReadsBackOneRow`: with `ApiIntegrationTestBase`, seed a survey type, sub-type and two questions by SQL; `POST /surveys`, `POST .../questions`, `PUT .../layout` with one two-ID row, `GET .../questions` returns both with `row == 1`. Set the `x-app-*` headers and permissions the way existing authorized API tests do; if none can call an `[AsmAuthorize]` action, fake `ICallerValidator`, ASM permission and department scope in the test host.

- [ ] **Step 3: Run** (`SurveyQuestion`). Expected: build failure.

- [ ] **Step 4: Implement** like `SurveySubTypeController`: scope check, `IsInDepartmentsAsync`, then the base helper.

- [ ] **Step 5: Run** unit, integration and architecture tests. Expected: PASS apart from baseline.

- [ ] **Step 6: Commit** `feat: add survey question and layout endpoints`

---

### Task 11: Documentation and final checks

**Files:**
- Create: `.docs/features/surveys-feature.md`
- Modify: `.docs/README.md`, `tests/GSS.ArchitectureTests/DocumentationTests.cs` (add `features/surveys-feature.md` after `survey-types-feature.md`), `CLAUDE.md` (add `Survey`, `SurveyTemplate`, `SurveyTemplateRegularExpression` to the shipped Core entities)

- [ ] **Step 1: Add the topic to `ApprovedTopics`; run** the architecture tests. Expected: FAIL.

- [ ] **Step 2: Write the doc** with the sections of `survey-sub-types-feature.md`. Cover phase 1 only: endpoints, rules, layout storage and read rule, locking, differences from the legacy controller, known limits (respondent app must read `LayoutRow`; module code unconfirmed; deleted surveys still hold their questions and sections).

- [ ] **Step 3: Run every required check**

```bash
dotnet format GSS.slnx --no-restore --verify-no-changes
dotnet build GSS.slnx --no-restore
dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore
dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --no-restore
dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore
pwsh scripts/verify-scaffold.ps1
```

Expected: no failure that is not in the Task 1 baseline.

- [ ] **Step 4: Commit** `docs: add surveys feature guide`
