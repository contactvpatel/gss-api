# Questions Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Formatted Question Types](#formatted-question-types)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Differences from the Legacy MVC Controller](#differences-from-the-legacy-mvc-controller)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A question is the unit a survey template is built from. It has a text, a question type and one owning department. This slice replaces `QuestionController` of the legacy MVC app with a REST resource at `api/v1/questions`. It follows the same conventions as the section slice ([sections-feature.md](sections-feature.md)).

## Data Model

The feature uses existing `dbo` tables (migration `GSS-002`) plus the `Question.Settings` column (migration `GSS-016`).

| Table | Use |
| --- | --- |
| `dbo.Question` | The resource. `Name` is `nvarchar(512)`; `QuestionTypeId` is a `dbo.Code` ID; `DepartmentId` is an MIS department (no foreign key). `LanguageMetadata` (`nvarchar(max)`) holds the translations as legacy JSON, e.g. `{"gu":{"Name":"..."}}`. |
| `dbo.Question.Settings` | `nvarchar(max)`, nullable: the type's options as JSON, e.g. `{"decimalPlaces":0,"currencyCode":"INR"}`. The legacy app never writes it. |
| `dbo.Code`, `dbo.CodeGroup` | Read only: the codes of the `QuestionTypeId` group are the question types. The formatted types are added by the seed `GSS-018` (every environment, by name, never by a fixed `CodeId`). The seed `GSS-020` renames `Reorder Response Options` to `Ranking` (same `CodeId`), and the migration `GSS-019` makes `SurveyDataAnalysis` match the new name; the legacy app matches it too, so the four release together. |
| `dbo.Response`, `dbo.QuestionResponse` | Written only for a single-checkbox question (see [Business Rules](#business-rules)). Responses are managed by their own slice, [responses-feature.md](responses-feature.md). |

## Endpoints

All routes are versioned (`api/v{version}/questions`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `QUE`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /questions` | View | 200, list ordered by text (`[]` if none); `[ClientCache]` | 403 |
| `GET /questions/types` | View | 200, question types in display order; `[ClientCache]` | 403 |
| `GET /questions/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /questions` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409 |
| `PUT /questions/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `GET /questions/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `DELETE /questions/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |

Not exposed: PATCH, batch create/update/delete and paging.

## Business Rules

Enforced in `QuestionService` through the `EntityServiceBase` hooks, so every write path runs them:

- **Question type exists** (create, update): the type ID must be an active code of the `QuestionTypeId` group, else 400.
- **Unique text** (create, update): no other active question of the same department **and** question type has the text, else 409. On update the rule runs on the values the row will have and ignores the row itself.
- **Delete guard**: a question used by a non-deleted `dbo.SurveyTemplate` row cannot be deleted, else 409. Neither can a question that a non-deleted survey has collected answers to, even after it was removed from that survey (409): the legacy exports leave out the answers to a deleted question.
- **Used by surveys**: a non-deleted survey uses a question when the question is on it, or when it has collected answers to the question (even after the survey question was removed).
- **Type and department of a used question** (update): neither can change, else 409. The survey's settings, rules and answers fit the type, and in another department the question would lose its responses. Sending the stored value is not a change. Text and translations can still change; the surveys show the new values at once.
- **Surveys using a question**: `GET /questions/{id}/surveys` names, by survey name, the surveys of the caller's manageable departments that use it and only counts those of other departments. A client calls it to warn before a change. The API itself does not ask for confirmation.
- **Validation**: `Name` required up to 512 characters, `QuestionTypeId > 0`, `DepartmentId > 0`; on update each field is checked only when present.
- **Translations** (`translations` on create, update and read): a map of language code to `{ name }`. Only `gu` is supported, `name` is required up to 512 characters. The API stores the legacy JSON shape, so the legacy app still reads it. On update, omitted or null keeps the stored translations and `{}` removes them. Unreadable stored JSON reads as no translations.
- **Settings** (`settings` on create, update and read): `decimalPlaces` 0 to 6 (Decimal and Currency; default 2), `currencyCode` three ASCII letters, stored upper-case (Currency; default `USD`), `termsText` at most 4000 characters and `termsUrl` an absolute `https` address of at most 2000 characters (Consent), `ratingCount` 3 to 10 (Rating Star; default 5) and `ratingIcon` `star`, `heart` or `thumb`, stored lower-case (Rating Star; default `star`), else 400. A setting the type does not use is stored and ignored. On update, omitted or null keeps the stored settings and `{}` removes them. Unreadable stored JSON reads as no settings. The settings belong to the question, so every survey using it shares them.
- **Single-checkbox options**: `POST` goes through `CreateWithOptionsAsync`. For the `Single Checkbox` type it creates the department's `Checked` and `Unchecked` responses (reusing an existing active response of that name) and links them to the question with display order 1 and 2, in the same transaction as the question. `PUT` goes through `UpdateWithOptionsAsync`: when the type changes (possible while no survey uses the question), the question's responses are removed unless both types are list types other than `Single Checkbox`, and a change to `Single Checkbox` then adds its `Checked` and `Unchecked` options, all in one transaction.

### Formatted Question Types

Eight types answer with a typed or drawn value in a fixed form. They take no options or regular expressions. The answer form (gss-ui) checks the form in the browser, and `SurveyLaunchService` checks it again on save through `SurveyAnswerFormats`, refusing the whole save with 400 `Question {id}: {message}`. A blank answer is not checked there: required answers are still checked only in the browser (gap D1). The same check refuses a Rating Star answer that is not a whole number from 0 (none chosen, as the legacy app stores it) to the rating's count: its options' count when it has any, else `ratingCount` (default 5).

| Type | Answer control | Stored `SurveyResponseAnswer.Value` | Server check |
| --- | --- | --- | --- |
| Number | text box, numeric keypad | `-12` | optional minus, 1 to 15 ASCII digits |
| Decimal | text box, decimal keypad | `1234.50` | optional minus, at most `decimalPlaces` fraction digits; no grouping |
| Currency | text box with the currency code, decimal keypad | `1234.50` (the amount only) | as Decimal, never negative |
| Email | email box | as typed | the browser's email rule plus a dot in the domain; at most 254 characters |
| Phone | phone box | as typed | digits, spaces, `+ ( ) . -`; 7 to 15 digits |
| Date Time | date-and-time box | `MM/dd/yyyy hh:mm AM` (the respondent's wall-clock time, as Date and Time store theirs) | that exact form |
| Signature | a pad and Clear | `data:image/png;base64,...` (600 × 180) | a PNG data URL of at most 200,000 characters |
| Consent | a check box, the terms and a link | `Agreed`, nothing when not ticked | exactly `Agreed` |

Reports read Signature answers through `vw_ResponseValues` and `GetResponseValue`, which migration `GSS-017` extends: `Signed`. Every other type reads its stored value as before.

The legacy app reads the same code table, so these types also appear in its type picker. It was built before them, so create and answer questions of these types in GSS.

Not built, by decision (2026-12-07): Name, Address, Geolocation and Barcode Scan. A Text Box per part takes a name or an address, and a Text Box takes a typed place or code; Geolocation would need the browser's location permission (and `allow="geolocation"` on every host's iframe), and scanning the camera and the Barcode Detection API, which most browsers lack. Gaps C10 and C13 of [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md#c-question-types) record it.

## Authorization and Department Scoping

The module code `QUE` (`ModuleCode.Questions`) is the legacy app's code; confirm it in ASM before deploying. Scoping is identical to sections: callers work in their manageable departments (own plus ASM-granted), another department's question answers 404, and a department outside the caller's answers 404 on create and move.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
POST /api/v1/questions
Idempotency-Key: 2c9e7a41-5f0b-4b8d-a6e3-71d4c0f9b2a5

{ "name": "How often do you attend?", "questionTypeId": 14, "departmentId": 30, "translations": { "gu": { "name": "તમે કેટલી વાર હાજરી આપો છો?" } } }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/questions/41
```

A duplicate text in the same department and type answers `409`.

## Code Map

| Layer | File |
| --- | --- |
| Core | [Question.cs](../../src/GSS.Core/Entities/Question.cs), [Response.cs](../../src/GSS.Core/Entities/Response.cs), [QuestionResponse.cs](../../src/GSS.Core/Entities/QuestionResponse.cs), [IQuestionRepository.cs](../../src/GSS.Core/Interfaces/IQuestionRepository.cs) |
| Business | [QuestionSettings.cs](../../src/GSS.Business/Helpers/QuestionSettings.cs), [QuestionSettingsValidator.cs](../../src/GSS.Business/Validators/QuestionSettingsValidator.cs), [QuestionTypeNames.cs](../../src/GSS.Business/Helpers/QuestionTypeNames.cs), [SurveyAnswerFormats.cs](../../src/GSS.Business/Helpers/SurveyAnswerFormats.cs), [QuestionService.cs](../../src/GSS.Business/Services/QuestionService.cs), [DTOs](../../src/GSS.Business/DTOs/QuestionDto.cs), [validators](../../src/GSS.Business/Validators/CreateQuestionDtoValidator.cs), [QuestionMappingConfig.cs](../../src/GSS.Business/Mappings/QuestionMappingConfig.cs) |
| Infrastructure | [QuestionRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionRepository.cs), [ResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/ResponseRepository.cs), [QuestionResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionResponseRepository.cs) |
| Api | [QuestionController.cs](../../src/GSS.Api/Controllers/QuestionController.cs), `ModuleCode.Questions` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` | `GET /questions`, scoped by the caller's departments; the question type name comes from `GET /questions/types` |
| `Editor(id)` GET (form, type and department dropdowns) | `GET /questions/{id}` plus `GET /questions/types`; departments come from MIS |
| `Editor` POST (create when id is 0, else update) | Separate `POST` and `PUT`; the audit user is the authenticated user |
| `Delete` returning `ok` / `error` text | `DELETE` with 204, 404 or 409; refuses a question used by active survey templates or with collected answers |
| `Validate` returning `ok` / `error` text | Duplicate check runs inside create and update (409) |
| Create needed both Create and Update rights | Each action needs only its own permission |

## Testing

- Unit: `QuestionServiceTests` (rules, single-checkbox options) and `QuestionControllerTests` (department scoping and result mapping); `MapsterConfigurationTests` compiles the strict mappings; `QuestionSettingsTests` (JSON and validation) and `SurveyAnswerFormatsTests` (every stored format).
- Architecture: `RepositorySqlTests` checks the repositories build SQL from constants; `SeedScriptTests.QuestionTypeSeed_InsertsEachTypeByNameOnlyWhenMissing` checks the type seed and `RankingSeed_OnlyRenamesTheQuestionType` the rename.
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests` covers the surveys-of-a-question query; `QuestionTypeIntegrationTests` runs the type seed and the Ranking rename after the reference data (twice each) and reads Signature answers through `GetResponseValue`; `LegacySurveyEntryApiIntegrationTests.AnswerNotInItsTypesFormat_IsRefused_AndTheTypesSettingsReachTheForm` covers settings reaching the form and the save check. The other repository members have no integration test yet.

## Known Limits

- **No database uniqueness**: the unique-text rule is checked in the service; two concurrent creates can both pass.
- **The delete, type and department guards are not atomic**: a survey template created between the check and the write is not caught.
- **Answers of deleted surveys do not count**: a question whose only answers belong to deleted surveys can be deleted once no survey template uses it.
- **Options are managed elsewhere**: response texts are the [responses](responses-feature.md) slice; linking and ordering a question's options is the [question responses](question-responses-feature.md) slice.

## References

- [sections-feature.md](sections-feature.md) for the sibling slice this follows
- [responses-feature.md](responses-feature.md) for the response texts a question links to
- [question-responses-feature.md](question-responses-feature.md) for linking and ordering a question's options
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
