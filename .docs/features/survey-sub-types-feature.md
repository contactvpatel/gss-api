# Survey Sub-Types Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.SurveySubType Columns](#dbosurveysubtype-columns)
  - [How the Shared Code Fits This Table](#how-the-shared-code-fits-this-table)
  - [Other Features That Read dbo.SurveySubType](#other-features-that-read-dbosurveysubtype)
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

Survey Sub Types are the second level of the survey classification: a survey type (owned by one department) has many sub-types, and every survey belongs to one sub-type. A sub-type has no department of its own; it belongs to the department of its survey type. The resource is `api/v1/survey-sub-types`. It was the first feature built on the legacy-shaped `dbo` tables, so it doubles as the reference for the repository base's legacy column conventions (see [How the Shared Code Fits This Table](#how-the-shared-code-fits-this-table)).

The slice writes only `dbo.SurveySubType`. It reads `dbo.SurveyType` for the parent's existence, name and department, and `dbo.Survey` to protect sub-types that surveys use: a sub-type with active surveys cannot be deleted, and a used sub-type cannot move under another department's survey type.

## Data Model

The feature uses the existing tables created by migration `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`); it adds no migration.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.SurveySubType` | Read and write | The resource itself: list, get, create, update, soft delete. |
| `dbo.SurveyType` | Read only | The parent must be active; its `DepartmentId` scopes every request and decides the department a move lands in; its `Name` is returned in the list as `surveyTypeName`. |
| `dbo.Survey` | Read only | Delete guard, move guard and `GET /survey-sub-types/{id}/surveys`: the active surveys of the sub-type, with their department and published flag. |

MIS owns departments, so `SurveyType.DepartmentId` and `Survey.DepartmentId` are MIS department IDs with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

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
        int DepartmentId "MIS department"
        bit IsDeleted
    }
    SurveySubType {
        int SurveySubTypeId PK
        int SurveyTypeId FK "IX_SurveySubType_SurveyTypeId"
        varchar_200 Name
        varchar_500 Description "nullable"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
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

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns this slice reads are shown for `SurveyType` and `Survey`.

A survey's `DepartmentId` must equal the `DepartmentId` of its sub-type's survey type: `SurveyService` refuses (400) a survey whose sub-type is not active under an active survey type of the survey's department. The [move guard](#update) keeps that true when a sub-type changes survey type, and the survey type's department guard keeps it true when the survey type changes department (see [survey-types-feature.md](survey-types-feature.md#update)).

The foreign keys are real constraints, but every row is soft deleted (`IsDeleted = 1`), so they never fire on a delete. The "active child" rules are enforced by the services instead (see [Business Rules](#business-rules)).

### dbo.SurveySubType Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveySubTypeId` | `int identity` | Primary key (`PK_SurveySubType`, clustered). |
| `SurveyTypeId` | `int` not null | Foreign key to `dbo.SurveyType` (`FK_SurveySubType_SurveyType`), indexed by `IX_SurveySubType_SurveyTypeId`. The survey type owns the department. |
| `Name` | `varchar(200)` not null | Required. Unique among the active sub-types of one survey type, compared with the column's collation (case-insensitive under SQL Server's default collation; `SurveySubTypeRepositoryIntegrationTests` checks it). |
| `Description` | `varchar(500)` null | Required by the API; the column allows null (legacy rows may have none). |
| `IsDeleted` | `bit` not null | Soft delete flag. No default: the repository writes `0` on insert. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider`; both get the same instant on insert (the `getdate()` defaults are never used). `LastUpdated` is returned as `lastUpdated` (UTC) on every record for the grid. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`), never a posted field. |

`SurveySubType.SurveyTypeName` is not a column: list reads fill it from the joined `dbo.SurveyType.Name`, and it is never written.

### How the Shared Code Fits This Table

- `EntityBase` carries the legacy audit members (`IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy`) and an abstract `Id`. Each entity declares its own identity property and maps `Id` onto it; `SurveySubType` does `Id => SurveySubTypeId`.
- `DapperRepositoryBase` resolves the identity column with SQL Server's `$IDENTITY`, so a repository never names it. Reads filter `[IsDeleted] = 0`; a delete sets `IsDeleted = 1`, `LastUpdated` and `LastUpdatedBy`. A repository's `Select` lists real column names, so only `Id` is read through the property mapping.
- `varchar` columns: the duplicate-name lookup sends `Name` as an ANSI `DbString` of length 200, so the comparison stays on the column's type. Batch columns declare `VARCHAR(200)` and `VARCHAR(500)`. Characters outside the database's code page are stored as `?`.
- `Created` and `LastUpdated` are `datetime` (legacy, about 3 ms precision); `SchemaDesignIntegrationTests` lists the table among the known legacy `datetime` tables.

### Other Features That Read dbo.SurveySubType

| Reader | What it reads |
| --- | --- |
| `SurveyTypeRepository` | Survey type delete guard (a type with an active sub-type cannot be deleted) and the type's surveys, through its sub-types (department guard, `GET /survey-types/{id}/surveys`). |
| `SurveyRepository` (list and detail) | The sub-type's name (`surveySubTypeName`) and its `SurveyTypeId`, by `LEFT JOIN`, so a survey keeps showing its sub-type's name after the sub-type is deleted. |
| `SurveyRepository.FindActiveSubTypeOwnersAsync` | An active sub-type under an active survey type, and that type's department, which a survey's department must match on create and update. |

So a soft-deleted sub-type stops accepting new surveys and survey moves, but the surveys already under it keep their reference.

## Endpoints

All routes are versioned (`api/v{version}/survey-sub-types`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SST`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /survey-sub-types?surveyTypeId=` | View | 200, list ordered by ID, with `surveyTypeName` (`[]` if none); `[ClientCache]` | 403 |
| `GET /survey-sub-types/{id}` | View | 200 (`surveyTypeName` is null); `[ClientCache]` | 403, 404 |
| `GET /survey-sub-types/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /survey-sub-types` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409, 422 |
| `PUT /survey-sub-types/{id}` | Update | 204; null or omitted fields keep their value | 400, 403, 404, 409 |
| `DELETE /survey-sub-types/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

`surveyTypeId` on the list is optional: omitted, the list has the sub-types of every survey type of the caller's departments; sent, only that type's (an ID outside the caller's departments returns `[]`, not 404).

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: PATCH, batch create/update/delete and paging. `ISurveySubTypeService` still inherits them from `IEntityService`, so a route can be added without a service change (the hooks below already handle batches).

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field.

| Field | Create (`CreateSurveySubTypeDtoValidator`) | Update (`UpdateSurveySubTypeDtoValidator`) |
| --- | --- | --- |
| `surveyTypeId` | Required, greater than 0 | Checked only when sent: greater than 0 |
| `name` | Required, not blank, at most 200 characters | Checked only when sent: not blank, at most 200 characters |
| `description` | Required, not blank, at most 500 characters | Checked only when sent: not blank, at most 500 characters |

The lengths come from the column sizes (`NameMaxLength`, `DescriptionMaxLength`).

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SST Create / Update / Delete?"}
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
    F -- yes --> G{"Sub-type (PUT, DELETE) under a type of a manageable department?<br/>Target survey type (POST, PUT) active and in one?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Service rules<br/>(EntityServiceBase hooks)"}
    H -- invalid --> R400c[400]
    H -- conflict --> R409b[409 Conflict]
    H -- ok --> I[(Write dbo.SurveySubType<br/>with audit stamps)]
    I --> OK[201 / 204]
```

The service hooks in `SurveySubTypeService` run on every write path of `EntityServiceBase` (single and batch), so a future batch endpoint inherits them.

### Create

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `CreateSurveySubTypeDtoValidator` | none | 400 |
| `surveyTypeId` is an active survey type of a manageable department | Controller → `IsSurveyTypeInDepartmentsAsync` | `SurveyType` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 "Survey type not found" |
| The survey type is active (repeats the check inside the service, for a type deleted meanwhile and for batch paths) | `ValidateCreateAsync` → `FindActiveSurveyTypeIdsAsync` | `SurveyType` by IDs, `IsDeleted = 0` | 400 "Survey type {id} does not exist." |
| Name not repeated in the request for one survey type (case-insensitive) | `ValidateCreateAsync` | none | 409 "appears more than once for this Survey Type" |
| No active sub-type of the survey type has the name | `ValidateCreateAsync` → `NameExistsAsync` | `SurveySubType` by `SurveyTypeId`, `Name`, `IsDeleted = 0` | 409 "already exists for this Survey Type" |

On success the repository inserts the row with `IsDeleted = 0`, `Created`/`LastUpdated` = now (UTC) and `CreatedBy`/`LastUpdatedBy` = the caller, and returns 201 with the new `surveySubTypeId`. With an `Idempotency-Key`, the insert and the stored response commit together, and a retry with the same key and body replays the 201.

### Update

`PUT` sends any subset of `surveyTypeId`, `name`, `description`; a null or omitted field keeps the current value (Mapster `IgnoreNullValues`). Sending `surveyTypeId` moves the sub-type under another survey type.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid (sent fields only) | `UpdateSurveySubTypeDtoValidator` | none | 400 |
| The sub-type belongs to a survey type of a manageable department (deleted or not) | Controller → `IsInDepartmentsAsync` | `SurveySubType` by ID whose `SurveyTypeId` is a type of `DepartmentId IN (...)` | 404 |
| A new `surveyTypeId`, if sent, is an active survey type of a manageable department | Controller → `IsSurveyTypeInDepartmentsAsync` | `SurveyType` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 "Survey type not found" |
| The row exists and is active | `EntityServiceBase.UpdateAsync` | `GetByIdAsync` | 404 |
| **Survey type active**: the type the row will have (new or current) is not deleted | `ValidateUpdateAsync` → `FindActiveSurveyTypeIdsAsync` | `SurveyType` by ID, `IsDeleted = 0` | 400 "Survey type {id} does not exist." |
| **Unique name** on the values the row will have (new or current type, new or current name), ignoring the row itself | `ValidateUpdateAsync` → `NameExistsAsync` | `SurveySubType` by `SurveyTypeId`, `Name`, `IsDeleted = 0`, `SurveySubTypeId <> @id` | 409 "already exists for this Survey Type" |
| **Move guard**: when `surveyTypeId` changes, no active survey of the sub-type is in another department than the new type's | `ValidateUpdateAsync` → `SurveyUsages.WouldLeaveBehindAsync` | new `SurveyType` by ID, then `Survey` by `SurveySubTypeId`, `IsDeleted = 0`; only when the type changes | 409 "A Survey Sub Type that surveys use can't move to another Department's Survey Type." |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

Moves between survey types of one department are allowed, and so is a move that brings a sub-type to its surveys' department (repairing legacy data). A rename, or an update that sends the current survey type, reads no surveys. The update writes `SurveyTypeId`, `Name`, `Description`, `LastUpdated` and `LastUpdatedBy`; `Created`/`CreatedBy` never change.

Because the "survey type active" rule runs on the current type when `surveyTypeId` is not sent, a sub-type whose survey type was deleted (legacy data) cannot be renamed until it is moved under an active type.

`GET /survey-sub-types/{id}/surveys` lets the UI explain a 409 before the user tries the move: it names the surveys of the caller's manageable departments and only counts the others (`otherSurveyCount`), so surveys of departments the caller cannot see are never named.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The sub-type belongs to a survey type of a manageable department (deleted or not) | Controller → `IsInDepartmentsAsync` | as for update | 404 |
| Already deleted | `EntityServiceBase.DeleteAsync` | `GetByIdAsync` misses, then the row is found deleted | 204, nothing written |
| **Delete guard**: no active survey (`Survey.IsDeleted = 0`, published or not) uses the sub-type | `ValidateDeleteAsync` → `FindIdsWithActiveSurveysAsync` | `Survey` by `SurveySubTypeId`, `IsDeleted = 0` | 409 "Survey Sub Types with active surveys can't be deleted." |

The 409 message does not name the surveys; `GET /survey-sub-types/{id}/surveys` lists them. Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`. The scope check accepts a deleted sub-type on purpose, so deleting twice stays a 204 (survey types differ: there a second delete is a 404).

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /survey-sub-types` | Active sub-types (`IsDeleted = 0`) whose survey type belongs to a manageable department, optionally one `surveyTypeId`, ordered by `SurveySubTypeId`, joined to `dbo.SurveyType` for `surveyTypeName`. Sub-types of a deleted survey type keep showing. An empty department list returns `[]` without a query. |
| `GET /survey-sub-types/{id}` | 404 unless the sub-type is active and its survey type belongs to a manageable department. Reads `dbo.SurveySubType` only, so `surveyTypeName` is null. |
| `GET /survey-sub-types/{id}/surveys` | 404 unless the sub-type's survey type belongs to a manageable department. Lists active surveys (`Survey.IsDeleted = 0`, published or not) of the sub-type, ordered by survey name then ID. A deleted sub-type of the caller's department answers 200 (normally with no surveys, since the delete guard refused while it had any). |

The three reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write.

## Authorization and Department Scoping

The module code `SST` (`ModuleCode.SurveySubTypes`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| List, get, get surveys | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

A sub-type belongs to a department through its survey type, and callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only sub-types of survey types owned by those departments.
- Get, get surveys, update and delete answer 404 for a sub-type of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `surveyTypeId` is sent, answer 404 for a survey type that is not an active survey type of those departments.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.
- A request with an empty department list sees nothing and can change nothing.

There is no division-wide listing: a caller never sees every department of its division, because the MIS department model carries no flag for it.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Create:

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
  "data": { "surveySubTypeId": 42, "surveyTypeId": 3, "surveyTypeName": null, "name": "Pulse check", "description": "Short recurring survey", "lastUpdated": "2026-12-09T10:15:00Z" }
}
```

List one survey type's sub-types:

```http
GET /api/v1/survey-sub-types?surveyTypeId=3
```

```http
HTTP/1.1 200 OK

{
  "succeeded": true,
  "message": "Survey Sub Types retrieved successfully",
  "data": [
    { "surveySubTypeId": 42, "surveyTypeId": 3, "surveyTypeName": "Engagement", "name": "Pulse check", "description": "Short recurring survey", "lastUpdated": "2026-12-09T10:15:00Z" }
  ]
}
```

Moving a sub-type that surveys of department 30 use under survey type 7 of department 41:

```http
PUT /api/v1/survey-sub-types/42

{ "surveyTypeId": 7 }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "A Survey Sub Type that surveys use can't move to another Department's Survey Type.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "A Survey Sub Type that surveys use can't move to another Department's Survey Type." }]
}
```

A duplicate name answers 409 with "Survey Sub Type 'Pulse check' already exists for this Survey Type." in the same envelope.

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveySubType.cs](../../src/GSS.Core/Entities/SurveySubType.cs), [ISurveySubTypeRepository.cs](../../src/GSS.Core/Interfaces/ISurveySubTypeRepository.cs), [SurveyUsage.cs](../../src/GSS.Core/Models/SurveyUsage.cs) |
| Business | [SurveySubTypeService.cs](../../src/GSS.Business/Services/SurveySubTypeService.cs) (also takes `ISurveyTypeRepository` to read a move's new department), [ISurveySubTypeService.cs](../../src/GSS.Business/Services/Interfaces/ISurveySubTypeService.cs), DTOs ([SurveySubTypeDto.cs](../../src/GSS.Business/DTOs/SurveySubTypeDto.cs), [CreateSurveySubTypeDto.cs](../../src/GSS.Business/DTOs/CreateSurveySubTypeDto.cs), [UpdateSurveySubTypeDto.cs](../../src/GSS.Business/DTOs/UpdateSurveySubTypeDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateSurveySubTypeDtoValidator.cs](../../src/GSS.Business/Validators/CreateSurveySubTypeDtoValidator.cs), [UpdateSurveySubTypeDtoValidator.cs](../../src/GSS.Business/Validators/UpdateSurveySubTypeDtoValidator.cs)), [SurveySubTypeMappingConfig.cs](../../src/GSS.Business/Mappings/SurveySubTypeMappingConfig.cs), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs) (move guard and caller-scoped survey list, shared with other features) |
| Infrastructure | [SurveySubTypeRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveySubTypeRepository.cs), registered in `DataAccessExtensions`; table created by [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql) |
| Api | [SurveySubTypeController.cs](../../src/GSS.Api/Controllers/SurveySubTypeController.cs), `ModuleCode.SurveySubTypes` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, `SurveySubTypeServiceTests`: create (new identity, unknown survey type 400 without writing, duplicate name 409, name repeated in a batch 409); update (null name checked against the new survey type excluding itself, null fields keep values, moving a used sub-type under another department's type 409, moving within the department succeeds, renaming reads no surveys); delete with active surveys 409; `GetSurveysAsync` names the caller's surveys and counts the rest; list mapping.
- Unit, `SurveySubTypeDtoValidatorTests`: valid create, missing required fields, too long, all-null update passes, blank or invalid present field fails.
- Unit, `SurveySubTypeControllerTests`: list scoped to the caller's departments, invalid caller 403, another department's sub-type 404 (get, surveys, delete), create under another department's survey type 404 without writing, create 201 with `Location`, duplicate name 409, moving to another department's survey type 404, update 204, delete of a used sub-type 409.
- Unit, `MapsterConfigurationTests` compiles the strict mappings; `EntityServiceBaseTests` covers the shared update, delete and race paths.
- Integration (needs SQL Server), `SurveySubTypeRepositoryIntegrationTests` runs the repository against the migrated legacy tables: identity and audit columns, soft-deleted rows not updatable, batch writes, department queries (including the `STRING_SPLIT` list), case-insensitive name rule per survey type ignoring itself and deleted rows, survey type and department checks, and the delete guard ignoring deleted surveys.
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants; `RouteConstraintTests` the `{id:int:min(1)}` routes.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(SurveyTypeId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The move guard is not atomic**: a survey given the sub-type between the check and the write is not caught.
- **The delete guard is not atomic**: a survey created under the sub-type between the check and the delete is not caught.
- **"Active survey" means not deleted**: the delete and move guards look at `Survey.IsDeleted`, not `Survey.IsActive`, so a draft survey blocks them too.
- **Sub-types of a deleted survey type** stay listed but cannot be renamed or edited until moved under an active type; they can still be deleted.
- **Legacy indexing**: `dbo.SurveySubType` has `IX_SurveySubType_SurveyTypeId` and `dbo.Survey` has `IX_Survey_SurveySubTypeId`, so the list, the name lookup and both guards seek; there is no index on `(SurveyTypeId, Name)` (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).

## References

- [survey-types-feature.md](survey-types-feature.md) for the parent resource and its department guard
- [surveys-feature.md](surveys-feature.md) for the survey's sub-type and department rule
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
