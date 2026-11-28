# Survey Wizard Phase 2 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** REST API for a survey's field rules, translations, wizard progress, publish and unpublish.

**Architecture:** Three slices beside phase 1, none an `EntityServiceBase` service because each works on a survey's child rows. Writes run in a Unit of Work that first locks the survey row. Rule checking and translation JSON are pure static helpers. No migration.

**Tech Stack:** .NET 10, ASP.NET Core controllers, Dapper, SQL Server, FluentValidation, xUnit, Moq, FluentAssertions.

**Spec:** [`docs/superpowers/specs/2026-11-26-survey-wizard-design.md`](../specs/2026-11-26-survey-wizard-design.md) (Phase 2 and Shared Behavior). Read it, [the surveys feature doc](../../../.docs/features/surveys-feature.md) and the root `CLAUDE.md` before starting.

## Global Constraints

- Copy the phase 1 slice: `SurveyQuestion*` service, controller, validators and tests.
- Every endpoint returns `Response<T>`; services return `Result<T>`; no exceptions for expected outcomes.
- GET: `[ClientCache]`, `[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`. Every write: `AccessType.Update`. The create route is `[Idempotent]`.
- Every `int` route value `{x:int:min(1)}`. A survey outside `ManageableDepartmentIds`, or a rule of another survey, is 404.
- Limits: rule name 50, response value 500, 1 to `BatchLimits.MaxBatchSize` (1000) conditions and actions, translation name 250, description 512.
- `SurveyFieldRule.Name` and `ResponseValue` are `varchar`: accept only code page 1252 characters.
- Translation language codes: `gu` only. Stored shape `{"gu":{"Name":"...","Description":"..."}}`.
- Never write `SurveyTemplate.IsConditional`.
- Existing data stays editable: check referenced values only on new or changed rows.
- A write names its own columns (`UpdateColumnsAsync`); never rewrite another operation's columns.
- Injected dependencies are required; `ConfigureAwait(false)` in Business and Infrastructure; no `Task.WhenAll`; reads use a fixed number of queries.
- Controller and DTO `///` comments are public OpenAPI text: no doc links, signatures or implementation notes.
- DTOs are `sealed record`s with `init`; repositories are `sealed`; repository SQL members use constants only.
- Keep each edited file's line endings (most are CRLF; new `.cs` files CRLF).
- Commit steps run only if the user authorized commits for this execution.

## Review Focus

1. Saving a legacy rule (`Equal` on `Multiple CheckBox`, an action on a question not on the survey, repeated actions) with only a new name succeeds and keeps every row ID. (Tasks 2 and 3)
2. A stored blank `responseValue` and a missing one in the request count as the same row. (Task 2)
3. Gujarati text is stored unescaped, and stored languages or properties the API does not know survive a save. (Task 5)
4. Unreadable stored `LanguageMetadata` reads as no translations, never a 500. (Task 5)
5. A Karyakar Report survey without schedule, owner or coverage can be published. (Task 6)

## File Structure

| Layer | New files |
| --- | --- |
| Core | `Entities/SurveyFieldRule.cs`, `SurveyFieldRuleCondition.cs`, `SurveyFieldRuleAction.cs`; `Interfaces/ISurveyFieldRuleRepository.cs`, `ISurveyFieldRuleConditionRepository.cs`, `ISurveyFieldRuleActionRepository.cs`; `Models/SurveyStepCounts.cs` |
| Business | `DTOs/*` (Tasks 2, 3, 5, 6); `Helpers/SurveyFieldRuleCheck.cs`, `SurveyLocking.cs`, `SurveyTranslations.cs`; `Services/SurveyFieldRuleService.cs`, `SurveyLanguageService.cs`, `SurveyProgressService.cs` and interfaces; `Validators/VarcharText.cs`, `SaveSurveyFieldRuleDtoValidator.cs`, `UpdateSurveyLanguagesDtoValidator.cs` |
| Infrastructure | `Repositories/SurveyFieldRuleRepository.cs`, `SurveyFieldRuleConditionRepository.cs`, `SurveyFieldRuleActionRepository.cs` |
| Api | `Controllers/SurveyScopedControllerBase.cs`, `SurveyFieldRuleController.cs`, `SurveyLanguageController.cs`, `SurveyPublishController.cs` |

All paths are under `src/GSS.<Layer>/`. Tests mirror them under `tests/GSS.UnitTests/` and `tests/GSS.IntegrationTests/`.

Test commands (`<F>` is a class name):

```bash
dotnet test tests/GSS.UnitTests/GSS.UnitTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.IntegrationTests/GSS.IntegrationTests.csproj --no-restore --filter "FullyQualifiedName~<F>"
dotnet test tests/GSS.ArchitectureTests/GSS.ArchitectureTests.csproj --no-restore
```

**Baseline:** all checks in `CLAUDE.md` pass at commit `0ca1606` (unit 1210, architecture 146, integration 182).

---

### Task 1: Field rule entities and repositories

**Files:**
- Create: the Core and Infrastructure field rule files listed above
- Modify: `src/GSS.Infrastructure/Extensions/DataAccessExtensions.cs`, `tests/GSS.ArchitectureTests/RepositorySqlTests.cs` (add the three names)
- Test: `tests/GSS.IntegrationTests/Persistence/SurveyFieldRuleRepositoryIntegrationTests.cs`

**Interfaces:**
- Produces entities (each `: EntityBase`, `Id` mapped to its identity):
  - `SurveyFieldRule { int SurveyFieldRuleId; int SurveyId; string Name; int LogicalOperatorId }`
  - `SurveyFieldRuleCondition { int SurveyFieldRuleConditionId; int SurveyFieldRuleId; int QuestionId; int ComparisonOperatorId; int? ResponseId; string? ResponseValue }`
  - `SurveyFieldRuleAction { int SurveyFieldRuleActionId; int SurveyFieldRuleId; int ActionId; int QuestionId }`
- Produces `ISurveyFieldRuleRepository : IRepository<SurveyFieldRule>`:
  - `Task<IReadOnlyList<SurveyFieldRule>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default)`: active, by `Name` then ID
  - `Task<bool> BelongsToSurveyAsync(int surveyFieldRuleId, int surveyId, CancellationToken cancellationToken = default)`: deleted rules count
- Produces `ISurveyFieldRuleConditionRepository` and `ISurveyFieldRuleActionRepository`, each with `GetByRulesAsync(IReadOnlyList<int> surveyFieldRuleIds, CancellationToken)` returning active rows by rule ID then ID; an empty input returns empty without a query.
- Batch column types: `Name` `VARCHAR(50)`, `ResponseValue` `VARCHAR(500)`.

- [ ] **Step 1: Write the failing tests** (seed as `SurveyTemplateRepositoryIntegrationTests` does)

| Test | Asserts |
| --- | --- |
| `AddAndUpdate_RoundTripRulesAndRows` | every property read back; a null `ResponseId` and null `ResponseValue` stay null; a 50-character name and 500-character value are not cut |
| `GetBySurveyAsync_OrdersByName_SkipsDeletedAndOtherSurveys` | names `["a", "b"]` |
| `BelongsToSurveyAsync_CountsDeleted_NotOtherSurveys` | true, false, false for unknown |
| `GetByRulesAsync_ReturnsActiveRowsOfTheRules` | both child repositories; deleted rows and other rules left out; `[]` gives empty |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyFieldRuleRepositoryIntegrationTests`). Expected: build error, types missing.
- [ ] **Step 3: Implement** the entities, interfaces, repositories (copy `SurveyTemplateRegularExpressionRepository`) and registrations.
- [ ] **Step 4: Run** the tests, then the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey field rule repositories`

---

### Task 2: Field rule checks

**Files:**
- Create: `DTOs/SaveSurveyFieldRuleDto.cs`, `SurveyFieldRuleConditionInputDto.cs`, `SurveyFieldRuleActionInputDto.cs`, `Helpers/SurveyFieldRuleCheck.cs`
- Test: `tests/GSS.UnitTests/Business/Helpers/SurveyFieldRuleCheckTests.cs`

**Interfaces:**
- Consumes: Task 1 entities, `RuleViolation`.
- Produces:
  - `SaveSurveyFieldRuleDto { string Name; int LogicalOperatorId; IReadOnlyList<SurveyFieldRuleConditionInputDto> Conditions = []; IReadOnlyList<SurveyFieldRuleActionInputDto> Actions = [] }`
  - `SurveyFieldRuleConditionInputDto { int QuestionId; int ComparisonOperatorId; int? ResponseId; string? ResponseValue }`
  - `SurveyFieldRuleActionInputDto { int QuestionId; int ActionId }`
  - `SurveyFieldRuleChanges(IReadOnlyList<SurveyFieldRuleConditionInputDto> NewConditions, IReadOnlyList<SurveyFieldRuleActionInputDto> NewActions, IReadOnlyList<SurveyFieldRuleCondition> RemovedConditions, IReadOnlyList<SurveyFieldRuleAction> RemovedActions)`
  - `SurveyFieldRuleContext(IReadOnlyDictionary<int, string> QuestionTypes, IReadOnlyDictionary<int, IReadOnlySet<int>> ResponseIds, IReadOnlyDictionary<int, string> Operators, IReadOnlySet<int> ActionIds)`: `QuestionTypes` holds only questions on the survey (ID to type name); `ResponseIds` holds questions with active options; `Operators` is active comparison operator ID to name
  - `static SurveyFieldRuleChanges Match(SaveSurveyFieldRuleDto rule, IReadOnlyList<SurveyFieldRuleCondition> conditions, IReadOnlyList<SurveyFieldRuleAction> actions)`
  - `static RuleViolation? Check(SaveSurveyFieldRuleDto rule, SurveyFieldRuleChanges changes, SurveyFieldRuleContext context)`

`Match` pairs each requested row with one stored row equal in every value (blank `ResponseValue` equals null), each stored row at most once. New rows are returned with a blank value turned into null.

`Check` looks only at new rows and returns `RuleViolation.Invalid` with these messages:

| Broken rule | Message |
| --- | --- |
| Question not on the survey | `Question {id} is not on the survey.` |
| Operator not active | `Comparison operator {id} does not exist.` |
| Action not active | `Action {id} does not exist.` |
| `Multiple CheckBox` without `Contains`/`Not Contains`, or another type without `Equal`/`Not Equal` (names compared ignoring case) | `Question {id} does not allow the operator {name}.` |
| Question with options: no `ResponseId` of its own, or a value given | `Question {id} needs one of its responses.` |
| Question without options: no value, or a `ResponseId` given | `Question {id} needs a response value.` |
| New action whose question has another action in the request | `Question {id} has more than one action in the rule.` |
| New row whose question is also on the other side of the request | `Question {id} cannot be both a condition and an action of one rule.` |

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] // Review Focus 1
public void LegacyRowsSentUnchanged_AreNotChecked()
// stored: condition (8, Equal) on a "Multiple CheckBox" question, two identical actions on question 99 (not on survey)
// request: the same rows. changes: no new, no removed. Check(...) is null.

[Fact] // Review Focus 2
public void BlankAndMissingResponseValue_AreTheSameRow()
// stored ResponseValue "", request null -> no new, no removed.

[Fact]
public void Match_PairsEachStoredRowOnce()
// one stored action, two identical requested -> one new; Check says "more than one action".

[Fact]
public void Match_ChangedRow_IsNewAndTheStoredOneRemoved()
```

Add one `[Theory]` row per message in the table above, asserting the exact text and `IsConflict == false`, plus passing cases for `Contains` on `Multiple CheckBox`, `Not Equal` on `Drop Down`, and a value on a question without options.

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyFieldRuleCheckTests`).
- [ ] **Step 3: Implement** the DTOs and helper.
- [ ] **Step 4: Run to verify they pass.**
- [ ] **Step 5: Commit** `feat: add survey field rule checks`

---

### Task 3: Field rule service

**Files:**
- Create: `DTOs/SurveyFieldRuleDto.cs`, `SurveyFieldRuleConditionDto.cs`, `SurveyFieldRuleActionDto.cs`, `Helpers/SurveyLocking.cs`, `Services/SurveyFieldRuleService.cs`, `Services/Interfaces/ISurveyFieldRuleService.cs`
- Modify: `src/GSS.Business/Services/SurveyQuestionService.cs` (use the shared lock helper), `src/GSS.Business/DependencyInjection.cs`
- Test: `tests/GSS.UnitTests/Business/Services/SurveyFieldRuleServiceTests.cs`

**Interfaces:**
- Consumes: Tasks 1 and 2; `ISurveyRepository.LockAsync`/`GetByIdAsync`/`GetCodesAsync`; `ISurveyTemplateRepository.GetBySurveyAsync`/`GetQuestionInfosAsync`/`GetQuestionOptionsAsync`; `IResponseRepository.FindByIdsAsync`.
- Produces:
  - `internal static Task<Survey?> LockAndGetAsync(this ISurveyRepository repository, int surveyId, CancellationToken cancellationToken)`
  - `SurveyFieldRuleDto { int SurveyFieldRuleId; string Name; int LogicalOperatorId; Conditions; Actions }`
  - `SurveyFieldRuleConditionDto { int SurveyFieldRuleConditionId; int QuestionId; string QuestionName; int ComparisonOperatorId; int? ResponseId; string? ResponseName; string? ResponseValue }`
  - `SurveyFieldRuleActionDto { int SurveyFieldRuleActionId; int QuestionId; string QuestionName; int ActionId }`
  - `ISurveyFieldRuleService`: `GetAsync(int surveyId, ct)` → `Result<IReadOnlyList<SurveyFieldRuleDto>>`; `CreateAsync(int surveyId, SaveSurveyFieldRuleDto dto, ct)` → `Result<SurveyFieldRuleDto>`; `UpdateAsync(int surveyId, int surveyFieldRuleId, SaveSurveyFieldRuleDto dto, ct)` → `Result<int>`; `DeleteAsync(int surveyId, int surveyFieldRuleId, ct)` → `Result<int>`

Behavior:
- Writes: `ExecuteInTransactionAsync`, lock first, missing survey is `NotFound`.
- Logical operator (group `LogicalOperatorId`) checked on create, and on update only when changed: `Logical operator {id} does not exist.` Operators come from group `ComparisonOperatorId`, actions from `ActionId`.
- Create: rule, then conditions, then actions; returns the built DTO.
- Update: rule must be of the survey. Nothing changed (name, operator, no new or removed rows) writes nothing. Otherwise delete removed rows, insert new rows, then `UpdateAsync(rule)` so the audit stamp moves; false is `NotFound`.
- Delete: conditions, actions, then the rule. An already deleted rule of this survey succeeds; another survey's or unknown ID is `NotFound`.
- `ResponseName` is empty when the response is deleted; question names include deleted questions.

- [ ] **Step 1: Write the failing tests** (mock setup as `SurveyQuestionServiceTests`)

| Test | Asserts |
| --- | --- |
| `Writes_OnAMissingSurvey_AreNotFound_AndWriteNothing` | create, update, delete |
| `CreateAsync_LocksBeforeReading` | call order starts `lock`, `read` |
| `CreateAsync_Valid_WritesRuleAndRows_AndReturnsNames` | child rows carry the new rule ID; DTO has question and response names |
| `CreateAsync_BrokenRow_FailsWithoutWriting` | `IsFailure`, no `AddAsync`/`AddRangeAsync` |
| `CreateAsync_UnknownLogicalOperator_Fails` | exact message |
| `UpdateAsync_RuleOfAnotherSurvey_IsNotFound` | nothing written |
| `UpdateAsync_LegacyRuleRenamed_KeepsEveryRow` (Review Focus 1) | `UpdateAsync(rule)` once; child `DeleteRangeAsync`/`AddRangeAsync` never |
| `UpdateAsync_Unchanged_WritesNothing` | no repository write |
| `UpdateAsync_ReplacesOnlyDifferingRows` | exact removed IDs and new rows |
| `UpdateAsync_UnchangedDeletedLogicalOperator_Succeeds` | success |
| `DeleteAsync_RemovesRowsThenRule` / `_AlreadyDeleted_Succeeds` / `_OtherSurveyOrUnknown_IsNotFound` | order and results |
| `GetAsync_QueriesEachRepositoryOnce` | with two rules |
| `GetAsync_MissingSurvey_IsNotFound` / `_NoRules_IsEmpty` | results |

- [ ] **Step 2: Run to verify they fail** (`<F>` = `SurveyFieldRuleServiceTests`).
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** `SurveyFieldRuleServiceTests` and `SurveyQuestionServiceTests`. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey field rule service`

---

### Task 4: Field rule endpoints

**Files:**
- Create: `Validators/VarcharText.cs`, `Validators/SaveSurveyFieldRuleDtoValidator.cs`, `Controllers/SurveyScopedControllerBase.cs`, `Controllers/SurveyFieldRuleController.cs`
- Modify: `Validators/UpdateSurveyQuestionDtoValidator.cs` (use `VarcharText`), `Controllers/SurveyQuestionController.cs` (extend the new base)
- Test: `tests/GSS.UnitTests/Business/Validators/SaveSurveyFieldRuleValidatorTests.cs`, `tests/GSS.UnitTests/API/Controllers/SurveyFieldRuleControllerTests.cs`

**Interfaces:**
- Produces: `internal static bool VarcharText.IsStorable(string? text)` (the code page 1252 test now in `UpdateSurveyQuestionDtoValidator`); `abstract class SurveyScopedControllerBase(ISurveyService surveyService, IDepartmentAccessScopeProvider scopeProvider) : ApiControllerBase` with `protected Task<ObjectResult?> RejectSurveyAsync<T>(int surveyId, CancellationToken cancellationToken)` (moved unchanged from `SurveyQuestionController`).
- Routes under `api/v{version:apiVersion}/surveys/{id:int:min(1)}/rules`: `GET` (`GetRules`), `POST` (`CreateRule`, `[Idempotent]`, 201 with `Location` of `GetRules`), `PUT {ruleId:int:min(1)}` and `DELETE {ruleId:int:min(1)}` (204). Entity name in 404s: `Field rule`.

Validator: `Name` required, ≤50, storable; `LogicalOperatorId` > 0; `Conditions` and `Actions` not null, 1 to 1000, no null items; every ID > 0 (`ResponseId` when present); `ResponseValue` ≤500, storable.

- [ ] **Step 1: Write the failing tests.** Validator: one valid case; one failing case per rule above (a Gujarati name and value fail; `[null]` items fail without throwing). Controller (copy `SurveyQuestionControllerTests`): every action 403 without a scope and 404 for another department's survey, calling no rule service; create is 201 with action name `GetRules` and route value `id`; update and delete are 204; a conflict or failure maps to 409/400.
- [ ] **Step 2: Run to verify they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the new tests, `SurveyQuestion*` unit tests and the architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey field rule endpoints`

---

### Task 5: Languages

**Files:**
- Create: `DTOs/SurveyTranslationDto.cs`, `SurveyLanguagesDto.cs`, `UpdateSurveyLanguagesDto.cs`, `Helpers/SurveyTranslations.cs`, `Services/SurveyLanguageService.cs`, `Services/Interfaces/ISurveyLanguageService.cs`, `Validators/UpdateSurveyLanguagesDtoValidator.cs`, `Controllers/SurveyLanguageController.cs`
- Modify: `ISurveyRepository.cs`, `SurveyRepository.cs`, `DependencyInjection.cs` (Business)
- Test: `tests/GSS.UnitTests/Business/Helpers/SurveyTranslationsTests.cs`, `Business/Services/SurveyLanguageServiceTests.cs`, `Business/Validators/UpdateSurveyLanguagesValidatorTests.cs`, `API/Controllers/SurveyLanguageControllerTests.cs`, `tests/GSS.IntegrationTests/Persistence/SurveyRepositoryIntegrationTests.cs`

**Interfaces:**
- Produces:
  - `SurveyTranslationDto { string Name; string Description }`
  - `SurveyLanguagesDto { bool EnableMultiLanguage; int? PrimaryLanguageId; IReadOnlyDictionary<string, SurveyTranslationDto> Translations }`
  - `UpdateSurveyLanguagesDto { bool? EnableMultiLanguage; int? PrimaryLanguageId; IReadOnlyDictionary<string, SurveyTranslationDto>? Translations }`
  - `SurveyTranslations.SupportedLanguages` = `["gu"]`; `static IReadOnlyDictionary<string, SurveyTranslationDto> Parse(string? languageMetadata)`; `static string Serialize(string? stored, IReadOnlyDictionary<string, SurveyTranslationDto> translations)`
  - `Task<bool> ISurveyRepository.UpdateLanguagesAsync(Survey survey, CancellationToken)`: writes `EnableMultiLanguage`, `PrimaryLanguageId`, `LanguageMetadata` only
  - `ISurveyLanguageService`: `GetAsync(int surveyId, ct)` → `Result<SurveyLanguagesDto>`; `UpdateAsync(int surveyId, UpdateSurveyLanguagesDto dto, ct)` → `Result<int>`
  - `GET` and `PUT api/v{version:apiVersion}/surveys/{id:int:min(1)}/languages` (200; 204)

Behavior:
- `Parse`: empty for null, blank, invalid JSON or a non-object; only supported languages whose value is an object with a string `Name` or `Description` (the missing one reads as `""`).
- `Serialize`: edit the stored object (a new one when unreadable). A supported language in `translations` gets `Name` and `Description`, keeping its other properties; a supported language not in it is removed; everything else stays. Write with `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`; no content is `{}`.
- Validator: `EnableMultiLanguage` required. When true: `PrimaryLanguageId` required and > 0; `Translations` required, only supported keys (`Only these translation languages are supported: gu.`), no null value, `Name` required ≤250, `Description` required ≤512. When false: nothing else is checked.
- Service update, in a transaction with the lock: enabled → primary must be an active `PrimaryLanguageId` code when changed (`Language {id} does not exist.`); disabled → primary null and metadata `{}`. Unchanged values write nothing; a disabled survey storing null or `{}` is unchanged. `UpdateLanguagesAsync` false is `NotFound`.

- [ ] **Step 1: Write the failing tests**

```csharp
[Fact] // Review Focus 3
public void Serialize_KeepsUnknownContent_AndWritesGujaratiUnescaped()
{
    const string stored = """{"hi":{"Name":"x"},"gu":{"Name":"old","Extra":1},"v":2}""";

    string json = SurveyTranslations.Serialize(stored, new Dictionary<string, SurveyTranslationDto>
    {
        ["gu"] = new() { Name = "નિયમ", Description = "<b>નોંધ</b>" }
    });

    json.Should().Contain("નિયમ").And.Contain("<b>નોંધ</b>");
    json.Should().Contain("\"hi\"").And.Contain("\"Extra\":1").And.Contain("\"v\":2");
}

[Theory] // Review Focus 4
[InlineData(null)] [InlineData("")] [InlineData("not json")] [InlineData("[1]")] [InlineData("""{"gu":"text"}""")]
public void Parse_Unreadable_IsEmpty(string? stored)
```

Also: `Serialize` with no translations removes `gu` and gives `{}` when nothing else is stored; service tests for not found, lock before read, enable, disable clears, unchanged writes nothing, unknown new language fails, unchanged retired language succeeds; one validator case per rule; controller 403, 404, 200, 204; integration test `UpdateLanguagesAsync_WritesOnlyTheLanguageColumns` (a stale `Name` and `IsActive` are not written).

- [ ] **Step 2: Run to verify they fail.**
- [ ] **Step 3: Implement.**
- [ ] **Step 4: Run** the new tests and architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey languages endpoints`

---

### Task 6: Progress, publish and unpublish

**Files:**
- Create: `Models/SurveyStepCounts.cs` (Core), `DTOs/SurveyProgressDto.cs`, `SurveyStepDto.cs`, `Services/SurveyProgressService.cs`, `Services/Interfaces/ISurveyProgressService.cs`, `Controllers/SurveyPublishController.cs`
- Modify: `ISurveyRepository.cs`, `SurveyRepository.cs`, `DependencyInjection.cs` (Business)
- Test: `Business/Services/SurveyProgressServiceTests.cs`, `API/Controllers/SurveyPublishControllerTests.cs`, `Persistence/SurveyRepositoryIntegrationTests.cs`

**Interfaces:**
- Consumes: Task 1 repositories; `FindActiveSubTypeOwnersAsync`, `GetCodesAsync`, `GetBySurveyAsync`.
- Produces:
  - `SurveyStepCounts { int Schedules; int PrimaryOwners; int CoverageRows }`
  - `ISurveyRepository.GetStepCountsAsync(int surveyId, CancellationToken)`: active rows of `SurveySchedule`, `SurveyOwner` whose type code is `Primary` in group `SurveyOwnerTypeId`, and `SurveyEntity`, in one query
  - `ISurveyRepository.UpdateActiveAsync(Survey survey, CancellationToken)`: writes `IsActive` only
  - `SurveyProgressDto { bool CanPublish; bool IsActive; IReadOnlyList<SurveyStepDto> Steps }`
  - `SurveyStepDto { string Key; bool Applicable; bool BlocksPublishing; string Status; IReadOnlyList<string> Issues }`
  - `ISurveyProgressService`: `GetAsync(int surveyId, ct)` → `Result<SurveyProgressDto>`; `PublishAsync(int surveyId, ct)` and `UnpublishAsync(int surveyId, ct)` → `Result<int>`
  - `GET .../{id}/progress` (200); `POST .../{id}/publish` and `.../unpublish` (204, no body)

Steps, always all seven in this order:

| `Key` | Applicable | Blocks | Status without issues | Issue text |
| --- | --- | --- | --- | --- |
| `basicInfo` | yes | yes | `complete` | `The survey sub-type is no longer active in the survey's department.` |
| `questions` | yes | yes | `complete` | `The survey has no questions.` |
| `rules` | yes | yes | `complete`, `optional` with no rules | `Rule '{name}' has no condition.` / `has no action.` / `uses a question that is not on the survey.` |
| `languages` | yes | yes | `complete`, `optional` when off | `Multi-language is on without a primary language.` |
| `schedule` | Karyakar Report | no | `complete`, `optional` when not applicable | `The survey has no schedule.` |
| `owners` | Karyakar Report | no | same | `The survey needs exactly one primary owner.` |
| `coverage` | Karyakar Report | no | same | `The survey has no coverage.` |

Any issue makes the status `incomplete`. A step not applicable has no issues. Karyakar Report is the assignment type code named `Karyakar Report`. `CanPublish` is true when no blocking step has an issue.

Publish, in a transaction with the lock: already active → success, no write; blocked → `Conflict("The survey can't be published: " + blocking issues joined by space)`; else set `IsActive` and `UpdateActiveAsync` (false is `NotFound`). Unpublish mirrors it without checks.

- [ ] **Step 1: Write the failing tests.** Service: one test per issue row asserting `Status`, `Issues` and `CanPublish`; ready survey publishes; `KaryakarReportWithoutScheduleOwnerOrCoverage_CanPublish` (Review Focus 5); each blocking issue returns 409 and writes nothing; published survey with issues stays success without write; unpublish; missing survey. Controller: 403, 404, 200, 204, 409. Integration: `GetStepCountsAsync_CountsActiveRows_AndOnlyPrimaryOwners`, `UpdateActiveAsync_WritesOnlyIsActive`.
- [ ] **Step 2: Run to verify they fail.**
- [ ] **Step 3: Implement.** The two `POST` actions create nothing, so they use `UpdateOrNotFoundAsync` and no `[Idempotent]`.
- [ ] **Step 4: Run** the new tests and architecture tests. Expected: PASS.
- [ ] **Step 5: Commit** `feat: add survey progress and publishing`

---

### Task 7: End to end and documentation

**Files:**
- Create: `tests/GSS.IntegrationTests/API/SurveyPublishApiIntegrationTests.cs` (host and fakes as in `SurveyQuestionApiIntegrationTests`)
- Modify: `.docs/features/surveys-feature.md`, `CLAUDE.md` (entity list)

- [ ] **Step 1: Write `DraftSurvey_GetsRulesAndTranslations_ThenIsPublished`:** publish an empty survey → 409; add two questions (one with responses); create a rule; `GET rules` returns names; `PUT` it unchanged → 204 and the row IDs stay; delete the source question → 409; `PUT languages` with Gujarati → stored column contains the Gujarati characters; `progress.canPublish` is true; publish → 204; a basic information `PUT` leaves `isActive` true; delete the rule; unpublish → 204.
- [ ] **Step 2: Write `MalformedBodies_Are400`:** `"conditions":[null]`, `"actions":null`, `"translations":{"gu":null}`.
- [ ] **Step 3: Run** (`<F>` = `SurveyPublishApiIntegrationTests`). Fix what fails using superpowers:systematic-debugging. Expected: PASS.
- [ ] **Step 4: Update the docs:** endpoints, rules, languages, publish table, code map, known limits (legacy app takes no survey lock; Karyakar steps warn only; a deleted survey keeps its rules); remove "not exposed yet" for phase 2 items.
- [ ] **Step 5: Run every check in `CLAUDE.md`**, integration tests included. Expected: all pass, 0 warnings.
- [ ] **Step 6: Commit** `docs: cover survey rules, languages and publishing`
