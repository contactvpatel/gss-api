# Regular Expressions Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.RegularExpression Columns](#dboregularexpression-columns)
  - [Translations JSON](#translations-json)
  - [Other Features That Use a Regular Expression](#other-features-that-use-a-regular-expression)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [Create](#create)
  - [Update](#update)
  - [Delete](#delete)
  - [Reads](#reads)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A regular expression is a reusable validation pattern with a default failure message (for example "Postal code", `^[0-9]{5}$`, "Enter a 5-digit postal code."). A survey attaches it to a typed-text question, and a typed answer must match it. The resource is `api/v1/regular-expressions`.

Unlike [survey types](survey-types-feature.md) and [sections](sections-feature.md), regular expressions belong to no department: every caller with the module permission sees and changes all of them. Only `GET /regular-expressions/{id}/surveys` is scoped, so that a caller sees by name only the surveys of its own departments.

The slice writes only `dbo.RegularExpression`. It reads `dbo.SurveyTemplateRegularExpression`, `dbo.SurveyTemplate` and `dbo.Survey` to protect expressions that surveys use and to list those surveys.

## Data Model

The feature uses the existing `dbo.RegularExpression` table created by migration `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`); it adds no migration.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.RegularExpression` | Read and write | The resource itself: list, get, create, update, soft delete. |
| `dbo.SurveyTemplateRegularExpression` | Read only | One row per validation of a survey question: which expression, and the question's own message. Delete guard and `GET /regular-expressions/{id}/surveys`. |
| `dbo.SurveyTemplate` | Read only | Joined for `GET /regular-expressions/{id}/surveys`: the survey of each validated question. |
| `dbo.Survey` | Read only | Joined for `GET /regular-expressions/{id}/surveys`: the survey's name, department and published flag. |

### Relationships

```mermaid
erDiagram
    RegularExpression ||--o{ SurveyTemplateRegularExpression : "FK_SurveyTemplateRegularExpression_RegularExpression"
    SurveyTemplate ||--o{ SurveyTemplateRegularExpression : "FK_SurveyTemplateRegularExpression_SurveyTemplate"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    MIS_DEPARTMENT ||--o{ Survey : "owns (DepartmentId, no FK)"

    RegularExpression {
        int RegularExpressionId PK
        varchar_100 Name
        varchar_500 Description "nullable"
        varchar_500 Pattern
        nvarchar_500 ValidationMessage "default message"
        nvarchar_max LanguageMetadata "translations JSON, nullable"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
    }
    SurveyTemplateRegularExpression {
        int SurveyTemplateRegularExpressionId PK
        int SurveyTemplateId FK "IX_SurveyTemplateRegularExpression_SurveyTemplateId"
        int RegularExpressionId FK "IX_SurveyTemplateRegularExpression_RegularExpressionId"
        nvarchar_500 ValidationMessage "the question's own message"
        bit IsDeleted
    }
    SurveyTemplate {
        int SurveyTemplateId PK
        int SurveyId FK
        int QuestionId FK
        bit IsDeleted
    }
    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int DepartmentId "MIS department"
        bit IsActive "published"
        bit IsDeleted
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter to regular expressions are shown for the other tables.

A survey question reads the expression's **pattern live**, but keeps **its own message** in `SurveyTemplateRegularExpression.ValidationMessage`. So a pattern change applies to every survey that uses the expression at once, while a change of the expression's message or its translations changes no survey.

The foreign keys are real constraints, but rows are soft deleted (`IsDeleted = 1`), so they never fire on a delete. The "in use" rule is enforced by the service instead.

### dbo.RegularExpression Columns

| Column | Type | Notes |
| --- | --- | --- |
| `RegularExpressionId` | `int identity` | Primary key (`PK_RegularExpression`, clustered). |
| `Name` | `varchar(100)` not null | Required. Unique among the active rows, compared with the column's collation (case-insensitive under SQL Server's default collation). |
| `Description` | `varchar(500)` null | Optional. |
| `Pattern` | `varchar(500)` not null | Required; must compile as a .NET regular expression. |
| `ValidationMessage` | `nvarchar(500)` not null | Required. The default message a client offers when a survey question takes the expression. |
| `LanguageMetadata` | `nvarchar(max)` null | Translations of the message as JSON (see [Translations JSON](#translations-json)); null when none were ever sent. |
| `IsDeleted` | `bit` not null | Soft delete flag. No default: the repository writes `0` on insert. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider` (the `getdate()` defaults are never used). `LastUpdated` is returned as `lastUpdated` (UTC) on every record for the grid. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`), never a posted field. |

`RegularExpression` maps `Id => RegularExpressionId`. `Name`, `Description` and `Pattern` are `varchar`: characters outside the database's code page are stored as `?`. The duplicate-name lookup sends `Name` as an ANSI `DbString` of length 100, so the comparison stays on the column's type. Batch columns declare `VARCHAR(100)`, `VARCHAR(500)`, `VARCHAR(500)`, `NVARCHAR(500)` and `NVARCHAR(MAX)`. `SchemaDesignIntegrationTests` lists the table among the known `datetime` tables of the copied schema.

### Translations JSON

`translations` on create, update and read is a map of language code to `{ validationMessage }`; `RegularExpressionTranslations` converts it to and from `LanguageMetadata`.

| Stored `LanguageMetadata` | API `translations` |
| --- | --- |
| `{"gu":{"ValidationMessage":"પાંચ અંકનો પિન કોડ લખો."}}` | `{ "gu": { "validationMessage": "પાંચ અંકનો પિન કોડ લખો." } }` |
| `null`, `{}`, not JSON, not an object, or no language with a string `ValidationMessage` | `null` |

Writes store the shape that the GSS web app that shares this database reads. Unreadable stored JSON reads as no translations, so a bad stored value never fails a request. No other API feature reads these translations.

### Other Features That Use a Regular Expression

| Feature | What it does |
| --- | --- |
| Survey question settings (`SurveyQuestionService`, [surveys-feature.md](surveys-feature.md#survey-questions)) | Replaces a question's validations. A newly attached expression must be active (`FindByIdsAsync`), else 400 "Regular Expressions {ids} do not exist."; only a `Text Box` or `Text Area (Multiline Text Box)` question takes a new one, else 400. An existing link to a deleted expression can stay. Removing a question from a survey soft-deletes its validations. |
| Survey questions read (builder and renderer) | Returns each validation with the expression's current `Name` and `Pattern` (active expressions only; a deleted one gives an empty name and pattern) and the link's own `ValidationMessage`. |
| Saving an answer (`SurveyLaunchService` → `SurveyAnswerPatterns`, [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md)) | Matches the trimmed text of a typed answer against each pattern with a 250 ms timeout; the first failure answers 400 with the link's message (or "This answer is not in the expected form." when it has none). A blank pattern and one that does not compile are skipped; a timeout counts as a failure. |
| Survey clone (`SurveyCloneService`) | Copies each question's validation links, pointing at the same expressions. |

## Endpoints

All routes are versioned (`api/v{version}/regular-expressions`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `REGX`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /regular-expressions` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /regular-expressions/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `GET /regular-expressions/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /regular-expressions` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 409, 422 |
| `PUT /regular-expressions/{id}` | Update | 204; null or omitted fields keep their value | 400, 403, 404, 409 |
| `DELETE /regular-expressions/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: PATCH, batch create/update/delete and paging. `IRegularExpressionService` still inherits them from `IEntityService`, so a route can be added without a service change (the hooks below already handle batches).

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field.

| Field | Create (`CreateRegularExpressionDtoValidator`) | Update (`UpdateRegularExpressionDtoValidator`) |
| --- | --- | --- |
| `name` | Required, not blank, at most 100 characters | Checked only when sent: not blank, at most 100 characters |
| `description` | Optional, at most 500 characters | Checked only when sent: at most 500 characters (`""` clears it) |
| `pattern` | Required, not blank, at most 500 characters, a valid pattern | Checked only when sent: as on create |
| `validationMessage` | Required, not blank, at most 500 characters | Checked only when sent: not blank, at most 500 characters |
| `translations` | Optional; checked by `RegularExpressionTranslationsValidator` when sent | As on create; omitted or null keeps the stored ones, `{}` removes them |

- **Valid pattern** (`IsValidPattern`): the pattern is compiled and matched against an empty string with a one-second timeout. A pattern that does not compile, or does not finish in time, fails with "Pattern is not a valid regular expression."
- `RegularExpressionTranslationsValidator`: every key is a supported language (only `gu`), and each value has a non-blank `validationMessage` of at most 500 characters. Errors name the language: `Translations[gu].ValidationMessage` for a field of one translation, `Translations[hi]` for an unsupported language or a null translation.

The lengths come from the column sizes (`NameMaxLength`, `DescriptionMaxLength`, `PatternMaxLength`, `ValidationMessageMaxLength`).

Every string of the request arrives trimmed, the pattern included ([validation-filter.md](../architecture/validation-filter.md)): a space at either end of a pattern is dropped, so a pattern that must match one writes it as `\s` or `[ ]`.

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers. There is no department check on a write.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has REGX Create / Update / Delete?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Idempotency-Key (POST only)<br/>well-formed, not in progress, same body?"}
    D -- bad key --> R400a[400]
    D -- in progress --> R409a[409]
    D -- other body --> R422[422]
    D -- stored response --> REPLAY[Replay stored 201]
    D -- new key or none --> E{"Body passes validator<br/>(pattern compiles)?"}
    E -- no --> R400b[400 field errors]
    E -- yes --> G{"Row exists and is active<br/>(PUT, DELETE)?"}
    G -- no --> R404[404, or 204 for a DELETE of a deleted row]
    G -- yes --> H{"Service rules<br/>(EntityServiceBase hooks)"}
    H -- conflict --> R409b[409 Conflict]
    H -- ok --> I[(Write dbo.RegularExpression<br/>with audit stamps)]
    I --> OK[201 / 204]
```

The service hooks in `RegularExpressionService` run on every write path of `EntityServiceBase` (single and batch), so a future batch endpoint inherits them.

### Create

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid, pattern compiles | `CreateRegularExpressionDtoValidator` | none | 400 |
| Name not repeated in the request (case-insensitive) | `ValidateCreateAsync` | none | 409 "Regular Expression '{name}' appears more than once." |
| No active regular expression has the name | `ValidateCreateAsync` → `NameExistsAsync` | `RegularExpression` by `Name`, `IsDeleted = 0` | 409 "Regular Expression '{name}' already exists." |

On success the repository inserts the row with `IsDeleted = 0`, `Created`/`LastUpdated` = now (UTC), `CreatedBy`/`LastUpdatedBy` = the caller and `LanguageMetadata` from `translations` (null when not sent), and returns 201 with the new `regularExpressionId`. With an `Idempotency-Key`, the insert and the stored response commit together, and a retry with the same key and body replays the 201.

### Update

`PUT` sends any subset of `name`, `description`, `pattern`, `validationMessage`, `translations`; a null or omitted field keeps the current value (Mapster `IgnoreNullValues`).

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid (sent fields only), pattern compiles | `UpdateRegularExpressionDtoValidator` | none | 400 |
| The row exists and is active | `EntityServiceBase.UpdateAsync` | `GetByIdAsync` | 404 |
| **Unique name** on the name the row will have (new or current), ignoring the row itself | `ValidateUpdateAsync` → `NameExistsAsync` | `RegularExpression` by `Name`, `IsDeleted = 0`, `RegularExpressionId <> @id` | 409 "Regular Expression '{name}' already exists." |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

The API does not refuse a change to an expression that surveys use. A new `pattern` applies at once to every survey that validates a question with it, including published ones, so a client calls `GET /regular-expressions/{id}/surveys` first to warn the user. A new `validationMessage` or `translations` changes no survey, since each question keeps its own message. The update writes `Name`, `Description`, `Pattern`, `ValidationMessage`, `LanguageMetadata`, `LastUpdated` and `LastUpdatedBy`; `Created`/`CreatedBy` never change.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The row exists (deleted or not) | `EntityServiceBase.DeleteAsync` | `GetByIdAsync`, then the row including deleted ones | 404 when it never existed; 204, nothing written, when already deleted |
| **Delete guard**: no question on a live survey is validated with the expression | `ValidateDeleteAsync` → `FindIdsInUseAsync` | `SurveyTemplateRegularExpression` by `RegularExpressionId`, `IsDeleted = 0`, join `SurveyTemplate` `IsDeleted = 0` and `Survey` `IsDeleted = 0` | 409 "Regular Expressions used by active Survey Templates can't be deleted." |

The 409 message does not name the surveys; `GET /regular-expressions/{id}/surveys` lists them. Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`.

Deleting a survey leaves its `SurveyTemplate` and validation rows active, so the guard joins the survey: an expression used only by deleted surveys can be deleted. The guard and `GET /regular-expressions/{id}/surveys` count the same surveys, so a 409 always has a survey to show.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /regular-expressions` | Every active regular expression (`IsDeleted = 0`), ordered by `RegularExpressionId`. |
| `GET /regular-expressions/{id}` | 404 unless the row is active. |
| `GET /regular-expressions/{id}/surveys` | 403 when the caller's department scope cannot be resolved; 404 unless the row is active. Lists the active surveys (`Survey.IsDeleted = 0`, published or not) with an active question (`SurveyTemplate.IsDeleted = 0`) holding an active link, once per survey, ordered by survey name then ID. Surveys of the caller's manageable departments are named; the rest only counted (`otherSurveyCount`). |

The three reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write.

## Authorization and Department Scoping

The module code `REGX` (`ModuleCode.RegularExpressions`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md).

| Action | ASM access type |
| --- | --- |
| List, get, get surveys | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

Regular expressions are shared by all departments, so the module permission alone decides access: every caller with it sees and changes every expression. The one scoped read is `GET /regular-expressions/{id}/surveys`, which reads the caller's manageable departments (own plus ASM-granted, through `IDepartmentAccessScopeProvider`) so that surveys of other departments are counted, never named. A scope that cannot be resolved answers 403 "Access denied"; an ASM failure while reading department access is an outage (503).

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Create:

```http
POST /api/v1/regular-expressions
Idempotency-Key: 6b2e9f14-3c7a-4d51-8e02-9a4f1c7d3b58

{ "name": "Postal code", "pattern": "^[0-9]{5}$", "validationMessage": "Enter a 5-digit postal code.", "translations": { "gu": { "validationMessage": "પાંચ અંકનો પિન કોડ લખો." } } }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/regular-expressions/9

{
  "succeeded": true,
  "message": "Regular expression created successfully",
  "data": {
    "regularExpressionId": 9, "name": "Postal code", "description": null, "pattern": "^[0-9]{5}$",
    "validationMessage": "Enter a 5-digit postal code.",
    "translations": { "gu": { "validationMessage": "પાંચ અંકનો પિન કોડ લખો." } }, "lastUpdated": "2026-12-09T10:15:00Z"
  }
}
```

A pattern that does not compile:

```http
POST /api/v1/regular-expressions

{ "name": "Broken", "pattern": "^[0-9", "validationMessage": "Digits only." }
```

```http
HTTP/1.1 400 Bad Request

{
  "succeeded": false,
  "message": "Validation failed",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 400, "message": "Pattern: Pattern is not a valid regular expression." }]
}
```

Deleting an expression a survey question uses answers 409 with "Regular Expressions used by active Survey Templates can't be deleted." in the same envelope.

## Code Map

| Layer | File |
| --- | --- |
| Core | [RegularExpression.cs](../../src/GSS.Core/Entities/RegularExpression.cs), [IRegularExpressionRepository.cs](../../src/GSS.Core/Interfaces/IRegularExpressionRepository.cs), [SurveyUsage.cs](../../src/GSS.Core/Models/SurveyUsage.cs) |
| Business | [RegularExpressionService.cs](../../src/GSS.Business/Services/RegularExpressionService.cs), [IRegularExpressionService.cs](../../src/GSS.Business/Services/Interfaces/IRegularExpressionService.cs), DTOs ([RegularExpressionDto.cs](../../src/GSS.Business/DTOs/RegularExpressionDto.cs), [CreateRegularExpressionDto.cs](../../src/GSS.Business/DTOs/CreateRegularExpressionDto.cs), [UpdateRegularExpressionDto.cs](../../src/GSS.Business/DTOs/UpdateRegularExpressionDto.cs), [RegularExpressionTranslationDto.cs](../../src/GSS.Business/DTOs/RegularExpressionTranslationDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateRegularExpressionDtoValidator.cs](../../src/GSS.Business/Validators/CreateRegularExpressionDtoValidator.cs), [UpdateRegularExpressionDtoValidator.cs](../../src/GSS.Business/Validators/UpdateRegularExpressionDtoValidator.cs), [RegularExpressionTranslationsValidator.cs](../../src/GSS.Business/Validators/RegularExpressionTranslationsValidator.cs)), [RegularExpressionTranslations.cs](../../src/GSS.Business/Helpers/RegularExpressionTranslations.cs), [RegularExpressionMappingConfig.cs](../../src/GSS.Business/Mappings/RegularExpressionMappingConfig.cs), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs) (caller-scoped survey list), [SurveyAnswerPatterns.cs](../../src/GSS.Business/Helpers/SurveyAnswerPatterns.cs) (answer check) |
| Infrastructure | [RegularExpressionRepository.cs](../../src/GSS.Infrastructure/Repositories/RegularExpressionRepository.cs), registered in `DataAccessExtensions`; table created by [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql) |
| Api | [RegularExpressionController.cs](../../src/GSS.Api/Controllers/RegularExpressionController.cs), `ModuleCode.RegularExpressions` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, `RegularExpressionServiceTests`: create (new identity, translations stored as the JSON shape above, duplicate name 409); update (null translations keep them and `{}` clears them, null fields keep values); delete in use 409.
- Unit, `RegularExpressionDtoValidatorTests`: valid create, pattern that does not compile, missing required fields, too long, all-null update passes, a sent invalid pattern fails.
- Unit, `RegularExpressionTranslationsTests`: parsing the stored shape, unusable JSON as null, round trip, null versus `{}`, and the validator (unsupported language, blank or too long message).
- Unit, `RegularExpressionControllerTests`: `GET .../surveys` names only the caller's surveys, 404 for a missing expression, 403 without a scope.
- Unit, `MapsterConfigurationTests` compiles the strict mappings; `EntityServiceBaseTests` covers the shared update, delete and race paths.
- Integration (needs SQL Server): `TranslationColumnsIntegrationTests` writes and reads `LanguageMetadata`; `SurveyRepositoryIntegrationTests` covers the surveys-of-an-expression query (`SectionAndRegularExpressionUsages_CoverQuestionsOnLiveSurveysOnly`) and the delete guard skipping deleted surveys and removed questions (`DeleteGuards_CountOnlyQuestionsOnLiveSurveys`). The other repository queries have no integration test yet.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants; `RouteConstraintTests` the `{id:int:min(1)}` routes.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `Name WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The delete guard is not atomic**: a question validated with the expression between the check and the delete is not caught.
- **Deleted surveys keep their rows**: a deleted survey's validation links stay active but no longer count. Restoring a survey directly in the database could bring back a link to an expression deleted meanwhile.
- **A pattern change is not guarded**: it applies at once to published surveys; the API leaves the warning to the client.
- **Dialect**: the server checks the pattern and the answers with .NET; a browser checks answers with JavaScript, so a few constructs (lookbehind, named groups, inline options) can behave differently.
- **`varchar` text**: name, description and pattern keep only characters of the database's code page; a pattern with other Unicode characters is stored with `?` in their place.
- **Only Gujarati**: `SupportedLanguages` is `["gu"]`.
- **Legacy indexing**: `dbo.RegularExpression` has no index on `Name`, so the name lookup scans the (small) table; the delete guard seeks through `IX_SurveyTemplateRegularExpression_RegularExpressionId` (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).

## References

- [surveys-feature.md](surveys-feature.md) for attaching validations to survey questions
- [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md) for the answer save that checks the patterns
- [sections-feature.md](sections-feature.md) and [survey-types-feature.md](survey-types-feature.md) for the department-owned slices
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
