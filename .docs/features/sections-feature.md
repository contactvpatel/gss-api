# Sections Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.Section Columns](#dbosection-columns)
  - [Translations JSON](#translations-json)
  - [Other Features That Read dbo.Section](#other-features-that-read-dbosection)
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

A section groups the questions of a survey into named parts (for example "Venue" and "Food"), and is owned by one department. A section is a reusable library record: a survey places its questions in sections through `dbo.SurveyTemplate`, and the renderer can show one section per step. The resource is `api/v1/sections`.

The slice writes only `dbo.Section`. It reads `dbo.SurveyTemplate` and `dbo.Survey` to protect sections that surveys use: a section with active survey questions cannot be deleted, and a used section cannot move to another department.

## Data Model

The feature uses the existing `dbo.Section` table created by migration `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`); it adds no migration.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.Section` | Read and write | The resource itself: list, get, create, update, soft delete. |
| `dbo.SurveyTemplate` | Read only | One row per question on a survey, with the question's `SectionId`. Delete guard (an active row using the section), move guard and `GET /sections/{id}/surveys`. |
| `dbo.Survey` | Read only | Joined to `SurveyTemplate` for the move guard and `GET /sections/{id}/surveys`: the survey's name, department and published flag. |

MIS owns departments, so `Section.DepartmentId` and `Survey.DepartmentId` are MIS department IDs with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Section : "owns (DepartmentId, no FK)"
    MIS_DEPARTMENT ||--o{ Survey : "owns (DepartmentId, no FK)"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Section |o--o{ SurveyTemplate : "FK_SurveyTemplate_Section (nullable)"
    Section |o--o{ SurveyFieldRuleBranch : "FK_SurveyFieldRuleBranch_Section (nullable)"

    Section {
        int SectionId PK
        nvarchar_250 Name
        nvarchar_1000 Description "nullable"
        int DepartmentId "MIS department"
        nvarchar_max LanguageMetadata "translations JSON, nullable"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
    }
    SurveyTemplate {
        int SurveyTemplateId PK
        int SurveyId FK
        int QuestionId FK
        int SectionId FK "IX_SurveyTemplate_SectionId, nullable"
        int QuestionOrder
        bit IsDeleted
    }
    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int DepartmentId "MIS department"
        bit IsActive "published"
        bit IsDeleted
    }
    SurveyFieldRuleBranch {
        int SurveyFieldRuleBranchId PK
        varchar_20 BranchType
        int SectionId FK "IX_SurveyFieldRuleBranch_SectionId, nullable"
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter to sections are shown for the other tables.

- A question on a survey (`SurveyTemplate`) has at most one section; `SectionId` null means it is in no section. The survey's questions in question order form the section stretches the renderer draws.
- A field rule branch (`GSS-021`) shows, hides or goes to a section of its survey; see [surveys-feature.md](surveys-feature.md#branches-logic-and-branching).
- A section used on a survey must belong to the survey's department. The survey builder enforces it when it places questions in a section (below), and the [move guard](#update) keeps it true when the section changes department.

The foreign keys are real constraints, but rows are soft deleted (`IsDeleted = 1`), so they never fire on a delete. The "active child" rules are enforced by the service instead.

### dbo.Section Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SectionId` | `int identity` | Primary key (`PK_Section`, clustered). |
| `Name` | `nvarchar(250)` not null | Required. Unique among the active sections of one department, compared with the column's collation (case-insensitive under SQL Server's default collation). |
| `Description` | `nvarchar(1000)` null | Optional. |
| `DepartmentId` | `int` not null | Owning MIS department; no foreign key and no index. |
| `LanguageMetadata` | `nvarchar(max)` null | Translations as JSON (see [Translations JSON](#translations-json)); null when none were ever sent. |
| `IsDeleted` | `bit` not null | Soft delete flag. No default: the repository writes `0` on insert. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider` (the `getdate()` defaults are never used). `LastUpdated` is returned as `lastUpdated` (UTC) on every record for the grid. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`), never a posted field. |

`Section` maps `Id => SectionId`. The text columns are `nvarchar`, so names keep any Unicode character; batch columns declare `NVARCHAR(250)`, `NVARCHAR(1000)` and `NVARCHAR(MAX)`. `SchemaDesignIntegrationTests` lists the table among the known `datetime` tables of the copied schema.

### Translations JSON

`translations` on create, update and read is a map of language code to `{ name, description }`; `SectionTranslations` converts it to and from `LanguageMetadata`.

| Stored `LanguageMetadata` | API `translations` |
| --- | --- |
| `{"gu":{"Name":"સ્થળ","Description":"Seating"}}` | `{ "gu": { "name": "સ્થળ", "description": "Seating" } }` |
| `{"gu":{"Name":"સ્થળ","Description":""}}` | `{ "gu": { "name": "સ્થળ", "description": null } }` |
| `null`, `{}`, not JSON, not an object, or no language with a string `Name` | `null` |

Writes always store both fields, an empty description as `""`, because the GSS web app that shares this database reads that shape. On read, a language without a string `Name` is left out and unreadable JSON reads as no translations, so a bad stored value never fails a request. A survey shows the Gujarati name and description when a person switches it to Gujarati ([survey-render-feature.md](survey-render-feature.md)).

### Other Features That Read dbo.Section

| Reader | What it reads |
| --- | --- |
| `SurveyQuestionService` (add questions) | `IsInDepartmentsAsync(sectionId, [survey's department])`: a question can be put in a section only if the section is active and in the survey's department, else 400 "Section {id} does not exist in the Survey's Department." |
| `SurveyQuestionService` (save layout) | The survey department's active sections (`GetByDepartmentsAsync`): a layout row may name one of them or the section its questions already have, else 400. |
| `SurveyFieldRuleService` | Section names for branches (`FindByIdsAsync`, active only). |
| `SurveyRenderService` | Name, description and translations of the sections on the survey (`FindByIdsAsync`, active only). |
| `SurveyResultsService` | Section names for the results summary (`FindByIdsAsync`, active only). |
| `SurveyCloneService` | Nothing from `dbo.Section`: the copy keeps each question's `SectionId`, which stays valid because the copy keeps the department. |

`FindByIdsAsync` filters `IsDeleted = 0`, so these readers would drop a deleted section. The [delete guard](#delete) prevents that while a survey still has a question in the section.

## Endpoints

All routes are versioned (`api/v{version}/sections`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SECT`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /sections` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /sections/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `GET /sections/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /sections` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409, 422 |
| `PUT /sections/{id}` | Update | 204; null or omitted fields keep their value | 400, 403, 404, 409 |
| `DELETE /sections/{id}` | Delete | 204 (404 when already deleted) | 403, 404, 409 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: PATCH, batch create/update/delete and paging. `ISectionService` still inherits them from `IEntityService`, so a route can be added without a service change (the hooks below already handle batches).

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field.

| Field | Create (`CreateSectionDtoValidator`) | Update (`UpdateSectionDtoValidator`) |
| --- | --- | --- |
| `name` | Required, not blank, at most 250 characters | Checked only when sent: not blank, at most 250 characters |
| `description` | Optional, at most 1000 characters | Checked only when sent: at most 1000 characters (`""` clears it) |
| `departmentId` | Required, greater than 0 | Checked only when sent: greater than 0 |
| `translations` | Optional; checked by `SectionTranslationsValidator` when sent | As on create; omitted or null keeps the stored ones, `{}` removes them |

`SectionTranslationsValidator`: every key is a supported language (only `gu`), and each value has a non-blank `name` of at most 250 characters and a `description` of at most 1000. The lengths come from the column sizes (`NameMaxLength`, `DescriptionMaxLength`). Errors name the language: `Translations[gu].Name` for a field of one translation, `Translations[hi]` for an unsupported language or a null translation.

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SECT Create / Update / Delete?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Idempotency-Key (POST only)<br/>well-formed, not in progress, same body?"}
    D -- bad key --> R400a[400]
    D -- in progress --> R409a[409]
    D -- other body --> R422[422]
    D -- stored response --> REPLAY[Replay stored 201]
    D -- new key or none --> E{Body passes validator?}
    E -- no --> R400b[400 field errors]
    E -- yes --> F{"Department scope resolved<br/>(own + ASM granted)?"}
    F -- no --> R403b[403 Access denied]
    F -- yes --> G{"Section (PUT, DELETE) active and in a manageable department?<br/>Target departmentId (POST, PUT) a manageable one?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Service rules<br/>(EntityServiceBase hooks)"}
    H -- conflict --> R409b[409 Conflict]
    H -- ok --> I[(Write dbo.Section<br/>with audit stamps)]
    I --> OK[201 / 204]
```

The service hooks in `SectionService` run on every write path of `EntityServiceBase` (single and batch), so a future batch endpoint inherits them.

### Create

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `CreateSectionDtoValidator` | none | 400 |
| `departmentId` is a manageable department | Controller, against the scope | none | 404 "Department not found" |
| Name not repeated in the request for one department (case-insensitive) | `ValidateCreateAsync` | none | 409 "Section '{name}' appears more than once for this Department." |
| No active section of the department has the name | `ValidateCreateAsync` → `NameExistsAsync` | `Section` by `DepartmentId`, `Name`, `IsDeleted = 0` | 409 "Section '{name}' already exists for this Department." |

The service does not check that the department exists in MIS: MIS owns departments, and the controller accepts only the caller's own and granted ones. On success the repository inserts the row with `IsDeleted = 0`, `Created`/`LastUpdated` = now (UTC), `CreatedBy`/`LastUpdatedBy` = the caller and `LanguageMetadata` from `translations` (null when not sent), and returns 201 with the new `sectionId`. With an `Idempotency-Key`, the insert and the stored response commit together, and a retry with the same key and body replays the 201.

### Update

`PUT` sends any subset of `name`, `description`, `departmentId`, `translations`; a null or omitted field keeps the current value (Mapster `IgnoreNullValues`). Sending `departmentId` moves the section to another department.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid (sent fields only) | `UpdateSectionDtoValidator` | none | 400 |
| The section is active and in a manageable department | Controller → `IsInDepartmentsAsync` | `Section` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 |
| A new `departmentId`, if sent, is a manageable department | Controller, against the scope | none | 404 "Department not found" |
| The row exists and is active | `EntityServiceBase.UpdateAsync` | `GetByIdAsync` | 404 |
| **Move guard**: when `departmentId` changes, no active question of an active survey in another department than the new one uses the section | `ValidateUpdateAsync` → `SurveyUsages.WouldLeaveBehindAsync` | `SurveyTemplate` by `SectionId`, `IsDeleted = 0`, joined to `Survey`, `IsDeleted = 0`; only when the department changes | 409 "The Department of a Section that surveys use can't be changed." |
| **Unique name** on the values the row will have (new or current department, new or current name), ignoring the row itself | `ValidateUpdateAsync` → `NameExistsAsync` | `Section` by `DepartmentId`, `Name`, `IsDeleted = 0`, `SectionId <> @id` | 409 "Section '{name}' already exists for this Department." |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

A move that brings a section to its surveys' department is allowed (it repairs data), and so is any move of a section no active survey uses. A rename, or an update that sends the current department, reads no surveys. Name, description and translations of a used section can change freely; the surveys show the new values at once. The update writes `Name`, `Description`, `DepartmentId`, `LanguageMetadata`, `LastUpdated` and `LastUpdatedBy`; `Created`/`CreatedBy` never change.

`GET /sections/{id}/surveys` lets the UI lock the department picker and warn before a change: it names the surveys of the caller's manageable departments and only counts the others (`otherSurveyCount`), so surveys of departments the caller cannot see are never named. The API itself does not ask for confirmation.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The section is active and in a manageable department | Controller → `IsInDepartmentsAsync` | as for update | 404 (also when already deleted) |
| **Delete guard**: no question on a live survey is in the section | `ValidateDeleteAsync` → `FindIdsWithActiveSurveyTemplatesAsync` | `SurveyTemplate` by `SectionId`, `IsDeleted = 0`, join `Survey` `IsDeleted = 0` | 409 "Sections with active Survey Templates can't be deleted." |

The 409 message does not name the surveys; `GET /sections/{id}/surveys` lists them. Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`. A branch row (`SurveyFieldRuleBranch.SectionId`) needs no check of its own: a branch can only name a section that holds a question of its survey, which the guard already covers.

Deleting a survey leaves its `SurveyTemplate` rows active, so the guard joins the survey: a section whose only questions are on deleted surveys can be deleted. The guard and `GET /sections/{id}/surveys` count the same surveys, so a 409 always has a survey to show.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /sections` | Active sections (`IsDeleted = 0`) of the manageable departments, ordered by `SectionId`. An empty department list returns `[]` without a query. |
| `GET /sections/{id}` | 404 unless the section is active and in a manageable department. |
| `GET /sections/{id}/surveys` | 404 unless the section is active and in a manageable department. Lists the active surveys (`Survey.IsDeleted = 0`, published or not) with an active question in the section, once per survey, ordered by survey name then ID. |

The three reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write.

## Authorization and Department Scoping

The module code `SECT` (`ModuleCode.Sections`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| List, get, get surveys | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only sections of those departments.
- Get, get surveys, update and delete answer 404 for a section of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `departmentId` is sent, answer 404 for a department that is not one of the caller's.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.
- A request with an empty department list sees nothing and can change nothing.
- `GET api/v1/department-access/manageable-departments` returns the departments with `isGranted`, for the department picker and a "Granted" tag in the UI.

There is no division-wide listing: a caller never sees every department of its division.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Create with a Gujarati translation:

```http
POST /api/v1/sections
Idempotency-Key: 8d1c2b64-52a1-4e0a-b1c9-3f6d7a2e9b10

{ "name": "Venue", "description": "Seating and sound", "departmentId": 30, "translations": { "gu": { "name": "સ્થળ" } } }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/sections/12

{
  "succeeded": true,
  "message": "Section created successfully",
  "data": {
    "sectionId": 12, "name": "Venue", "description": "Seating and sound", "departmentId": 30,
    "translations": { "gu": { "name": "સ્થળ", "description": null } }, "lastUpdated": "2026-12-09T10:15:00Z"
  }
}
```

`LanguageMetadata` now holds `{"gu":{"Name":"સ્થળ","Description":""}}`.

Surveys using the section, one of them in a department the caller cannot manage:

```http
GET /api/v1/sections/12/surveys
```

```http
HTTP/1.1 200 OK

{
  "succeeded": true,
  "message": "Section surveys retrieved successfully",
  "data": { "surveys": [{ "surveyId": 7, "name": "Annual feedback", "isActive": true }], "otherSurveyCount": 1 }
}
```

Moving that section to department 41:

```http
PUT /api/v1/sections/12

{ "departmentId": 41 }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "The Department of a Section that surveys use can't be changed.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "The Department of a Section that surveys use can't be changed." }]
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [Section.cs](../../src/GSS.Core/Entities/Section.cs), [ISectionRepository.cs](../../src/GSS.Core/Interfaces/ISectionRepository.cs), [SurveyUsage.cs](../../src/GSS.Core/Models/SurveyUsage.cs) |
| Business | [SectionService.cs](../../src/GSS.Business/Services/SectionService.cs), [ISectionService.cs](../../src/GSS.Business/Services/Interfaces/ISectionService.cs), DTOs ([SectionDto.cs](../../src/GSS.Business/DTOs/SectionDto.cs), [CreateSectionDto.cs](../../src/GSS.Business/DTOs/CreateSectionDto.cs), [UpdateSectionDto.cs](../../src/GSS.Business/DTOs/UpdateSectionDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateSectionDtoValidator.cs](../../src/GSS.Business/Validators/CreateSectionDtoValidator.cs), [UpdateSectionDtoValidator.cs](../../src/GSS.Business/Validators/UpdateSectionDtoValidator.cs), [SectionTranslationsValidator.cs](../../src/GSS.Business/Validators/SectionTranslationsValidator.cs)), [SectionTranslations.cs](../../src/GSS.Business/Helpers/SectionTranslations.cs), [SectionMappingConfig.cs](../../src/GSS.Business/Mappings/SectionMappingConfig.cs), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs) (move guard and caller-scoped survey list, shared with other features) |
| Infrastructure | [SectionRepository.cs](../../src/GSS.Infrastructure/Repositories/SectionRepository.cs), registered in `DataAccessExtensions`; table created by [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql) |
| Api | [SectionController.cs](../../src/GSS.Api/Controllers/SectionController.cs), `ModuleCode.Sections` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, `SectionServiceTests`: create (new identity, translations stored as the JSON shape above, duplicate name 409); update (null translations keep them and `{}` clears them, null name checked in the new department excluding itself, null fields keep values, moving a used section 409, renaming a used section succeeds without reading surveys); delete with active survey templates 409; `GetSurveysAsync` names the caller's surveys and counts the rest; list mapping.
- Unit, `SectionTranslationsTests`: parsing the stored shape, a blank description as none, unusable JSON as null, round trip, null versus `{}`, and the validator (unsupported language, blank name, too long).
- Unit, `SectionControllerTests`: list scoped to the caller's departments, invalid caller 403, another department's section 404 (get, surveys), create in another department 404 without creating, create in a granted department, moving to another department 404 without updating.
- Unit, `MapsterConfigurationTests` compiles the strict mappings; `EntityServiceBaseTests` covers the shared update, delete and race paths.
- Integration (needs SQL Server): `TranslationColumnsIntegrationTests` writes and reads `LanguageMetadata`; `SurveyRepositoryIntegrationTests` covers the surveys-of-a-section query (`SectionAndRegularExpressionUsages_CoverQuestionsOnLiveSurveysOnly`) and the delete guard skipping deleted surveys (`DeleteGuards_CountOnlyQuestionsOnLiveSurveys`). The other repository queries have no integration test yet.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants; `RouteConstraintTests` the `{id:int:min(1)}` routes.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(DepartmentId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The delete guard is not atomic**: a question placed in the section between the check and the delete is not caught.
- **The move guard is not atomic**: a survey that starts using the section between the check and the write is not caught.
- **Deleted surveys keep their rows**: a deleted survey's `SurveyTemplate` and branch rows stay active but no longer count. Restoring a survey directly in the database could bring back a reference to a section deleted meanwhile.
- **Only Gujarati**: `SupportedLanguages` is `["gu"]`; another language needs a code change in `SectionTranslations` and the renderer.
- **Legacy indexing**: `dbo.Section` has no index on `DepartmentId`, so the list and the scope check scan the table; add one with a migration if the table grows (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)). The guards seek through `IX_SurveyTemplate_SectionId`.

## References

- [surveys-feature.md](surveys-feature.md) for placing questions in sections, the layout and branches
- [survey-render-feature.md](survey-render-feature.md) for how sections and their translations are shown
- [survey-types-feature.md](survey-types-feature.md) for the department-owned slice this follows
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
