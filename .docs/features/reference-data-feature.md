# Reference Data Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Sources in Use](#sources-in-use)
  - [Relationships](#relationships)
  - [Caching](#caching)
  - [Other Features That Read the Same Data](#other-features-that-read-the-same-data)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Read](#order-of-checks-on-a-read)
  - [Caller Headers](#caller-headers)
  - [Division Scope](#division-scope)
  - [Manageable Departments](#manageable-departments)
  - [Reads](#reads)
  - [Failures](#failures)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

These are the read-only lookups a client needs before and around the feature screens. Routes are `api/v1/mis`, `api/v1/asm` and `api/v1/department-access`.

- **Who the user is**: their MIS positions, and their ASM entries.
- **Where they may work**: the departments they may manage.
- **Pickers**: MIS divisions, departments, role types, roles and positions.

GSS stores none of this: it proxies MIS and ASM through the Business `MisService` and `AsmService`, which cache the answers. Divisions are the one exception: they come from configuration.

The gss-ui app calls `mis/person-positions` at sign-in to offer the positions to choose from. Then it sends that position as the four `x-app-*` headers on every other call. It names departments with `mis/departments` and `department-access/manageable-departments`, and lists a department's roles with `mis/roles/departments/{departmentId}` when picking survey owners.

## Data Model

The feature has no table, migration or index. Its data comes from two external services, read with the app's credentials (`x-app-auth-*`, `x-baps-auth-app-*` headers set once at registration). ASM calls also send the user's bearer token.

### Sources in Use

| Source | Endpoint key (relative to the service's `Url`) | Called with | Why |
| --- | --- | --- | --- |
| MIS `Person/Position` | `MisService:Endpoint:PersonPosition` | `personId` | The user's positions, each with its role, entity and departments. |
| MIS `Department` | `MisService:Endpoint:Department` | nothing (every division) | Departments; also fills in the partial departments of each position. |
| MIS `Division/RoleType` | `MisService:Endpoint:RoleType` | `divId` | Role types of a division. |
| MIS `Role` | `MisService:Endpoint:Role` | `divId`, `roleId` or `deptId` | Roles of a division, one role, or a department's roles. |
| MIS `Position` | `MisService:Endpoint:Position` | `roleId` | A role's positions. |
| ASM `application-security` | `AsmService:Endpoint:ApplicationSecurity` | the bearer token | The user's module access per position and role. |
| ASM `department-access` | `AsmService:Endpoint:DepartmentAccess` | the bearer token | Departments ASM shares with each of the user's positions. |
| Configuration | `MisService:Divisions` | none | Division IDs and names (`"1": "North America"`, ...). |

MIS and ASM answer with the `ExternalApiResponse<T>` envelope; `HttpServiceBase.GetListAsync` returns its `data` (null items dropped) and throws on no body or `succeeded: false`, so a failure is never an empty list. A single role is matched by its ID in the answer, never trusted to be the only item, and a MIS 404 for it is "not found".

### Relationships

```mermaid
erDiagram
    DIVISION ||--o{ DEPARTMENT : "DivisionId"
    DIVISION ||--o{ ROLE_TYPE : "DivisionId"
    DIVISION ||--o{ ROLE : "DivisionId"
    DEPARTMENT ||--o{ ROLE : "DepartmentId"
    ROLE_TYPE ||--o{ ROLE : "RoleTypeId"
    ROLE ||--o{ POSITION : "RoleId"
    PERSON ||--o{ PERSON_POSITION : "PersonId"
    PERSON_POSITION }o--o{ DEPARTMENT : "Department list"
    PERSON_POSITION ||--o| ASM_ENTRY : "PositionId, RoleId"
    ASM_ENTRY ||--o{ ASM_DEPARTMENT_GRANT : "PositionId, RoleId"

    DEPARTMENT {
        int DepartmentId
        guid DepartmentUuid
        string DepartmentName
        string DepartmentCode
        int DivisionId
        bool IsSatsangActivityDepartment
        bool IsAdministrationDepartment
    }
    ROLE {
        int Id
        string Name
        int DepartmentId
        int RoleTypeId
        int DivisionId
        int GeoLevelId
    }
    PERSON_POSITION {
        int PositionId
        int RoleId
        string RoleName
        int EntityId
        string EntityName
    }
    ASM_ENTRY {
        int PositionId
        int RoleId
        list ApplicationAccess "ModuleCode, HasViewAccess, ..."
    }
    ASM_DEPARTMENT_GRANT {
        int DepartmentId
        int DivisionId
    }
```

None of these is a table: the boxes are MIS and ASM records, shown with the fields returned (DTO names). `DIVISION` comes from configuration.

### Caching

Every cache is Caching.NET's `ICacheService` (`CacheOptions` section), keyed by `CacheKeys`. With caching off (`CacheOptions:Enabled=false`, the shipped default), every call reaches MIS or ASM.

| Data | Key | Lifetime | Fail-safe |
| --- | --- | --- | --- |
| The user's positions | `person-{personId}-positions` | Until the token expires; not cached without an `exp` | Off |
| Every department | `departments` | 24 h | Up to 48 h |
| A division's role types | `role-types-division-{divisionId}` | 24 h | Up to 48 h |
| A division's roles | `roles-division-{divisionId}` | 12 h | Up to 24 h |
| One role | `role-{roleId}` | 12 h; a missing role 5 min | Up to 24 h; 10 min |
| A department's roles | `roles-department-{departmentId}` | 12 h | Up to 24 h |
| A role's positions | none | Not cached: each call reaches MIS | n/a |
| ASM entries | `asm-security-{sha256 of the token}` | Until the token expires; not cached without an `exp` | Off |
| ASM department grants | `asm-department-access-{sha256 of the token}` | Until the token expires; not cached without an `exp` | Off |

- Fail-safe serves an expired entry while MIS is down, for up to the time shown. It is off for anything that decides access, so a revoked position or grant never works from a stale entry.
- Cached lists are frozen (`ImmutableArray`) and ordered ordinally before they are stored: departments by division then name, roles and role types by name, positions held by entity name.
- A token-keyed key holds the token's SHA-256, never the token. The token's expiry comes from the authenticated principal's `exp` claim; the services never parse the token.

### Other Features That Read the Same Data

| Reader | What it reads |
| --- | --- |
| `[AsmAuthorize]` on every feature endpoint ([asm-authorization.md](../architecture/asm-authorization.md)) | The user's positions (through `ICallerValidator`) and ASM entries, from the same caches. |
| Department scope of every feature (`IDepartmentAccessScopeProvider`) | ASM department grants, the same as `manageable-departments`. |
| Survey owners ([surveys-feature.md](surveys-feature.md)) | A department's roles, through `GetRolesByDepartmentIdAsync`. |
| Question drop downs of organizations and people (`SurveyExternalOptionsService`) | A department by ID and its roles. |
| Survey coverage and assignment, organization drop downs | MIS geo levels, entity types and entities, cached in the same service (not exposed here). |

## Endpoints

All routes are versioned (`api/v{version}/...`) and return the `Response<T>` envelope. Each action needs an authenticated user. `{departmentId}`, `{id}` and `{roleId}` have the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | Needs | Success | Errors |
| --- | --- | --- | --- |
| `GET /mis/person-positions` | Authentication only | 200, the user's positions (`[]` if none) | 401 |
| `GET /mis/divisions` | Authentication only | 200, the configured divisions by ID (`[]` if none) | none beyond the common ones |
| `GET /asm` | Authentication only | 200, the user's ASM entries (`[]` if none) | 401 |
| `GET /department-access/manageable-departments` | `[AsmAuthorize(Application, AllowAny)]`; `[ClientCache]` | 200, own departments, then granted ones, each with `isGranted` | 403 |
| `GET /mis/departments` | Caller headers | 200, the caller's division's departments | 403 |
| `GET /mis/departments/{departmentId}` | Caller headers | 200 | 403, 404 |
| `GET /mis/roletypes` | Caller headers | 200, the caller's division's role types | 403 |
| `GET /mis/roles` | Caller headers | 200, the caller's division's roles | 403 |
| `GET /mis/roles/{id}` | Caller headers | 200 | 403, 404 |
| `GET /mis/roles/departments/{departmentId}` | Caller headers | 200, the department's roles | 403, 404 |
| `GET /mis/positions/roles/{roleId}` | Caller headers | 200, the role's positions | 403, 404 |

"Caller headers" means the four `x-app-*` headers must name one of the user's positions (see [Caller Headers](#caller-headers)); no module permission is checked. Those actions carry `[RequiresCallerHeaders]`, so the OpenAPI document shows the headers.

- A position holds `positionId`, `positionUuid`, `roleId`, `roleUuid`, `roleName`, `roleShortName`, `roleTypeCode`, `department` (a list of departments), `entityId`, `entityName`, `geoLevelId` and the person's ID, UUID and name parts.
- A department holds `departmentId`, `departmentUuid`, `departmentName`, `departmentCode`, `divisionId`, `wing`, `isSatsangActivityDepartment` and `isAdministrationDepartment`.
- A role holds `id`, `name`, `departmentId`, `roleTypeId`, `divisionId`, `geoLevelId` and `geoLevel`; a role type `id`, `name` and `divisionId`; a position `id`, `name`, `roleId` and `description`.
- A division holds `divisionId` and `divisionName`.
- An ASM entry holds `roleId`, `positionId` and `applicationAccess`: `moduleCode`, `moduleName`, `moduleType`, `moduleId`, `moduleTypeId` and the `has…Access` flags.

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (SSO, MIS or ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: writing anything; divisions from MIS; geo levels, entity types and entities (used inside the coverage and assignment features); a position by ID; person search; and paging.

## Business Rules

### Request Validation

No endpoint takes a query or a body, so no validator runs. The route constraints are the only input check, and the caller headers are checked as described next.

### Order of Checks on a Read

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"Endpoint needs caller headers<br/>or AsmAuthorize?"}
    C -- "no (person-positions, divisions, asm)" --> P[("MIS / ASM / configuration,<br/>cached")]
    P --> OK[200]
    C -- yes --> D{"x-app-* headers well-formed<br/>and one of the user's positions?<br/>(ICallerValidator, MIS positions)"}
    D -- no --> R403[403 Access denied]
    D -- yes --> E{"AsmAuthorize (manageable-departments):<br/>selected position has an ASM entry<br/>with any module access?"}
    E -- no --> R403b[403 Access denied]
    E -- yes --> F{"ID in the route exists<br/>in the caller's division?"}
    F -- no --> R404[404, same as a missing ID]
    F -- yes --> G[("MIS / ASM, cached")]
    G --> OK
```

The caller check runs once per request: `ICallerValidator` keeps its result in `HttpContext.Items`, so `[AsmAuthorize]`, the department scope and the controller share it.

### Caller Headers

`CallerValidator` checks, in this order, with the reason logged at Warning and never returned:

| Check | Fails with (logged reason) |
| --- | --- |
| The user is authenticated with a `pid` | "Caller is not authenticated" |
| `x-app-position-id`, `x-app-role-id` and `x-app-division-id` are each one positive integer; `x-app-department-id` is one or more, comma-separated | "Missing or invalid x-app-* headers" (MIS is not called) |
| The user holds the position (MIS `Person/Position`, cached) | "Position {id} not held by caller" |
| The position has that role | "Role {id} not held on position {id}" |
| One of the position's departments is in the division | "Division {id} not on position {id}" |
| Every department named is one of the position's | "Department not on position {id}" |

Any failure answers 403 "Access denied". A result kept for another user (the principal replaced mid-request) is ignored and the caller checked again.

### Division Scope

- MIS lists are always of the caller's division (`x-app-division-id`); no endpoint takes a division.
- `GET /mis/departments` and `GET /mis/departments/{departmentId}` read the cached list of every department, so a department by ID never calls MIS separately.
- A department or role of another division answers the same 404 as a missing ID, logged at Warning with both divisions. `roles/departments/{departmentId}` and `positions/roles/{roleId}` check their parent first and call MIS for the list only when it is in the caller's division.
- Divisions come from `MisService:Divisions` (read through `IOptionsMonitor`, so a configuration reload applies), ordered by ID.

### Manageable Departments

`GET /department-access/manageable-departments` lists the departments every feature scopes its reads and writes to (`IDepartmentAccessScopeProvider`):

| Part | Rule |
| --- | --- |
| Own | The departments of `x-app-department-id`, in header order, `isGranted: false`. |
| Granted | From the ASM `department-access` entry of the selected position and role: departments of the selected division, not already own, without repeats; `isGranted: true`. |
| Permission | `[AsmAuthorize(ModuleCode.Application, AccessType.AllowAny)]`: the selected position and role must have an ASM entry with at least one module access. `AllowAny` ignores the module code, so `APP` needs no setup in ASM. |

Only department IDs are returned; the client names them from `GET /mis/departments`. The read carries `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304. The other endpoints have no `[ClientCache]` and are sent with `no-store`.

### Reads

| Endpoint | Where | Upstream | Result |
| --- | --- | --- | --- |
| `person-positions` | `MisService.GetPersonPositionsAsync` | MIS `Person/Position` and the department list, at the same time; each position's partial departments get their UUID, division and flags from the list | Ordered by entity name. 401 "User ID not available" only when the principal has no `pid` (the SSO handler always sets it). |
| `divisions` | Controller | Configuration | Ordered by ID. |
| `asm` | `AsmService.GetApplicationSecurityAsync` | ASM `application-security` with the token | `[]` gets the message "No application security found for Person ID: {pid}". |
| `departments` | `GetAllDepartmentsAsync` | The cached department list, filtered by division | |
| `departments/{departmentId}` | `GetDepartmentByIdAsync` | The same list | 404 "Department not found" when missing or in another division. |
| `roletypes` | `GetAllRoleTypesAsync` | MIS `Division/RoleType?divId=` | |
| `roles` | `GetAllRolesAsync` | MIS `Role?divId=` | |
| `roles/{id}` | `GetRoleByIdAsync` | MIS `Role?roleId=` | 404 "Role not found" when missing or in another division. |
| `roles/departments/{departmentId}` | `GetDepartmentByIdAsync`, then `GetRolesByDepartmentIdAsync` | The department list, then MIS `Role?deptId=` | 404 "Department not found" first. |
| `positions/roles/{roleId}` | `GetRoleByIdAsync`, then `GetPositionsByRoleIdAsync` | The role, then MIS `Position?roleId=` (not cached) | 404 "Role not found" first. |
| `manageable-departments` | `IDepartmentAccessScopeProvider` | ASM `department-access` with the token | See [Manageable Departments](#manageable-departments). |

A list read answers 200 with `[]` when MIS has nothing; the messages count what was found (`Found 12 roles for division ID: 1`).

### Failures

A MIS or ASM failure (an error status, no body, `succeeded: false`, a timeout or an open circuit) is thrown as `ExternalServiceException` and answered by `ApiExceptionHandler` as 502, 503 or 504. It is never an empty list, and nothing failed is cached. The one exception is a missing single role, cached as missing for 5 minutes. A failed caller check while MIS is down is an outage too, not a 403. Retries, timeouts and circuit breakers come from HttpResilience.NET ([resilience.md](../architecture/resilience.md)); only GETs are retried, and every call here is a GET.

## Authorization and Department Scoping

| Action | Needs |
| --- | --- |
| Person positions, divisions, ASM entries | An authenticated user; no `x-app-*` headers, so a client can call them before choosing a position |
| MIS departments, role types, roles, positions | Valid caller headers (`ICallerValidator`, the request-cached check `[AsmAuthorize]` uses); no module permission |
| Manageable departments | Valid caller headers and `[AsmAuthorize(ModuleCode.Application, AccessType.AllowAny)]` |

- These endpoints don't scope to manageable departments: the MIS pickers show the caller's whole division, so a user can pick a department or role they can't manage. Each feature's write checks the department it is given against its scope.
- A department or role of another division answers 404, the same as a missing ID, so IDs cannot be probed.
- Missing or invalid caller headers answer 403 "Access denied" before any MIS call; the reason is logged, never returned.
- An ASM failure while reading department grants is an outage (503), never a silent fallback to the own departments.

Details: [asm-authorization.md](../architecture/asm-authorization.md).

## Request and Response Examples

Illustrative values; the bearer token is omitted.

Manageable departments:

```http
GET /api/v1/department-access/manageable-departments
x-app-position-id: 501
x-app-role-id: 77
x-app-division-id: 1
x-app-department-id: 30
```

```json
{
  "succeeded": true,
  "message": "Manageable departments retrieved successfully",
  "data": [
    { "departmentId": 30, "isGranted": false },
    { "departmentId": 42, "isGranted": true }
  ]
}
```

Divisions:

```http
GET /api/v1/mis/divisions
```

```json
{
  "succeeded": true,
  "message": "Divisions retrieved successfully",
  "data": [
    { "divisionId": 1, "divisionName": "North America" },
    { "divisionId": 2, "divisionName": "Australia New Zealand" }
  ]
}
```

A role of another division (the same as a missing one):

```http
HTTP/1.1 404 Not Found

{
  "succeeded": false,
  "message": "Role not found",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 404, "message": "Role with ID 912 not found." }]
}
```

Without caller headers:

```http
HTTP/1.1 403 Forbidden

{
  "succeeded": false,
  "message": "Access denied",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 403, "message": "Access denied" }]
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | `IMisService` and `IAsmService` in [Interfaces/Services](../../src/GSS.Core/Interfaces/Services/), MIS models in [Models](../../src/GSS.Core/Models/), [CacheKeys.cs](../../src/GSS.Core/Helpers/CacheKeys.cs) |
| Infrastructure | [MisService.cs](../../src/GSS.Infrastructure/Services/External/MisService.cs), [AsmService.cs](../../src/GSS.Infrastructure/Services/External/AsmService.cs) (typed HTTP clients on `HttpServiceBase`), registered in `HttpClientRegistrationExtensions` |
| Business | [MisService.cs](../../src/GSS.Business/Services/MisService.cs), [AsmService.cs](../../src/GSS.Business/Services/AsmService.cs) (mapping, ordering, caching); DTOs [PersonPositionDto.cs](../../src/GSS.Business/DTOs/PersonPositionDto.cs), [DepartmentDto.cs](../../src/GSS.Business/DTOs/DepartmentDto.cs), [RoleDto.cs](../../src/GSS.Business/DTOs/RoleDto.cs), [RoleTypeDto.cs](../../src/GSS.Business/DTOs/RoleTypeDto.cs), [PositionDto.cs](../../src/GSS.Business/DTOs/PositionDto.cs), [AsmResponseDto.cs](../../src/GSS.Business/DTOs/AsmResponseDto.cs), [ApplicationAccessDto.cs](../../src/GSS.Business/DTOs/ApplicationAccessDto.cs), [ManageableDepartmentDto.cs](../../src/GSS.Business/DTOs/ManageableDepartmentDto.cs) |
| Api | [MisController.cs](../../src/GSS.Api/Controllers/MisController.cs), [AsmController.cs](../../src/GSS.Api/Controllers/AsmController.cs), [DepartmentAccessController.cs](../../src/GSS.Api/Controllers/DepartmentAccessController.cs), [DivisionResponse.cs](../../src/GSS.Api/Models/DivisionResponse.cs), [CallerValidator.cs](../../src/GSS.Api/Authorization/CallerValidator.cs), [DepartmentAccessScopeProvider.cs](../../src/GSS.Api/Authorization/DepartmentAccessScopeProvider.cs), [AsmPermissionHandler.cs](../../src/GSS.Api/Authorization/AsmPermissionHandler.cs) |

## Testing

- Unit, `MisControllerTests`: divisions by ID and none configured; each list uses the caller's division, and an invalid caller gets 403 without a MIS call; another division's department or role 404 like a missing one, skipping the child list; empty lists 200; person positions without headers or caller check, and 401 without a user ID.
- Unit, `AsmControllerTests`: entries, an empty list, and 401 without a person ID or token.
- Unit, `DepartmentAccessControllerTests`: own then granted; an invalid caller 403.
- Unit, `CallerValidatorTests`: valid headers; a missing header or unauthenticated caller fails without MIS; position, role, division and department not held; MIS called once per request; a changed user checked again.
- Unit, `DepartmentAccessScopeProviderTests`: grants of the selected position and role in the selected division; a grant of an own department stays own; no grant; an invalid caller never calls ASM; once per request; an ASM outage propagates.
- Unit, Business `MisServiceTests` and `AsmServiceTests`:
  - Ordinal ordering, frozen results, caching per key, a missing role cached briefly.
  - Positions enriched with departments and cached until the token expires, never without an expiry.
  - ASM entries and grants cached until the given expiry without reading the token; a failure not cached.
- Unit, Infrastructure `MisServiceTests` and `AsmServiceTests`: MIS and ASM wire JSON, error statuses, `succeeded: false`, no body and malformed JSON thrown as `ExternalServiceException` without logging, an open circuit, escaping the person ID, a role matched by ID.
- Integration, `InputBoundaryIntegrationTests`: `MissingCallerHeaders_Returns403` for every caller-header endpoint; `NonPositiveDepartmentId_Returns404` (a zero or negative ID never reaches the action).

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Module code `APP` is a placeholder** (`ModuleCode.Application`). With `AllowAny` it has no effect today; replace it with the code configured in ASM before checking a real access type.
- **MIS lists are not paged.** A division's full department or role list is one response.
- **Positions by role are not cached.** Each call reaches MIS.
- **Cached MIS data is up to a day old.** A department or role type changed in MIS shows within 24 hours, a role within 12. A new role is found within 5 minutes of a miss.
- **Pickers show the whole division.** They are not limited to manageable departments.
- **Divisions are configuration.** A new MIS division needs a `MisService__Divisions__{id}` setting.

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for caller headers, department access and caching
- [sso-authentication.md](../architecture/sso-authentication.md) for sign-in, token renewal and logout
- [service-registration-layering.md](../architecture/service-registration-layering.md) for the two MIS and ASM service layers
- [resilience.md](../architecture/resilience.md) for MIS and ASM failure handling
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
