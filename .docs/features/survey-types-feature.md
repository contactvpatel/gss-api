# Survey Types Feature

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

Survey Types are the first level of the survey classification: a survey type is owned by one department and has many sub-types (see [survey-sub-types-feature.md](survey-sub-types-feature.md)). This slice replaces `SurveyTypeController` of the legacy MVC app with a REST resource at `api/v1/survey-types`. It follows the same legacy-table conventions as the sub-type slice and supplies the survey-type list the UI needs for the sub-type dropdown.

## Data Model

The feature uses the existing `dbo.SurveyType` table (migration `GSS-002`); it adds no migration.

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyTypeId` | `int identity` | Primary key. |
| `Name` | `varchar(250)` | Required. Unique among the active survey types of one department, compared case-insensitively. |
| `Description` | `varchar(250)` | Optional (null allowed). |
| `DepartmentId` | `int` | Owning MIS department; no foreign key (MIS is external). |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | audit columns | Soft delete and audit stamps, written by the repository base. `LastUpdated` is also returned as `lastUpdated` (UTC) on every record for the grid. |

`SurveyType` maps `Id => SurveyTypeId`; the duplicate-name lookup sends `Name` as an ANSI `DbString`, and batch columns declare `VARCHAR(250)`, as for sub-types.

## Endpoints

All routes are versioned (`api/v{version}/survey-types`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `ST`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /survey-types` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /survey-types/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /survey-types` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409 |
| `PUT /survey-types/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `GET /survey-types/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `DELETE /survey-types/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

Not exposed: PATCH, batch create/update/delete and paging; `ISurveyTypeService` still inherits them from `IEntityService`.

## Business Rules

Enforced in `SurveyTypeService` through the `EntityServiceBase` hooks, so every write path runs them:

- **Unique name** (create, update): no other active survey type of the same department has the name, else 409. On update the rule runs on the values the row will have (a null field keeps the current value) and ignores the row itself.
- **Delete guard**: a survey type with a non-deleted `dbo.SurveySubType` cannot be deleted, else 409 naming the IDs.
- **Department of a used survey type** (update): a type with a non-deleted survey under one of its sub-types cannot move to a department other than the survey's (409): the survey would sit under another department's type. Moving legacy data to its surveys' department is allowed. `GET /survey-types/{id}/surveys` names, by survey name, those surveys of the caller's manageable departments and only counts the others.
- **Validation** (`CreateSurveyTypeDtoValidator`, `UpdateSurveyTypeDtoValidator`): `Name` required up to 250 characters, `Description` up to 250, `DepartmentId > 0`. On update each field is checked only when present.

The service does not check that the department exists: MIS owns departments, so the controller only accepts the caller's own departments (below).

## Authorization and Department Scoping

The module code `ST` (`ModuleCode.SurveyTypes`) is a placeholder; confirm it in ASM before deploying (the sub-type module is `SST`). `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result (`ICallerValidator`).

Callers work only inside their **manageable departments**: the departments of their `x-app-department-id` header plus the departments ASM shares with their position (department access, see [asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only survey types of those departments.
- Get, update and delete answer 404 for a survey type of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `departmentId` is sent, answer 404 for a department that is not one of the caller's.
- A request with an empty department list sees nothing and can change nothing.
- `GET api/v1/department-access/manageable-departments` returns the departments with `isGranted`, for the department picker and a "Granted" tag in the UI.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
POST /api/v1/survey-types
Idempotency-Key: 8d1c2b64-52a1-4e0a-b1c9-3f6d7a2e9b10

{ "name": "Engagement", "description": "Employee engagement surveys", "departmentId": 30 }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/survey-types/12

{
  "succeeded": true,
  "message": "Survey type created successfully",
  "data": { "surveyTypeId": 12, "name": "Engagement", "description": "Employee engagement surveys", "departmentId": 30 }
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyType.cs](../../src/GSS.Core/Entities/SurveyType.cs), [ISurveyTypeRepository.cs](../../src/GSS.Core/Interfaces/ISurveyTypeRepository.cs) |
| Business | [SurveyTypeService.cs](../../src/GSS.Business/Services/SurveyTypeService.cs), [ISurveyTypeService.cs](../../src/GSS.Business/Services/Interfaces/ISurveyTypeService.cs), [DTOs](../../src/GSS.Business/DTOs/SurveyTypeDto.cs), [validators](../../src/GSS.Business/Validators/CreateSurveyTypeDtoValidator.cs), [SurveyTypeMappingConfig.cs](../../src/GSS.Business/Mappings/SurveyTypeMappingConfig.cs) |
| Infrastructure | [SurveyTypeRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTypeRepository.cs), registered in `DataAccessExtensions` |
| Api | [SurveyTypeController.cs](../../src/GSS.Api/Controllers/SurveyTypeController.cs), `ModuleCode.SurveyTypes` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` (session department or all departments of the division) | `GET /survey-types`, scoped by the caller's departments |
| `Editor(id)` GET (form plus the department dropdown) | `GET /survey-types/{id}`; departments come from MIS, not this API |
| `Editor` POST (create when id is 0, else update) | Separate `POST` and `PUT`; audit user comes from the authenticated user, not a posted field |
| `Delete` returning `ok` / `error` text | `DELETE` with 204, 404 or 409; refuses a survey type with active sub-types |
| `Validate` returning `ok` / `error` text | Duplicate-name check runs inside create and update (409) |
| Create needed both Create and Update rights | Each action needs only its own permission |
| Writes could target any department | Writes are scoped to the caller's departments |

## Testing

- Unit: `SurveyTypeServiceTests` (rules) and `SurveyTypeControllerTests` (department scoping and result mapping); `MapsterConfigurationTests` compiles the strict mappings.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants.
- There is no repository integration test for survey types yet.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(DepartmentId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The delete guard is not atomic**: a sub-type created between the check and the delete is not caught.
- **The department guard is not atomic**: a survey that starts using the survey type between the check and the write is not caught.
- **Legacy indexing**: `dbo.SurveyType` has no index on `DepartmentId`; add one with a migration if the table grows (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).
- **Legacy division-wide listing is not modeled**, as for sub-types.

## References

- [survey-sub-types-feature.md](survey-sub-types-feature.md) for the child resource
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
