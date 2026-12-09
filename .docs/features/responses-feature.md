# Responses Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.Response Columns](#dboresponse-columns)
  - [Translations JSON](#translations-json)
  - [Other Features That Read dbo.Response](#other-features-that-read-dboresponse)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [When a Survey Uses a Response](#when-a-survey-uses-a-response)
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

A response is an answer option text (for example `Yes`) owned by one department and reusable across the questions of that department. A question offers responses through `dbo.QuestionResponse` ([question-responses-feature.md](question-responses-feature.md)); a collected answer stores the ID of the response that was picked. The resource is `api/v1/responses`.

The slice writes only `dbo.Response`. It reads `dbo.QuestionResponse` and `dbo.Question` to protect responses that active questions offer, and `dbo.SurveyTemplate`, `dbo.Survey`, `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` to protect responses that surveys use. It adds no migration: every table comes from `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`).

## Data Model

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.Response` | Read and write | The resource itself: list, get, create, update, soft delete. |
| `dbo.QuestionResponse` | Read only | Links a response to a question. The first delete guard, and the path from a response to the surveys that use it. Written by [question-responses-feature.md](question-responses-feature.md). |
| `dbo.Question` | Read only | Joined by the first delete guard: only a link to a non-deleted question blocks a delete. |
| `dbo.SurveyTemplate` | Read only | One row per question on a survey; the path from a question to its surveys. |
| `dbo.Survey` | Read only | Name, department, published flag and deleted flag of the surveys that use a response. |
| `dbo.SurveyResponse`, `dbo.SurveyResponseAnswer` | Read only | Collected answers: a survey that has answers to a question that offered the response still uses the response after the option was removed. |

MIS owns departments, so `Response.DepartmentId` and `Survey.DepartmentId` are MIS department IDs with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Response : "owns (DepartmentId, no FK)"
    MIS_DEPARTMENT ||--o{ Question : "owns (DepartmentId, no FK)"
    Response ||--o{ QuestionResponse : "FK_QuestionResponse_Response"
    Question ||--o{ QuestionResponse : "FK_QuestionResponse_Question"
    Question ||--o{ SurveyTemplate : "FK_SurveyTemplate_Question"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    SurveyResponse ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_SurveyResponse"
    Question ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_Question"
    Response |o--o{ SurveyResponseAnswer : "ResponseId or IDs in Value (no FK)"
    Response |o--o{ SurveyFieldRuleCondition : "FK_SurveyFieldRuleCondition_Response"
    Response |o--o{ SurveyFieldRuleEffect : "FK_SurveyFieldRuleEffect_Response"

    Response {
        int ResponseId PK
        nvarchar_512 Name "the option text"
        int DepartmentId "MIS department"
        nvarchar_max LanguageMetadata "translations JSON, nullable"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
    }
    QuestionResponse {
        int QuestionResponseId PK
        int QuestionId FK "IX_QuestionResponse_QuestionId"
        int ResponseId FK "IX_QuestionResponse_ResponseId"
        int DisplayOrder
        bit IsDeleted
    }
    Question {
        int QuestionId PK
        nvarchar_512 Name
        int DepartmentId "MIS department"
        bit IsDeleted
    }
    SurveyTemplate {
        int SurveyTemplateId PK
        int SurveyId FK
        int QuestionId FK "IX_SurveyTemplate_QuestionId"
        bit IsDeleted
    }
    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int DepartmentId "MIS department"
        bit IsActive "published"
        bit IsDeleted
    }
    SurveyResponse {
        int SurveyResponseId PK
        int SurveyId FK
        bit IsDeleted
    }
    SurveyResponseAnswer {
        int SurveyResponseAnswerId PK
        int SurveyResponseId FK
        int QuestionId FK "IX_SurveyResponseAnswer_QuestionId"
        int ResponseId "nullable, no FK, no index"
        nvarchar_max Value "multiple choice: IDs as text"
        bit IsDeleted
    }
    SurveyFieldRuleCondition {
        int SurveyFieldRuleConditionId PK
        int ResponseId FK "nullable, IX_SurveyFieldRuleCondition_ResponseId"
    }
    SurveyFieldRuleEffect {
        int SurveyFieldRuleEffectId PK
        int ResponseId FK "nullable, IX_SurveyFieldRuleEffect_ResponseId (GSS-022)"
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter to responses are shown for the other tables.

- A question offers only active responses of its own department; [question-responses-feature.md](question-responses-feature.md) checks that on every write.
- A collected answer refers to a response in one of two ways: a single choice stores it in `SurveyResponseAnswer.ResponseId`, while a multiple choice stores the picked IDs as text in `Value`. Neither is a foreign key, so the "used by surveys" rule matches answers by question, not by response (see [When a Survey Uses a Response](#when-a-survey-uses-a-response)).
- Field rule conditions and effects (`SetValue`) may name a response. They can only pick an active option of a question on the survey, so the guards below already protect it while the rule's survey is live.

The foreign keys are real constraints, but rows are soft deleted (`IsDeleted = 1`), so they never fire on a delete. The "in use" rules are enforced by the service instead.

### dbo.Response Columns

| Column | Type | Notes |
| --- | --- | --- |
| `ResponseId` | `int identity` | Primary key (`PK_Response`, clustered). The table has no other index. |
| `Name` | `nvarchar(512)` not null | The option text. Required. Unique among the active responses of one department, compared with the column's collation (case-insensitive under SQL Server's default collation). |
| `DepartmentId` | `int` not null | Owning MIS department; no foreign key and no index. |
| `LanguageMetadata` | `nvarchar(max)` null | Translations as JSON (see [Translations JSON](#translations-json)). |
| `IsDeleted` | `bit` not null | Soft delete flag. No default: the repository writes `0` on insert. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider` (the `getdate()` defaults are never used). `LastUpdated` is returned as `lastUpdated` (UTC) on every record for the grid. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`), never a posted field. |

`Response` maps `Id => ResponseId`. Batch columns declare `NVARCHAR(512)` for `Name` and `NVARCHAR(MAX)` for `LanguageMetadata`. `SchemaDesignIntegrationTests` lists the table among the known `datetime` tables of the copied schema.

### Translations JSON

`translations` is a map of language code to `{ name }`; `ResponseTranslations` converts it to and from `LanguageMetadata`.

| Stored `LanguageMetadata` | API `translations` |
| --- | --- |
| `{"gu":{"Name":"હા"}}` | `{ "gu": { "name": "હા" } }` |
| `null`, `{}`, not JSON, not an object, or no language with a string `Name` | `null` |

Writes store the shape that the GSS web app that shares this database reads. Unreadable stored JSON reads as no translations, so a bad stored value never fails a request. The renderer shows the Gujarati text when a person switches a survey to Gujarati ([survey-render-feature.md](survey-render-feature.md)).

On update, omitted or null `translations` keeps the stored value (Mapster `IgnoreNullValues`), and `{}` stores `{}`, which reads back as `null`.

### Other Features That Read dbo.Response

| Reader | What it reads |
| --- | --- |
| Questions (`QuestionService`, Single Checkbox) | Looks up the department's active `Checked` and `Unchecked` responses by exact name (`FindByNameAsync`, lowest ID) and inserts them through the repository when missing, without this slice's rules ([questions-feature.md](questions-feature.md#create)). |
| Question responses (`QuestionResponseService`) | The active responses of the question's department (`GetByDepartmentsAsync`): only those can be linked, and only those are listed with their names. |
| Survey builder, render, progress and field rules (`SurveyTemplateRepository.GetQuestionOptionsAsync`) | The active options of the survey's questions, with name, display order and translations. A deleted response is no longer offered. |
| Field rule names (`SurveyFieldRuleService`, `FindByIdsAsync`) | Names of the responses a condition or effect names; active only, so a deleted one shows an empty `responseName`. |
| Results and exports (`SurveyResultsRepository`, `SurveyResponseExportRepository.GetOptionNamesAsync`) | Names of the picked options, **deleted ones included**, so this API's own reports never lose a label. |
| Reports of the GSS web app that shares this database (`dbo.GetResponseValue` and the data and data-dump procedures such as `SurveyData` and `SurveyDataDump`, from `GSS-003`/`GSS-004`) | Read `Name` by ID, mostly joining `IsDeleted = 0`, and print the ID when no active row matches. That is why a response surveys use can be neither deleted nor renamed. |

## Endpoints

All routes are versioned (`api/v{version}/responses`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `RES`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /responses` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /responses/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `GET /responses/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /responses` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409, 422 |
| `PUT /responses/{id}` | Update | 204; null or omitted fields keep their value | 400, 403, 404, 409 |
| `DELETE /responses/{id}` | Delete | 204 (404 when already deleted) | 403, 404, 409 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: PATCH, batch create/update/delete and paging; `IResponseService` still inherits them from `IEntityService`, and the hooks below run on those paths too.

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field, written `"{Field}: {message}"`.

| Field | Create (`CreateResponseDtoValidator`) | Update (`UpdateResponseDtoValidator`) |
| --- | --- | --- |
| `name` | Required, not blank ("Name is required."), at most 512 characters ("Name must be at most 512 characters.") | Checked only when sent: not blank ("Name cannot be empty or whitespace if provided."), at most 512 characters |
| `departmentId` | Greater than 0 ("Department is required.") | Checked only when sent: greater than 0 ("Department must be a valid ID.") |
| `translations` | Optional; `ResponseTranslationsValidator` when sent | As on create; omitted or null keeps the stored ones, `{}` removes them |

`ResponseTranslationsValidator`: every key is a supported language ("Translations support only these languages: gu."), and each value has a non-blank `name` ("Translation Name is required.") of at most 512 characters ("Translation Name must be at most 512 characters."). Errors name the language: `Translations[gu].Name` for a field of one translation, `Translations[hi]` for an unsupported language or a null translation.

Every string of the request arrives trimmed ([validation-filter.md](../architecture/validation-filter.md)), so `"Yes "` is stored and checked for duplicates as `"Yes"`, and a blank name is rejected.

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has RES Create / Update / Delete?"}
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
    F -- yes --> G{"Response (PUT, DELETE) active and in a manageable department?<br/>Target departmentId (POST, PUT) a manageable one?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Service rules<br/>(EntityServiceBase hooks)"}
    H -- conflict --> R409b[409 Conflict]
    H -- ok --> I[("Write dbo.Response")]
    I --> OK[201 / 204]
```

The service hooks in `ResponseService` run on every write path of `EntityServiceBase` (single and batch), so a future batch endpoint inherits them. No hook returns 400: every rule failure is a 409.

### When a Survey Uses a Response

`ResponseRepository.GetSurveyUsagesAsync` decides it; the update guard, the second delete check and `GET /responses/{id}/surveys` all use it. A **non-deleted** survey uses a response when a `QuestionResponse` row links the response to a question that has a `SurveyTemplate` row on the survey, and either:

- both rows are active (`IsDeleted = 0`): the survey offers the response now; or
- the survey has collected answers to that question (an active `SurveyResponseAnswer` of an active `SurveyResponse` of the survey), whatever the state of the two rows: the option or the survey question was removed after answers came in.

Answers are matched by question, not by response, because a multiple-choice answer keeps its response IDs as text in `Value`. So a response that no answer picked can still count as used, as long as the survey has answers to a question that offered it. A survey reached through several questions is listed once (`DISTINCT`). The query seeks through `IX_QuestionResponse_ResponseId`, `IX_SurveyTemplate_QuestionId` and `IX_SurveyResponseAnswer_QuestionId`.

### Create

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `CreateResponseDtoValidator` | none | 400 |
| `departmentId` is a manageable department | Controller, against the scope | none | 404 "Department not found" |
| (department, name) not repeated in the request (case-insensitive) | `ValidateCreateAsync` | none | 409 "Response '{name}' appears more than once for this Department." (batch paths only) |
| No active response of the department has the name | `ValidateCreateAsync` → `NameExistsAsync` | `Response` by `DepartmentId`, `Name`, `IsDeleted = 0` | 409 "Response '{name}' already exists for this Department." |

The service does not check that the department exists in MIS: MIS owns departments, and the controller accepts only the caller's own and granted ones. On success the repository inserts the row (`IsDeleted = 0`, audit stamps, `LanguageMetadata` from the request, null when not sent) and returns 201 with the new `responseId`. Under `[Idempotent]` the insert and the stored response commit together.

### Update

`PUT` sends any subset of `name`, `departmentId` and `translations`; a null or omitted field keeps the current value.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid (sent fields only) | `UpdateResponseDtoValidator` | none | 400 |
| The response is active and in a manageable department | Controller → `IsInDepartmentsAsync` | `Response` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 |
| A new `departmentId`, if sent, is a manageable department | Controller, against the scope | none | 404 "Department not found" |
| The row exists and is active | `EntityServiceBase.UpdateAsync` | `GetByIdAsync` | 404 |
| **Survey lock**: when `name` or `departmentId` changes, [no survey uses](#when-a-survey-uses-a-response) the response | `ValidateUpdateAsync` → `GetSurveyUsagesAsync` | only when one of the two changes | 409 "The name and Department of a Response used by Surveys can't be changed." |
| **Offered by a question**: when `departmentId` changes, no active `QuestionResponse` row links it to a non-deleted question | `ValidateUpdateAsync` → `FindIdsWithActiveQuestionsAsync` | only when the department changes | 409 "The Department of a Response that active Questions offer can't be changed." |
| **Unique name** on the values the row will have (new or current department and name), ignoring the row itself | `ValidateUpdateAsync` → `NameExistsAsync` | `Response` by `DepartmentId`, `Name`, `IsDeleted = 0`, `ResponseId <> @id` | 409 "Response '{name}' already exists for this Department." |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

- The lock compares the name exactly (ordinal), so a change of case or spacing counts as a change. Sending the stored name or department is not a change and reads no surveys.
- Translations of a used response can be added, changed or removed: the GSS web app's reports read only `Name`.
- A question offers only responses of its own department, so a response that an active question offers can't move; take it off those questions first ([question-responses-feature.md](question-responses-feature.md)). Renaming it is allowed while no survey uses it.
- A client calls `GET /responses/{id}/surveys` first to lock the name and department fields; the API itself does not ask for confirmation.

The update writes `Name`, `DepartmentId`, `LanguageMetadata`, `LastUpdated` and `LastUpdatedBy`.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The response is active and in a manageable department | Controller → `IsInDepartmentsAsync` | as for update | 404 (also when already deleted) |
| **Offered by a question**: no active `QuestionResponse` row links it to a non-deleted question | `ValidateDeleteAsync` → `FindIdsWithActiveQuestionsAsync` | `QuestionResponse` by `ResponseId`, `IsDeleted = 0`, join `Question` `IsDeleted = 0` | 409 "Responses used by active Questions can't be deleted." |
| **Used by surveys**: [no non-deleted survey uses it](#when-a-survey-uses-a-response) | `ValidateDeleteAsync` → `GetSurveyUsagesAsync` | as above | 409 "Responses used by Surveys can't be deleted." |

The 409 messages do not name the questions or surveys; `GET /responses/{id}/surveys` lists the surveys, and [question responses](question-responses-feature.md) shows which questions offer it. Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`. Each check is one query for the whole batch.

The second check matters once the option is gone: a question that surveys use keeps its options, but after the option was removed from a question no survey uses any more, answers collected earlier still point at the response.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /responses` | Active responses (`IsDeleted = 0`) of the manageable departments, ordered by `ResponseId`. An empty department list returns `[]` without a query. |
| `GET /responses/{id}` | 404 unless the response is active and in a manageable department. |
| `GET /responses/{id}/surveys` | 404 unless the response is active and in a manageable department. Lists the surveys that [use it](#when-a-survey-uses-a-response), once per survey, ordered by survey name then ID; those of the caller's manageable departments are named, the rest only counted (`otherSurveyCount`). |

The three reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write.

## Authorization and Department Scoping

The module code `RES` (`ModuleCode.Responses`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| List, get, get surveys | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only responses of those departments.
- Get, get surveys, update and delete answer 404 for a response of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `departmentId` is sent, answer 404 for a department that is not one of the caller's.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.
- A request with an empty department list sees nothing and can change nothing.

There is no division-wide listing: a caller never sees every department of its division.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Create a response with a Gujarati translation:

```http
POST /api/v1/responses
Idempotency-Key: 3f7c1e52-8a14-4d0b-9c65-2b1e7d4a6f90

{ "name": "Yes", "departmentId": 30, "translations": { "gu": { "name": "હા" } } }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/responses/12

{
  "succeeded": true,
  "message": "Response created successfully",
  "data": { "responseId": 12, "name": "Yes", "departmentId": 30, "translations": { "gu": { "name": "હા" } }, "lastUpdated": "2026-12-09T10:00:00Z" }
}
```

`LanguageMetadata` now holds `{"gu":{"Name":"હા"}}`.

Renaming a response that a survey uses:

```http
PUT /api/v1/responses/12

{ "name": "YES" }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "The name and Department of a Response used by Surveys can't be changed.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "The name and Department of a Response used by Surveys can't be changed." }]
}
```

Sending `{ "translations": { "gu": { "name": "હાં" } } }` instead succeeds with 204, because translations stay open.

## Code Map

| Layer | File |
| --- | --- |
| Core | [Response.cs](../../src/GSS.Core/Entities/Response.cs), [IResponseRepository.cs](../../src/GSS.Core/Interfaces/IResponseRepository.cs), [SurveyUsage.cs](../../src/GSS.Core/Models/SurveyUsage.cs) |
| Business | [ResponseService.cs](../../src/GSS.Business/Services/ResponseService.cs), [IResponseService.cs](../../src/GSS.Business/Services/Interfaces/IResponseService.cs), DTOs ([ResponseDto.cs](../../src/GSS.Business/DTOs/ResponseDto.cs), [CreateResponseDto.cs](../../src/GSS.Business/DTOs/CreateResponseDto.cs), [UpdateResponseDto.cs](../../src/GSS.Business/DTOs/UpdateResponseDto.cs), [ResponseTranslationDto.cs](../../src/GSS.Business/DTOs/ResponseTranslationDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateResponseDtoValidator.cs](../../src/GSS.Business/Validators/CreateResponseDtoValidator.cs), [UpdateResponseDtoValidator.cs](../../src/GSS.Business/Validators/UpdateResponseDtoValidator.cs), [ResponseTranslationsValidator.cs](../../src/GSS.Business/Validators/ResponseTranslationsValidator.cs)), [ResponseTranslations.cs](../../src/GSS.Business/Helpers/ResponseTranslations.cs), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs), [ResponseMappingConfig.cs](../../src/GSS.Business/Mappings/ResponseMappingConfig.cs) |
| Infrastructure | [ResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/ResponseRepository.cs), registered in `DataAccessExtensions`; migration [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql) |
| Api | [ResponseController.cs](../../src/GSS.Api/Controllers/ResponseController.cs), `ModuleCode.Responses` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, `ResponseServiceTests`: create (new identity, duplicate name 409); update (a null name checks the current name in the new department excluding the row itself, null fields keep values, a new name or department for a used response 409, translations of a used response saved, a new name for an unused response saved, a move of a response that active questions offer 409, a rename of one saved); delete (offered by an active question 409, used by surveys 409 even when no question offers it any more); surveys list names the caller's and counts the rest; list maps the repository rows.
- Unit, `ResponseControllerTests`: list scoped to the caller's departments, invalid caller 403, another department's response 404 (get, surveys), surveys named for the caller's departments, create in another department 404 without creating, create in a granted department, moving to another department 404 without updating.
- Unit, `ResponseTranslationsTests`: the stored shape, unusable JSON as null, round trip, null versus `{}`, and the validator (unsupported language, blank or long text).
- Unit, `MapsterConfigurationTests` compiles the strict mappings; `EntityServiceBaseTests` covers the shared update, delete and race paths.
- Architecture: `RepositorySqlTests` checks the repository builds SQL from constants; `RouteConstraintTests` the `{id:int:min(1)}` routes.
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests.ResponseSurveyUsages_CoverOfferedResponses_AndOnesWithCollectedAnswers` covers the usage query (offered now, removed after answers came in, removed with nothing or only a deleted answer collected). The other repository queries have no integration test yet.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(DepartmentId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The guards are not atomic**: a link, a survey question or an answer created between a check and the write is not caught.
- **The GSS web app does not enforce the lock**: the GSS web app that shares this database can still rename or delete a response that surveys use.
- **Links written before the move guard**: a response moved while a question still offered it (before this guard, or by the GSS web app) keeps that link. The [question responses](question-responses-feature.md) reads leave it out, and the question's next `PUT` drops it, but a survey that places the question still offers it until then.
- **Answers of deleted surveys do not count**: a response whose only answers belong to deleted surveys can be renamed, moved or deleted once no active question offers it.
- **Single Checkbox responses skip these rules**: the [questions](questions-feature.md) slice creates `Checked` and `Unchecked` through the repository. It reuses an existing active response of that exact name, but two creates at once in a department without them can each insert one.
- **Only Gujarati** translations: `SupportedLanguages` is `["gu"]`.
- **Legacy indexing**: `dbo.Response` has no index on `DepartmentId`, so the list, the scope check and the duplicate lookup scan the table, and `SurveyResponseAnswer.ResponseId` has no index (the usage query does not need one); see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md).

## References

- [questions-feature.md](questions-feature.md) for the questions that offer responses and the Single Checkbox options
- [question-responses-feature.md](question-responses-feature.md) for linking and ordering a question's options
- [survey-render-feature.md](survey-render-feature.md) for how options and their translations are shown
- [survey-results-feature.md](survey-results-feature.md) and [survey-response-export-feature.md](survey-response-export-feature.md) for the reports that print option names
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
