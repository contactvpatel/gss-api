# Surveys Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
- [Question Layout](#question-layout)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Differences from the Legacy MVC Controller](#differences-from-the-legacy-mvc-controller)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

This slice replaces the survey list and the first two steps (basic information and template) of the legacy MVC survey wizard. A client creates an inactive survey, picks existing questions from the question bank, sets each question's options and arranges them one or two per row. Every step is saved to the database, so a survey can be left and resumed. Field rules, languages, publishing, schedule, owners, coverage, clone and assign are not exposed yet.

## Data Model

The feature uses the legacy `dbo` tables (migration `GSS-002`) plus one column added by migration `GSS-006`.

| Table | Use |
| --- | --- |
| `Survey` | Basic information. `IsActive = 0` for a new survey. |
| `SurveyTemplate` | A question on a survey: `IsMandatory`, `Remarks` (`varchar(250)`), `SectionId`, `QuestionOrder`, and `LayoutRow int NULL` (new). |
| `SurveyTemplateRegularExpression` | A validation of a survey question: expression and message. |
| `Code`, `CodeGroup` | Picker values, matched by group name. |
| `Question`, `QuestionResponse`, `Response` | Read only: the question bank. |
| `SurveyFieldRule` and its condition and action tables | Read only: a question used by a rule cannot be removed. |

All deletes are soft (`IsDeleted = 1`). Audit columns are written by the repository base.

## Endpoints

All routes are under `api/v{version}/surveys` and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown (module `SUR`).

| Method and route | Permission | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys` | View | 200, ordered by name (`[]` if none); `[ClientCache]` | 403 |
| `GET /surveys/lookups` | View | 200, picker values; `[ClientCache]` | 403 |
| `GET /surveys/{id}` | View | 200 with `surveyTypeId` and names; `[ClientCache]` | 403, 404 |
| `POST /surveys` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404 |
| `PUT /surveys/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `DELETE /surveys/{id}` | Delete | 204 (also when already deleted) | 403, 404 |
| `GET /surveys/{id}/available-questions` | View | 200, question bank; `[ClientCache]` | 403, 404 |
| `GET /surveys/{id}/questions` | View | 200, layout order with `row`; `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/questions` | Update | 201, the added questions; `[Idempotent]` | 400, 403, 404, 409 |
| `PUT /surveys/{id}/questions/{surveyTemplateId}` | Update | 204 | 400, 403, 404, 409 |
| `DELETE /surveys/{id}/questions/{surveyTemplateId}` | Update | 204 (also when already removed) | 403, 404, 409 |
| `PUT /surveys/{id}/layout` | Update | 204 | 400, 403, 404, 409 |

The lists are not paged.

## Business Rules

Basic information (`SurveyService`):

- The sub-type is active and belongs to an active survey type of the survey's department, else 400.
- Assignment type and anonymity are active codes of `SurveyAssignmentTypeId` and `SurveyAnonymousTypeId`, else 400.
- A referenced value is checked only when it is new or changed, so a legacy survey with retired values stays editable.
- Names are not unique.
- A survey with questions cannot change department (409).
- A new survey is inactive and single-language. Basic-information requests never change `IsActive` or the language columns.
- Delete soft-deletes the survey row only.

Survey questions (`SurveyQuestionService`):

- Added questions must be active questions of the survey's department (400) and not already on it (409). They are placed in the given order, optional, one per row, after the last question of the chosen section (at the end when it has none), and the questions below move down. A section must be an active section of the department (400).
- `remarks` accepts only characters of code page 1252 (English and Western European), because the column is `varchar` (400 otherwise).
- A survey takes at most 1000 questions.
- A settings update replaces `isMandatory`, `remarks` and the validations. `isMandatory` and `validations` must be sent (an empty list removes all validations). A newly used regular expression must be active; an existing link to a deleted one can stay.
- A question used by a field rule of the survey cannot be removed (409 naming the rules).

Each write changes only its own columns (plus the audit columns), so it never puts back an older value of the rest, including a change the legacy app made meanwhile:

| Write | Columns |
| --- | --- |
| Basic information | `Survey`: name, description, sub-type, department, assignment type, anonymity, data-dump flag (never `IsActive` or the language columns) |
| Question settings | `SurveyTemplate`: `IsMandatory`, `Remarks` |
| Adding questions (rows moved down) | `SurveyTemplate`: `QuestionOrder` |
| Layout | `SurveyTemplate`: `QuestionOrder`, `SectionId`, `LayoutRow` |

Each question write runs in one transaction that first takes an update lock on the `Survey` row, so two writers of one survey run one after the other.

## Question Layout

`PUT /surveys/{id}/layout` sends every row of the survey, first to last. A row has one or two `surveyTemplateIds` and an optional `sectionId`.

- The layout names each current question exactly once, else 409: the survey changed since it was loaded.
- The rows of a section, including "no section", follow each other (400). A section the stored order already splits (the legacy app orders without regard to sections) may stay split, but not into more parts.
- A section is an active section of the department, or the one the question already has (400).

Saved as `QuestionOrder` (1, 2, 3... across the survey, left before right), `SectionId`, and `LayoutRow`: the row number for both questions of a two-question row, null otherwise. Only changed rows are written.

Read rule: rows are ordered by `QuestionOrder`, then `SurveyTemplateId`. Two consecutive questions share a row when they have the same non-null `LayoutRow` and the same section; anything else is its own row. Legacy data (no `LayoutRow`) therefore reads as one question per row, and an order change or insert made by the legacy app cannot produce a row wider than two.

Sections have no stored order: a section appears where its first question is. Showing one question per row on phones is the client's job.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) is a placeholder: confirm the ASM code before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md).

Callers work only inside their manageable departments (own plus ASM-granted):

- The list returns only surveys of those departments.
- Every route with a survey ID answers 404 for another department's survey, the same response as a missing ID.
- Create, and a department change, answer 404 for a department outside the scope.
- A question route answers 404 for a survey question of another survey.

## Request and Response Examples

Illustrative values; headers other than `Idempotency-Key` are omitted.

```http
POST /api/v1/surveys/12/questions
Idempotency-Key: 8a2d1c54-6a1f-4d0e-9a53-2b8f0c3e7a11

{ "questionIds": [41, 42], "sectionId": 3 }
```

```http
PUT /api/v1/surveys/12/layout

{ "rows": [ { "sectionId": 3, "surveyTemplateIds": [101, 102] } ] }
```

```http
HTTP/1.1 204 No Content
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [Survey.cs](../../src/GSS.Core/Entities/Survey.cs), [SurveyTemplate.cs](../../src/GSS.Core/Entities/SurveyTemplate.cs), [SurveyTemplateRegularExpression.cs](../../src/GSS.Core/Entities/SurveyTemplateRegularExpression.cs), [ISurveyRepository.cs](../../src/GSS.Core/Interfaces/ISurveyRepository.cs), [ISurveyTemplateRepository.cs](../../src/GSS.Core/Interfaces/ISurveyTemplateRepository.cs) |
| Business | [SurveyService.cs](../../src/GSS.Business/Services/SurveyService.cs), [SurveyQuestionService.cs](../../src/GSS.Business/Services/SurveyQuestionService.cs), [SurveyLayout.cs](../../src/GSS.Business/Helpers/SurveyLayout.cs), [SurveyMappingConfig.cs](../../src/GSS.Business/Mappings/SurveyMappingConfig.cs) |
| Infrastructure | [SurveyRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyRepository.cs), [SurveyTemplateRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTemplateRepository.cs), [SurveyTemplateRegularExpressionRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTemplateRegularExpressionRepository.cs), [migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-120000-GSS-006-SurveyTemplate-LayoutRow.sql) |
| Api | [SurveyController.cs](../../src/GSS.Api/Controllers/SurveyController.cs), [SurveyQuestionController.cs](../../src/GSS.Api/Controllers/SurveyQuestionController.cs), `ModuleCode.Surveys` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Differences from the Legacy MVC Controller

| Legacy behavior | API |
| --- | --- |
| Wizard state held in the server session | Every step reads and writes the database by survey ID |
| `BasicInfo` with an "Active" switch | Activation is not part of basic information (publish comes later) |
| Dropdown HTML built on the server | `GET /surveys/lookups` and JSON lists |
| `UpdateTemplateQuestionOrder` (order only) | `PUT /surveys/{id}/layout` (order, sections, rows) |
| `AddSurveyTemplateRegularExpression` and delete, one at a time | Validations replaced with the question's settings |
| `Clone` and deletes recording user `1` | Audit user comes from the authenticated user |
| Step actions needed both Create and Update rights | Each action needs one permission |

## Testing

- Unit: `SurveyLayoutTests` (row rules), `SurveyServiceTests`, `SurveyQuestionServiceTests`, `SurveyQuestionValidatorTests`, `SurveyControllerTests`, `SurveyQuestionControllerTests`.
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests` (including the survey lock), `SurveyTemplateRepositoryIntegrationTests`, `SurveyLayoutMigrationIntegrationTests` and `SurveyQuestionApiIntegrationTests` (end to end, with ASM permission and department scope faked).

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Survey-taking app**: it must read `LayoutRow`, or two-per-row shows only in the builder.
- **Module code**: `SUR` is unconfirmed.
- **Deleted surveys keep their questions**: their `SurveyTemplate` rows stay active, so those questions and sections still cannot be deleted.
- **No database uniqueness**: "a question once per survey" is enforced under the survey lock by this API only.
- **Department change**: the "no questions" check is not under the survey lock, so a question added at the same moment can slip through.
- **Legacy writes**: the legacy app does not take the survey lock.

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
- [dbup-migrations.md](../guides/dbup-migrations.md) for the migration rules
- [survey-sub-types-feature.md](survey-sub-types-feature.md) for the classification a survey belongs to
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
