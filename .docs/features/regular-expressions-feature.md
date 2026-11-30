# Regular Expressions Feature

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

A regular expression is a reusable validation pattern with its failure message, which survey templates attach to questions. This slice replaces `RegularExpressionController` of the legacy MVC app with a REST resource at `api/v1/regular-expressions`. Unlike [survey types](survey-types-feature.md) and [sections](sections-feature.md), regular expressions belong to no department: every caller with the module permission sees and changes all of them.

## Data Model

The feature uses the existing `dbo.RegularExpression` table (migration `GSS-002`); it adds no migration.

| Column | Type | Notes |
| --- | --- | --- |
| `RegularExpressionId` | `int identity` | Primary key. |
| `Name` | `varchar(100)` | Required. Unique among the active rows, compared case-insensitively. |
| `Description` | `varchar(500)` | Optional. |
| `Pattern` | `varchar(500)` | Required, a valid regular expression. |
| `ValidationMessage` | `nvarchar(500)` | Required. |
| `LanguageMetadata` | `nvarchar(max)` | Translations as legacy JSON, `{"gu":{"ValidationMessage":"..."}}`; null when none. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | audit columns | Written by the repository base. `LastUpdated` is also returned as `lastUpdated` (UTC) on every record for the grid. |

The duplicate-name lookup sends `Name` as an ANSI `DbString`.

## Endpoints

All routes are versioned (`api/v{version}/regular-expressions`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `REGX`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /regular-expressions` | View | 200, list ordered by ID; `[ClientCache]` | 403 |
| `GET /regular-expressions/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /regular-expressions` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 409 |
| `PUT /regular-expressions/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `GET /regular-expressions/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `DELETE /regular-expressions/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

## Business Rules

Enforced in `RegularExpressionService` through the `EntityServiceBase` hooks:

- **Unique name** (create, update): no other active regular expression has the name, else 409.
- **Delete guard**: a regular expression used by a non-deleted `dbo.SurveyTemplateRegularExpression` row cannot be deleted, else 409 naming the IDs.
- **Surveys using an expression**: `GET /regular-expressions/{id}/surveys` names, by survey name, the non-deleted surveys of the caller's manageable departments that validate a question with it, and only counts the others. A change of pattern or message applies to them at once, so a client calls it to warn first. The API itself does not refuse or ask for confirmation.
- **Validation**: `Name` up to 100 characters, `Description` up to 500, `Pattern` and `ValidationMessage` required up to 500. The pattern must compile as a .NET regular expression (probed with a one-second timeout), else 400.
- **Translations** (`translations` on create, update and read): a map of language code to `{ validationMessage }`. Only `gu`, the message required up to 500 characters, stored in the legacy shape. On update, omitted or null keeps the stored translations and `{}` removes them. Unreadable stored JSON reads as no translations. A survey question keeps its own validation message, so a translation changes no survey and needs no warning.

## Authorization and Department Scoping

The module code `REGX` (`ModuleCode.RegularExpressions`) is the legacy app code; confirm it in ASM before deploying. See [asm-authorization.md](../architecture/asm-authorization.md). There is no department scoping, except that the surveys listing names only surveys of the caller's manageable departments.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
POST /api/v1/regular-expressions
Idempotency-Key: 6b2e9f14-3c7a-4d51-8e02-9a4f1c7d3b58

{ "name": "Postal code", "pattern": "^[0-9]{5}$", "validationMessage": "Enter a 5-digit postal code." }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/regular-expressions/9
```

A pattern that does not compile answers `400`; a duplicate name `409`.

## Code Map

| Layer | File |
| --- | --- |
| Core | [RegularExpression.cs](../../src/GSS.Core/Entities/RegularExpression.cs), [IRegularExpressionRepository.cs](../../src/GSS.Core/Interfaces/IRegularExpressionRepository.cs) |
| Business | [RegularExpressionService.cs](../../src/GSS.Business/Services/RegularExpressionService.cs), [IRegularExpressionService.cs](../../src/GSS.Business/Services/Interfaces/IRegularExpressionService.cs), [DTOs](../../src/GSS.Business/DTOs/RegularExpressionDto.cs), [validators](../../src/GSS.Business/Validators/CreateRegularExpressionDtoValidator.cs), [RegularExpressionMappingConfig.cs](../../src/GSS.Business/Mappings/RegularExpressionMappingConfig.cs) |
| Infrastructure | [RegularExpressionRepository.cs](../../src/GSS.Infrastructure/Repositories/RegularExpressionRepository.cs), registered in `DataAccessExtensions` |
| Api | [RegularExpressionController.cs](../../src/GSS.Api/Controllers/RegularExpressionController.cs), `ModuleCode.RegularExpressions` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` | `GET /regular-expressions` |
| `Editor(id)` GET | `GET /regular-expressions/{id}` |
| `Editor` POST (create when id is 0, else update) | Separate `POST` and `PUT`; the audit user comes from the authenticated user |
| `Delete` returning `ok` / `error` text | `DELETE` with 204, 404 or 409; refuses an expression survey templates use |
| `Validate` returning `ok` / `error` text | Duplicate-name check runs inside create and update (409) |
| Pattern never checked (the check was commented out) | A pattern that does not compile is a 400 |
| Translations edited as a hidden JSON field | `translations` map, validated (400) |
| Create needed both Create and Update rights | Each action needs only its own permission |

## Testing

- Unit: `RegularExpressionServiceTests` (rules), `RegularExpressionDtoValidatorTests` (lengths and pattern check) and `RegularExpressionTranslationsTests` (JSON shape and validator).
- Architecture: `RepositorySqlTests` checks that the repository builds its SQL from constants.
- Integration: `TranslationColumnsIntegrationTests` writes and reads `LanguageMetadata`; the other repository members have no integration test yet.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-name rule is checked in the service; two concurrent creates can both pass.
- **The delete guard is not atomic**: a template created between the check and the delete is not caught.
- **Dialect**: the server checks the pattern with .NET; the UI evaluates it with JavaScript, so a few constructs differ.

## References

- [sections-feature.md](sections-feature.md) and [survey-types-feature.md](survey-types-feature.md) for the department-owned slices
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
