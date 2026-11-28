# Responses Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Differences from the Legacy MVC Controller](#differences-from-the-legacy-mvc-controller)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A response is an answer option text (for example `Yes`) owned by one department and reusable across questions. This slice replaces `ResponseController` of the legacy MVC app with a REST resource at `api/v1/responses`. It follows the same conventions as the section slice ([sections-feature.md](sections-feature.md)) and the translation handling of the question slice ([questions-feature.md](questions-feature.md)).

## Data Model

The feature uses the existing `dbo.Response` table (migration `GSS-002`); it adds no migration.

| Column | Type | Notes |
| --- | --- | --- |
| `ResponseId` | `int identity` | Primary key. |
| `Name` | `nvarchar(512)` | Required. Unique among the active responses of one department, compared case-insensitively. |
| `DepartmentId` | `int` | Owning MIS department; no foreign key (MIS is external). |
| `LanguageMetadata` | `nvarchar(max)` | Translations as legacy JSON, e.g. `{"gu":{"Name":"..."}}`; null when none. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | audit columns | Soft delete and audit stamps, written by the repository base. `LastUpdated` is also returned as `lastUpdated` (UTC) for the grid. |

`Response` maps `Id => ResponseId`. The batch column for `LanguageMetadata` declares `NVARCHAR(MAX)`, the one for `Name` `NVARCHAR(512)`.

`dbo.QuestionResponse` links a response to a question; this feature only reads it, with `dbo.SurveyTemplate`, `dbo.Survey` and the collected answers, to find which surveys use a response.

## Endpoints

All routes are versioned (`api/v{version}/responses`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `RES`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /responses` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /responses/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /responses` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409 |
| `GET /responses/{id}/surveys` | View | 200 with `surveys` (`surveyId`, `name`, `isActive`) and `otherSurveyCount`; `[ClientCache]` | 403, 404 |
| `PUT /responses/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `DELETE /responses/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

Not exposed: PATCH, batch create/update/delete and paging; `IResponseService` still inherits them from `IEntityService`.

## Business Rules

Enforced in `ResponseService` through the `EntityServiceBase` hooks, so every write path runs them:

- **Unique name** (create, update): no other active response of the same department has the text, else 409. On update the rule runs on the values the row will have (a null field keeps the current value) and ignores the row itself.
- **Used by surveys**: collected answers store a response's ID, and the legacy exports read `dbo.Response.Name` by that ID, so a new text would rewrite what was already answered. A non-deleted survey uses a response when
  - one of its survey questions (not deleted) offers the response now, or
  - it has collected answers to a question that offered the response, even if the link or the survey question has since been removed. Answers are matched by question, not by response, because a multiple-choice answer stores its response IDs as text; the rule can therefore also hold a response that no answer picked.
- **Name and department of a used response** (update): neither can change (409). The comparison is exact, so a change of case or spacing counts. Sending the stored value is not a change. Translations can still be added, changed or removed: the legacy exports do not read them.
- **Delete guard**: a response linked to an active question (a non-deleted `dbo.QuestionResponse` row whose `dbo.Question` is not deleted) cannot be deleted, else 409, and neither can one that surveys use (the exports show the ID of a deleted response instead of its text). One query each covers a batch.
- **Surveys listing**: `GET /responses/{id}/surveys` names the surveys of the caller's manageable departments and only counts the others. Callers use it to show why a response is locked.
- **Validation** (`CreateResponseDtoValidator`, `UpdateResponseDtoValidator`): `Name` required up to 512 characters, `DepartmentId > 0`. On update each field is checked only when present.
- **Translations** (`translations` on create, update and read): a map of language code to `{ name }`. Only `gu` is supported, `name` is required up to 512 characters. The API stores the legacy JSON shape, so the legacy app still reads it. On update, omitted or null keeps the stored translations and `{}` removes them. Unreadable stored JSON reads as no translations.

The service does not check that the department exists: MIS owns departments, so the controller only accepts the caller's departments (below).

## Authorization and Department Scoping

The module code `RES` (`ModuleCode.Responses`) is a placeholder; confirm it in ASM before deploying. Scoping is identical to sections: callers work in their manageable departments (own plus ASM-granted, see [asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)); another department's response answers 404, the same as a missing ID, and a department outside the caller's answers 404 on create and move. The module permission still decides whether the caller may view, create, update or delete.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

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
  "data": { "responseId": 12, "name": "Yes", "departmentId": 30, "translations": { "gu": { "name": "હા" } }, "lastUpdated": "2026-11-24T10:00:00Z" }
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [Response.cs](../../src/GSS.Core/Entities/Response.cs), [IResponseRepository.cs](../../src/GSS.Core/Interfaces/IResponseRepository.cs) |
| Business | [ResponseService.cs](../../src/GSS.Business/Services/ResponseService.cs), [IResponseService.cs](../../src/GSS.Business/Services/Interfaces/IResponseService.cs), [DTOs](../../src/GSS.Business/DTOs/ResponseDto.cs), [validators](../../src/GSS.Business/Validators/CreateResponseDtoValidator.cs), [ResponseTranslations.cs](../../src/GSS.Business/Helpers/ResponseTranslations.cs), [ResponseMappingConfig.cs](../../src/GSS.Business/Mappings/ResponseMappingConfig.cs) |
| Infrastructure | [ResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/ResponseRepository.cs), registered in `DataAccessExtensions` |
| Api | [ResponseController.cs](../../src/GSS.Api/Controllers/ResponseController.cs), `ModuleCode.Responses` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` (session department or all departments of the division) | `GET /responses`, scoped by the caller's departments |
| `Editor(id)` GET (form plus the department dropdown) | `GET /responses/{id}`; departments come from MIS, not this API |
| `Editor` POST (create when id is 0, else update) | Separate `POST` and `PUT`; the audit user is the authenticated user, not a posted field |
| `Delete` returning `ok` / `error` text | `DELETE` with 204, 404 or 409; refuses a response used by an active question (the legacy action had no guard) |
| `Validate` returning `ok` / `error` text | Duplicate-name check runs inside create and update (409) |
| Create needed both Create and Update rights | Each action needs only its own permission |
| Writes could target any department | Writes are scoped to the caller's departments |

## Testing

- Unit: `ResponseServiceTests` (rules, survey lock, delete guard), `ResponseTranslationsTests` (JSON shape and validator) and `ResponseControllerTests` (department scoping and result mapping); `MapsterConfigurationTests` compiles the strict mappings.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants.
- Integration: `ResponseSurveyUsages_CoverOfferedResponses_AndOnesWithCollectedAnswers` in `SurveyRepositoryIntegrationTests` covers the usage query; the other reads have no integration test.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service; two concurrent creates can both pass.
- **The guards are not atomic**: a question linked, or put on a survey, between the check and the write is not caught.
- **The legacy app has no such lock**: it can still rename a response that surveys use.
- **Unlinking is not guarded**: a response can still be taken off a question that surveys use (the question-responses slice); the response stays locked once that question has answers.
- **`dbo.Response` has no index on `DepartmentId`** (legacy table); add one with a migration if the table grows (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).
- **Single-checkbox options are created by the question slice**: creating a `Single Checkbox` question adds `Checked` and `Unchecked` responses through the repository, not through this service, so the unique-name rule is applied there by reusing an existing active response of that name.

## References

- [sections-feature.md](sections-feature.md) for the sibling slice this follows
- [questions-feature.md](questions-feature.md) for the translation format and the responses a question links to
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
