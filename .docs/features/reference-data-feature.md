# Reference Data Feature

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

Read-only lookups a client needs before and around the feature screens: the signed-in user's positions and ASM permissions, the departments they may manage, and MIS departments, roles and positions for pickers. Routes are `api/v1/mis`, `api/v1/asm` and `api/v1/department-access`. GSS proxies MIS and ASM; it stores none of this.

## Data Model

None. Data comes from MIS and ASM through the Business `MisService` and `AsmService`, which cache it (see [asm-authorization.md](../architecture/asm-authorization.md#caching)).

## Endpoints

| Method and route | ASM permission | Success | Errors |
| --- | --- | --- | --- |
| `GET /mis/person-positions` | None (authenticated only) | 200, the user's positions | 401 |
| `GET /mis/divisions` | None (authenticated only) | 200, configured divisions by ID | 401 |
| `GET /asm` | None (authenticated only) | 200, the user's ASM entries (`[]` if none) | 401 |
| `GET /department-access/manageable-departments` | `APP`, any access; `[ClientCache]` | 200, own departments first, then granted, each with `isGranted` | 403 |
| `GET /mis/departments` | Caller headers | 200, the caller's division | 403 |
| `GET /mis/departments/{departmentId}` | Caller headers | 200 | 403, 404 |
| `GET /mis/roletypes` | Caller headers | 200, the caller's division | 403 |
| `GET /mis/roles` | Caller headers | 200, the caller's division | 403 |
| `GET /mis/roles/{id}` | Caller headers | 200 | 403, 404 |
| `GET /mis/roles/departments/{departmentId}` | Caller headers | 200, the department's roles | 403, 404 |
| `GET /mis/positions/roles/{roleId}` | Caller headers | 200, the role's positions | 403, 404 |

"Caller headers" means the four `x-app-*` headers must name one of the user's positions; no module permission is checked.

## Business Rules

- **Sign-in order**: a client calls `person-positions` (and `divisions`) first to learn valid `x-app-*` values, then sends them on every other call.
- **Division scope**: MIS lists are always the caller's division (`x-app-division-id`); no division parameter is taken.
- **No probing**: a department or role in another division answers the same 404 as a missing ID. The reason is logged, never returned.
- **Generic 403**: missing or invalid caller headers answer 403 `Access denied` before any other MIS call.
- **Divisions** come from configuration (`MisService:Divisions`), not MIS.
- **MIS or ASM down**: answered as an outage (502/503/504), never as an empty list.

## Authorization and Department Scoping

`person-positions`, `divisions` and `asm` need only an authenticated user. MIS division data needs valid caller headers, checked by `ICallerValidator` (the request-cached check `[AsmAuthorize]` uses). `manageable-departments` needs any access to module `APP` (`ModuleCode.Application`, placeholder) and lists the departments every feature scopes to: own (`x-app-department-id`) plus ASM-granted. Details: [asm-authorization.md](../architecture/asm-authorization.md).

## Request and Response Examples

Illustrative values; the bearer token is omitted.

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

## Code Map

| Layer | File |
| --- | --- |
| Core | `IMisService`, `IAsmService` in `Interfaces/Services` |
| Business | [MisService.cs](../../src/GSS.Business/Services/MisService.cs), [AsmService.cs](../../src/GSS.Business/Services/AsmService.cs), DTOs (`PersonPositionDto`, `DepartmentDto`, `RoleDto`, `RoleTypeDto`, `PositionDto`, `AsmResponseDto`, `ManageableDepartmentDto`) |
| Infrastructure | [MisService.cs](../../src/GSS.Infrastructure/Services/External/MisService.cs), [AsmService.cs](../../src/GSS.Infrastructure/Services/External/AsmService.cs) |
| Api | [MisController.cs](../../src/GSS.Api/Controllers/MisController.cs), [AsmController.cs](../../src/GSS.Api/Controllers/AsmController.cs), [DepartmentAccessController.cs](../../src/GSS.Api/Controllers/DepartmentAccessController.cs), [DepartmentAccessScopeProvider.cs](../../src/GSS.Api/Authorization/DepartmentAccessScopeProvider.cs), [CallerValidator.cs](../../src/GSS.Api/Authorization/CallerValidator.cs) |

## Differences from the Legacy MVC Controller

| Legacy behavior | API |
| --- | --- |
| Selected position held in the server session | Sent on each request as `x-app-*` headers and validated against MIS |
| Dropdowns built on the server | JSON lists from these endpoints |

## Testing

- Unit: `MisControllerTests` (division scoping, generic 403), `AsmControllerTests`, `DepartmentAccessControllerTests`, `DepartmentAccessScopeProviderTests`, and `MisServiceTests` / `AsmServiceTests` for both the Business (caching) and Infrastructure (HTTP) services.
- Integration: `InputBoundaryIntegrationTests.MissingCallerHeaders_Returns403`.

## Known Limits

- **Module code `APP`** is a placeholder; replace it with the code configured in ASM.
- **MIS lists are not paged**: a division's full department or role list is one response.
- **Positions by role are not cached**: each call reaches MIS.

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for caller headers, department access and caching
- [sso-authentication.md](../architecture/sso-authentication.md) for sign-in, token renewal and logout
- [service-registration-layering.md](../architecture/service-registration-layering.md) for the two MIS/ASM service layers
- [resilience.md](../architecture/resilience.md) for MIS/ASM failure handling
