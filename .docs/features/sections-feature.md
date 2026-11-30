# Sections Feature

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

A section groups the questions of a survey template and is owned by one department. This slice replaces `SectionController` of the legacy MVC app with a REST resource at `api/v1/sections`. It follows the same conventions as the survey-type slice ([survey-types-feature.md](survey-types-feature.md)).

## Data Model

The feature uses the existing `dbo.Section` table (migration `GSS-002`); it adds no migration.

| Column | Type | Notes |
| --- | --- | --- |
| `SectionId` | `int identity` | Primary key. |
| `Name` | `nvarchar(250)` | Required. Unique among the active sections of one department, compared case-insensitively. |
| `Description` | `nvarchar(1000)` | Optional (null allowed). |
| `DepartmentId` | `int` | Owning MIS department; no foreign key (MIS is external). |
| `LanguageMetadata` | `nvarchar(max)` | Translations as legacy JSON, `{"gu":{"Name":"...","Description":"..."}}`; null when none. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | audit columns | Soft delete and audit stamps, written by the repository base. `LastUpdated` is also returned as `lastUpdated` (UTC) on every record for the grid. |

`Section` maps `Id => SectionId`. Batch columns declare `NVARCHAR(250)`, `NVARCHAR(1000)` and `NVARCHAR(MAX)`.

## Endpoints

All routes are versioned (`api/v{version}/sections`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `SECT`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /sections` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /sections/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /sections` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409 |
| `PUT /sections/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `GET /sections/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `DELETE /sections/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

Not exposed: PATCH, batch create/update/delete and paging; `ISectionService` still inherits them from `IEntityService`.

## Business Rules

Enforced in `SectionService` through the `EntityServiceBase` hooks, so every write path runs them:

- **Unique name** (create, update): no other active section of the same department has the name, else 409. On update the rule runs on the values the row will have (a null field keeps the current value) and ignores the row itself.
- **Delete guard**: a section with a non-deleted `dbo.SurveyTemplate` row cannot be deleted, else 409 naming the IDs.
- **Department of a used section** (update): a section with a question on a non-deleted survey cannot move to a department other than the survey's (409). Name, description and translations can still change; the surveys show the new values at once.
- **Surveys using a section**: `GET /sections/{id}/surveys` names, by survey name, those surveys of the caller's manageable departments and only counts the others. A client calls it to lock the department and to warn before a change. The API itself does not ask for confirmation.
- **Validation** (`CreateSectionDtoValidator`, `UpdateSectionDtoValidator`): `Name` required up to 250 characters, `Description` up to 1000, `DepartmentId > 0`. On update each field is checked only when present.
- **Translations** (`translations` on create, update and read): a map of language code to `{ name, description }`. Only `gu`; `name` required up to 250 characters, `description` optional up to 1000. Stored in the legacy shape (both fields always written, an empty description as `""`), so the legacy app still reads it. On update, omitted or null keeps the stored translations and `{}` removes them. Unreadable stored JSON reads as no translations. A survey shows the Gujarati name and description when a person switches it to Gujarati ([survey-render-feature.md](survey-render-feature.md)).

The service does not check that the department exists: MIS owns departments, so the controller only accepts the caller's own departments (below).

## Authorization and Department Scoping

The module code `SECT` (`ModuleCode.Sections`) is the legacy app code; confirm it in ASM before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result (`ICallerValidator`).

Callers work only inside their **manageable departments**: the departments of their `x-app-department-id` header plus the departments ASM shares with their position (department access, see [asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only sections of those departments.
- Get, update and delete answer 404 for a section of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `departmentId` is sent, answer 404 for a department that is not one of the caller's.
- A request with an empty department list sees nothing and can change nothing.
- `GET api/v1/department-access/manageable-departments` returns the departments with `isGranted`, for the department picker and a "Granted" tag in the UI.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
POST /api/v1/sections
Idempotency-Key: 8d1c2b64-52a1-4e0a-b1c9-3f6d7a2e9b10

{ "name": "Engagement", "description": "Employee engagement surveys", "departmentId": 30 }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/sections/12

{
  "succeeded": true,
  "message": "Section created successfully",
  "data": { "sectionId": 12, "name": "Engagement", "description": "Employee engagement surveys", "departmentId": 30 }
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [Section.cs](../../src/GSS.Core/Entities/Section.cs), [ISectionRepository.cs](../../src/GSS.Core/Interfaces/ISectionRepository.cs) |
| Business | [SectionService.cs](../../src/GSS.Business/Services/SectionService.cs), [ISectionService.cs](../../src/GSS.Business/Services/Interfaces/ISectionService.cs), [DTOs](../../src/GSS.Business/DTOs/SectionDto.cs), [validators](../../src/GSS.Business/Validators/CreateSectionDtoValidator.cs), [SectionMappingConfig.cs](../../src/GSS.Business/Mappings/SectionMappingConfig.cs) |
| Infrastructure | [SectionRepository.cs](../../src/GSS.Infrastructure/Repositories/SectionRepository.cs), registered in `DataAccessExtensions` |
| Api | [SectionController.cs](../../src/GSS.Api/Controllers/SectionController.cs), `ModuleCode.Sections` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` (session department or all departments of the division) | `GET /sections`, scoped by the caller's departments |
| `Editor(id)` GET (form plus the department dropdown) | `GET /sections/{id}`; departments come from MIS, not this API |
| `Editor` POST (create when id is 0, else update) | Separate `POST` and `PUT`; audit user comes from the authenticated user, not a posted field |
| `Delete` returning `ok` / `error` text | `DELETE` with 204, 404 or 409; refuses a section used by active survey templates |
| `Validate` returning `ok` / `error` text | Duplicate-name check runs inside create and update (409) |
| Translations edited as a hidden JSON field | `translations` map, validated (400) |
| Create needed both Create and Update rights | Each action needs only its own permission |
| Writes could target any department | Writes are scoped to the caller's departments |

## Testing

- Unit: `SectionServiceTests` (rules), `SectionTranslationsTests` (JSON shape and validator) and `SectionControllerTests` (department scoping and result mapping); `MapsterConfigurationTests` compiles the strict mappings.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants.
- Integration: `TranslationColumnsIntegrationTests` writes and reads `LanguageMetadata`; the other repository members have no integration test yet.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(DepartmentId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The delete guard is not atomic**: a survey template created between the check and the delete is not caught.
- **The department guard is not atomic**: a survey that starts using the section between the check and the write is not caught.
- **Legacy indexing**: `dbo.Section` has no index on `DepartmentId`; add one with a migration if the table grows (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).
- **Legacy division-wide listing is not modeled**.

## References

- [survey-types-feature.md](survey-types-feature.md) for the sibling slice this follows
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
