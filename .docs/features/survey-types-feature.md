# Survey Types Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.SurveyType Columns](#dbosurveytype-columns)
  - [Other Features That Read dbo.SurveyType](#other-features-that-read-dbosurveytype)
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

Survey Types are the first level of the survey classification. A survey type is owned by one department and has many sub-types (see [survey-sub-types-feature.md](survey-sub-types-feature.md)); every survey belongs to one sub-type, so a survey reaches its type through its sub-type. The resource is `api/v1/survey-types`. It follows the same legacy-table conventions as the sub-type slice and supplies the survey-type list the UI needs for the sub-type dropdown.

The slice writes only `dbo.SurveyType`. It reads `dbo.SurveySubType` and `dbo.Survey` to protect the types that are in use: a type with active sub-types cannot be deleted, and a type that surveys use cannot move to another department.

## Data Model

The feature uses the existing tables created by migration `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`); it adds no migration.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.SurveyType` | Read and write | The resource itself: list, get, create, update, soft delete. |
| `dbo.SurveySubType` | Read only | Delete guard: a survey type with an active sub-type cannot be deleted. Join path from a type to its surveys. |
| `dbo.Survey` | Read only | Department guard and `GET /survey-types/{id}/surveys`: the active surveys under the type's sub-types, with their department and published flag. |

MIS owns departments, so `DepartmentId` is an MIS department ID with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ SurveyType : "owns (DepartmentId, no FK)"
    SurveyType ||--o{ SurveySubType : "FK_SurveySubType_SurveyType"
    SurveySubType ||--o{ Survey : "FK_Survey_SurveySubType"
    MIS_DEPARTMENT ||--o{ Survey : "owns (DepartmentId, no FK)"

    SurveyType {
        int SurveyTypeId PK
        varchar_250 Name
        varchar_250 Description "nullable"
        int DepartmentId "MIS department"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
    }
    SurveySubType {
        int SurveySubTypeId PK
        int SurveyTypeId FK "IX_SurveySubType_SurveyTypeId"
        varchar_200 Name
        bit IsDeleted
    }
    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int SurveySubTypeId FK "IX_Survey_SurveySubTypeId"
        int DepartmentId "MIS department"
        bit IsActive "published"
        bit IsDeleted
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns this slice reads are shown for `SurveySubType` and `Survey`.

A survey's `DepartmentId` must equal the `DepartmentId` of its sub-type's survey type: `SurveyService` refuses a survey whose sub-type is not active under an active survey type of the survey's department. The [department guard](#update) keeps that true when a survey type changes department.

The foreign keys are real constraints, but every row is soft deleted (`IsDeleted = 1`), so they never fire on a delete. The "active child" rules are enforced by the service instead (see [Business Rules](#business-rules)).

### dbo.SurveyType Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyTypeId` | `int identity` | Primary key (`PK_SurveyType`, clustered). Read by the repository base as `$IDENTITY`. |
| `Name` | `varchar(250)` not null | Required. Unique among the active survey types of one department, compared with the column's collation (case-insensitive under SQL Server's default collation). |
| `Description` | `varchar(250)` null | Optional. |
| `DepartmentId` | `int` not null | Owning MIS department; no foreign key (MIS is external). |
| `IsDeleted` | `bit` not null | Soft delete flag; every read filters `[IsDeleted] = 0`. No default: the repository writes `0` on insert. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider` (the `getdate()` defaults are never used). `LastUpdated` is returned as `lastUpdated` (UTC) on every record for the grid. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`), never a posted field. |

`SurveyType` maps `Id => SurveyTypeId`. The duplicate-name lookup sends `Name` as an ANSI `DbString` of length 250, and batch columns declare `VARCHAR(250)`, so parameters match the `varchar` column type (as for sub-types).

### Other Features That Read dbo.SurveyType

| Reader | What it reads |
| --- | --- |
| `SurveySubTypeRepository` | The type's name for the sub-type list (`surveyTypeName`); the type's department to scope sub-types; the type must be active and in the caller's departments to create or move a sub-type under it. |
| `SurveyRepository.FindActiveSubTypeOwnersAsync` | The department of an active sub-type's active type, which a survey's department must match. |

So a soft-deleted survey type stops accepting new sub-types and new surveys. Its existing sub-types still show in the sub-type list.

## Endpoints

All routes are versioned (`api/v{version}/survey-types`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `ST`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /survey-types` | View | 200, list ordered by ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /survey-types/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `GET /survey-types/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /survey-types` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409, 422 |
| `PUT /survey-types/{id}` | Update | 204; null or omitted fields keep their value | 400, 403, 404, 409 |
| `DELETE /survey-types/{id}` | Delete | 204 | 403, 404, 409 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: PATCH, batch create/update/delete and paging; `ISurveyTypeService` still inherits them from `IEntityService`. The list is unpaged because a department has few survey types.

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field.

| Field | Create (`CreateSurveyTypeDtoValidator`) | Update (`UpdateSurveyTypeDtoValidator`) |
| --- | --- | --- |
| `name` | Required, not blank, at most 250 characters | Checked only when sent: not blank, at most 250 characters |
| `description` | Optional, at most 250 characters | Checked only when sent: at most 250 characters |
| `departmentId` | Required, greater than 0 | Checked only when sent: greater than 0 |

The lengths come from the column sizes (`NameMaxLength`, `DescriptionMaxLength`). The service does not check that the department exists: MIS owns departments, so the controller accepts only the caller's manageable departments.

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has ST Create / Update / Delete?"}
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
    F -- yes --> G{"Survey type (PUT, DELETE) and<br/>target department (POST, PUT)<br/>in manageable departments?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Service rules<br/>(EntityServiceBase hooks)"}
    H -- violation --> R409b[409 Conflict]
    H -- ok --> I[(Write dbo.SurveyType<br/>with audit stamps)]
    I --> OK[201 / 204]
```

The service hooks in `SurveyTypeService` run on every write path of `EntityServiceBase` (single and batch), so a future batch endpoint inherits them.

### Create

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `CreateSurveyTypeDtoValidator` | none | 400 |
| `departmentId` is a manageable department | Controller | none (scope from ASM, cached per request) | 404 "Department not found" |
| Name not repeated in the request (case-insensitive) | `ValidateCreateAsync` | none | 409 "appears more than once for this Department" |
| No active survey type of the department has the name | `ValidateCreateAsync` → `NameExistsAsync` | `SurveyType` by `DepartmentId`, `Name`, `IsDeleted = 0` | 409 "already exists for this Department" |

On success the repository inserts the row with `IsDeleted = 0`, `Created`/`LastUpdated` = now (UTC) and `CreatedBy`/`LastUpdatedBy` = the caller, and returns 201 with the new `surveyTypeId`. With an `Idempotency-Key`, the insert and the stored response commit together, and a retry with the same key and body replays the 201.

### Update

`PUT` sends any subset of `name`, `description`, `departmentId`; a null or omitted field keeps the current value (Mapster `IgnoreNullValues`). A description cannot be cleared to null through `PUT`.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid (sent fields only) | `UpdateSurveyTypeDtoValidator` | none | 400 |
| The survey type is active and in a manageable department | Controller → `IsInDepartmentsAsync` | `SurveyType` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 |
| A new `departmentId`, if sent, is a manageable department | Controller | none | 404 "Department not found" |
| The row still exists | `EntityServiceBase.UpdateAsync` | `GetByIdAsync` | 404 |
| **Department guard**: when `departmentId` changes, no active survey under the type's sub-types is in another department than the new one | `ValidateUpdateAsync` → `SurveyUsages.WouldLeaveBehindAsync` | `SurveySubType` ⋈ `Survey` (`IsDeleted = 0`), only when the department changes | 409 "The Department of a Survey Type that surveys use can't be changed." |
| **Unique name** on the values the row will have (new or current department, new or current name), ignoring the row itself | `ValidateUpdateAsync` → `NameExistsAsync` | `SurveyType` by `DepartmentId`, `Name`, `IsDeleted = 0`, `SurveyTypeId <> @id` | 409 "already exists for this Department" |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

The department guard allows a move that brings a type to the department of all its surveys (repairing legacy data where the two differ); it refuses one that would leave any survey under another department's type. A rename, or an update that sends the current department, reads no surveys. The update writes `Name`, `Description`, `DepartmentId`, `LastUpdated` and `LastUpdatedBy`; `Created`/`CreatedBy` never change.

`GET /survey-types/{id}/surveys` lets the UI explain a 409 before the user tries the move: it names the surveys of the caller's manageable departments and only counts the others (`otherSurveyCount`), so surveys of departments the caller cannot see are never named.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The survey type is active and in a manageable department | Controller → `IsInDepartmentsAsync` | `SurveyType` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 (also for an already-deleted type) |
| **Delete guard**: no active sub-type | `ValidateDeleteAsync` → `FindIdsWithActiveSubTypesAsync` | `SurveySubType` by `SurveyTypeId`, `IsDeleted = 0` | 409 "Survey Types with active Survey Sub Types can't be deleted." |

Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`. A type whose sub-types are all deleted can be deleted even if surveys still sit under those deleted sub-types; the sub-type's own delete guard (no active surveys) already protected them. A type deleted by a concurrent request between the controller check and the delete answers 204, never 500.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /survey-types` | Active types (`IsDeleted = 0`) of the caller's manageable departments, ordered by `SurveyTypeId`. An empty department list returns `[]` without a query. |
| `GET /survey-types/{id}` | 404 unless the type is active and in a manageable department. |
| `GET /survey-types/{id}/surveys` | 404 unless the type is active and in a manageable department. Lists active surveys (`Survey.IsDeleted = 0`, published or not) under any of the type's sub-types, deleted sub-types included, ordered by survey name then ID. |

The three reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write.

## Authorization and Department Scoping

The module code `ST` (`ModuleCode.SurveyTypes`) is a placeholder; confirm it in ASM before deploying (the sub-type module is `SST`). `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| List, get, get surveys | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the departments ASM shares with their position (department access, see [asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only survey types of those departments.
- Get, get surveys, update and delete answer 404 for a survey type of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `departmentId` is sent, answer 404 for a department that is not one of the caller's.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.
- A request with an empty department list sees nothing and can change nothing.
- `GET api/v1/department-access/manageable-departments` returns the departments with `isGranted`, for the department picker and a "Granted" tag in the UI.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Create:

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
  "data": { "surveyTypeId": 12, "name": "Engagement", "description": "Employee engagement surveys", "departmentId": 30, "lastUpdated": "2026-12-09T10:15:00Z" }
}
```

Moving a type that surveys of department 30 use to department 41:

```http
PUT /api/v1/survey-types/12

{ "departmentId": 41 }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "The Department of a Survey Type that surveys use can't be changed.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "The Department of a Survey Type that surveys use can't be changed." }]
}
```

The surveys that use it, for a caller who manages department 30 only:

```http
GET /api/v1/survey-types/12/surveys
```

```http
HTTP/1.1 200 OK

{
  "succeeded": true,
  "message": "Survey type surveys retrieved successfully",
  "data": {
    "surveys": [{ "surveyId": 501, "name": "Annual Engagement 2026", "isActive": true }],
    "otherSurveyCount": 2
  }
}
```

Deleting a type with active sub-types answers 409 with the message "Survey Types with active Survey Sub Types can't be deleted." (the message does not name the sub-types; `GET /survey-sub-types?surveyTypeId=12` lists them).

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyType.cs](../../src/GSS.Core/Entities/SurveyType.cs), [ISurveyTypeRepository.cs](../../src/GSS.Core/Interfaces/ISurveyTypeRepository.cs), [SurveyUsage.cs](../../src/GSS.Core/Models/SurveyUsage.cs) |
| Business | [SurveyTypeService.cs](../../src/GSS.Business/Services/SurveyTypeService.cs), [ISurveyTypeService.cs](../../src/GSS.Business/Services/Interfaces/ISurveyTypeService.cs), DTOs ([SurveyTypeDto.cs](../../src/GSS.Business/DTOs/SurveyTypeDto.cs), [CreateSurveyTypeDto.cs](../../src/GSS.Business/DTOs/CreateSurveyTypeDto.cs), [UpdateSurveyTypeDto.cs](../../src/GSS.Business/DTOs/UpdateSurveyTypeDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateSurveyTypeDtoValidator.cs](../../src/GSS.Business/Validators/CreateSurveyTypeDtoValidator.cs), [UpdateSurveyTypeDtoValidator.cs](../../src/GSS.Business/Validators/UpdateSurveyTypeDtoValidator.cs)), [SurveyTypeMappingConfig.cs](../../src/GSS.Business/Mappings/SurveyTypeMappingConfig.cs), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs) (department guard and caller-scoped survey list, shared with other features) |
| Infrastructure | [SurveyTypeRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTypeRepository.cs), registered in `DataAccessExtensions`; table created by [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql) |
| Api | [SurveyTypeController.cs](../../src/GSS.Api/Controllers/SurveyTypeController.cs), `ModuleCode.SurveyTypes` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, `SurveyTypeServiceTests`: create (new identity, duplicate name 409); update (null name checked against the new department excluding itself, null fields keep values, moving a used type 409, moving to its surveys' department succeeds, renaming reads no surveys); delete with active sub-types 409; `GetSurveysAsync` names the caller's surveys and counts the rest; list mapping.
- Unit, `SurveyTypeControllerTests`: list scoped to the caller's departments, invalid caller 403, another department's type 404 (get, surveys), create in a department not the caller's 404 without creating, create in a granted department passes through, moving to a department not the caller's 404 without updating.
- Unit, `MapsterConfigurationTests` compiles the strict mappings; `EntityServiceBaseTests` covers the shared update, delete and race paths.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants; `RouteConstraintTests` the `{id:int:min(1)}` routes.
- Integration: `SchemaDesignIntegrationTests` lists `SurveyType` among the legacy `GSS-002` tables with known `datetime` columns. Survey integration tests insert survey types as seed rows. There is no API or repository integration test for survey types yet.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(DepartmentId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The delete guard is not atomic**: a sub-type created between the check and the delete is not caught.
- **The department guard is not atomic**: a survey that starts using the survey type between the check and the write is not caught.
- **`varchar` columns**: `Name` and `Description` are `varchar`, so characters outside the database code page are stored as `?`. The validators do not reject them.
- **Description cannot be cleared**: `PUT` treats null as "keep", and there is no PATCH.
- **Legacy indexing**: `dbo.SurveyType` has no index on `DepartmentId` or `(DepartmentId, Name)`; add one with a migration if the table grows (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)). `dbo.SurveySubType.SurveyTypeId` and `dbo.Survey.SurveySubTypeId` are indexed, so both guards seek.
- **Legacy `datetime` audit columns**: `Created` and `LastUpdated` are `datetime` (about 3 ms precision), kept from production.
- **No division-wide listing**: a caller sees only its own and ASM-granted departments, never every department of its division (the MIS department model carries no flag for it), as for sub-types.

## References

- [survey-sub-types-feature.md](survey-sub-types-feature.md) for the child resource
- [surveys-feature.md](surveys-feature.md) for the survey's sub-type and department rule
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
