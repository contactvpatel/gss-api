# Survey Sub-Types Feature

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

Survey Sub Types are the second level of the survey classification: a survey type (owned by one department) has many sub-types, and a survey belongs to one sub-type. This slice replaces `SurveySubTypeController` of the legacy MVC app with a REST resource at `api/v1/survey-sub-types`. It is also the first feature built on the legacy-shaped `dbo` tables, so it doubles as the reference for the repository base's legacy column conventions (see [Data Model](#data-model)).

## Data Model

The feature uses the existing `dbo.SurveySubType` table (migration `GSS-002`); it adds no migration.

| Column | Type | Notes |
| --- | --- | --- |
| `SurveySubTypeId` | `int identity` | Primary key. |
| `SurveyTypeId` | `int` | Foreign key to `dbo.SurveyType`; the survey type owns the department (`SurveyType.DepartmentId`). |
| `Name` | `varchar(200)` | Required. Unique among the active sub-types of one survey type, compared case-insensitively. |
| `Description` | `varchar(500)` | Required by the API; the column allows null. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | audit columns | Soft delete and audit stamps, written by the repository base. `LastUpdated` is also returned as `lastUpdated` (UTC) on every record for the grid. |

How the shared code fits this table:

- `EntityBase` carries the legacy audit members (`IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy`) and an abstract `Id`. Each entity declares its own identity property and maps `Id` onto it; `SurveySubType` does `Id => SurveySubTypeId`.
- `DapperRepositoryBase` resolves the identity column with SQL Server's `$IDENTITY`, so a repository never names it. Reads filter `[IsDeleted] = 0`; a delete sets `IsDeleted = 1`. A repository's `Select` lists real column names, so only `Id` is read through the property mapping.
- `varchar` columns: the duplicate-name lookup sends `Name` as an ANSI `DbString`, so the comparison stays on the column's type. Batch columns declare `VARCHAR(n)`. Characters outside the database's code page cannot be stored, as in the legacy app.
- `Created` and `LastUpdated` are `datetime` (legacy); the repository writes UTC values from the injected `TimeProvider`, and both get the same instant on insert.

## Endpoints

All routes are versioned (`api/v{version}/survey-sub-types`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `SST`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /survey-sub-types?surveyTypeId=` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /survey-sub-types/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /survey-sub-types` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409 |
| `PUT /survey-sub-types/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `GET /survey-sub-types/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `DELETE /survey-sub-types/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

Not exposed: PATCH, batch create/update/delete and paging. The legacy controller had none, and `ISurveySubTypeService` still inherits them from `IEntityService`, so a route can be added without a service change.

## Business Rules

Enforced in `SurveySubTypeService` through the `EntityServiceBase` hooks, so every write path runs them:

- **Survey type exists** (create, update): the survey type must exist and not be deleted, else 400.
- **Unique name** (create, update): no other active sub-type of the same survey type has the name, else 409. On update the rule runs on the values the row will have (a null field keeps the current value) and ignores the row itself.
- **Delete guard**: a sub-type with a non-deleted `dbo.Survey` cannot be deleted, else 409 naming the IDs.
- **Moving a used sub-type** (update): a sub-type with non-deleted surveys cannot move to a survey type of another department than theirs (409). Moves between survey types of one department are allowed. `GET /survey-sub-types/{id}/surveys` names, by survey name, those surveys of the caller's manageable departments and only counts the others.
- **Validation** (`CreateSurveySubTypeDtoValidator`, `UpdateSurveySubTypeDtoValidator`): `SurveyTypeId > 0`, `Name` required up to 200 characters, `Description` required up to 500. On update each field is checked only when present.

## Authorization and Department Scoping

The module code `SST` (`ModuleCode.SurveySubTypes`) is the legacy app's code; confirm it in ASM before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result (`ICallerValidator`).

A sub-type belongs to a department through its survey type, and callers work only inside their manageable departments: the departments of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments); the legacy app used the session's selected position):

- The list returns only sub-types of survey types owned by those departments.
- Get, update and delete answer 404 for a sub-type of another department, the same response as a missing ID, so IDs cannot be probed. A deleted sub-type of the caller's department still passes, so deleting twice stays a 204.
- Create and update (when `surveyTypeId` is sent) answer 404 for a survey type that is not an active survey type of those departments.
- A request with an empty department list sees nothing and can change nothing.

The legacy "application department sees every department of its division" expansion is not modeled: the MIS department model carries no such flag.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
POST /api/v1/survey-sub-types
Idempotency-Key: 4f0c6e5a-1b7e-4c8e-9b57-0a2f5b7d9c11

{ "surveyTypeId": 3, "name": "Pulse check", "description": "Short recurring survey" }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/survey-sub-types/42

{
  "succeeded": true,
  "message": "Survey sub-type created successfully",
  "data": { "surveySubTypeId": 42, "surveyTypeId": 3, "name": "Pulse check", "description": "Short recurring survey" }
}
```

A duplicate name answers `409` with the standard error envelope.

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveySubType.cs](../../src/GSS.Core/Entities/SurveySubType.cs), [ISurveySubTypeRepository.cs](../../src/GSS.Core/Interfaces/ISurveySubTypeRepository.cs) |
| Business | [SurveySubTypeService.cs](../../src/GSS.Business/Services/SurveySubTypeService.cs), [ISurveySubTypeService.cs](../../src/GSS.Business/Services/Interfaces/ISurveySubTypeService.cs), [DTOs](../../src/GSS.Business/DTOs/SurveySubTypeDto.cs), [validators](../../src/GSS.Business/Validators/CreateSurveySubTypeDtoValidator.cs), [SurveySubTypeMappingConfig.cs](../../src/GSS.Business/Mappings/SurveySubTypeMappingConfig.cs) |
| Infrastructure | [SurveySubTypeRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveySubTypeRepository.cs), registered in `DataAccessExtensions` |
| Api | [SurveySubTypeController.cs](../../src/GSS.Api/Controllers/SurveySubTypeController.cs), `ModuleCode.SurveySubTypes` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` (session department or all departments of the division) | `GET /survey-sub-types`, scoped by the caller's departments |
| `Editor(id)` GET (form plus the survey-type dropdown) | `GET /survey-sub-types/{id}`; the dropdown comes from the survey-type resource |
| `Editor` POST (create when id is 0, else update) | Separate `POST` and `PUT`; audit user comes from the authenticated user, not a posted field |
| `Delete` returning `ok` / `error` text | `DELETE` with 204, 404 or 409; refuses a sub-type with active surveys |
| `Validate` (duplicate-ID check on create) returning `ok` / `error` text | Not needed: the identity is server-generated; duplicate names are a 409 on create and update |
| Create needed both Create and Update rights | Each action needs only its own permission |
| Writes could target any department | Writes are scoped to the caller's departments |

## Testing

- Unit: `SurveySubTypeServiceTests` (rules), `SurveySubTypeDtoValidatorTests`, `SurveySubTypeControllerTests` (department scoping and result mapping); `MapsterConfigurationTests` compiles the strict mappings.
- Integration (needs SQL Server): `SurveySubTypeRepositoryIntegrationTests` runs the repository against the migrated legacy tables: identity and audit columns, batch writes, department queries (including the `STRING_SPLIT` list), name rules and the delete guard.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(SurveyTypeId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **Survey types live in their own resource**: the UI fills the survey-type dropdown from `GET /survey-types` ([survey-types-feature.md](survey-types-feature.md)); this slice only reads `dbo.SurveyType` to check existence and department ownership.
- **The move guard is not atomic**: a survey given the sub-type between the check and the write is not caught.
- **"Active survey" means not deleted**: the delete guard looks at `Survey.IsDeleted`, not `Survey.IsActive`.
- **Legacy indexing**: `dbo.SurveySubType` has no index on `SurveyTypeId`; add one with a migration if the table grows (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
