# Surveys Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
- [Question Layout](#question-layout)
- [Field Rules](#field-rules)
- [Languages](#languages)
- [Schedule](#schedule)
- [Owners](#owners)
- [Coverage](#coverage)
- [MIS Data](#mis-data)
- [Progress and Publishing](#progress-and-publishing)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Differences from the Legacy MVC Controller](#differences-from-the-legacy-mvc-controller)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

This feature replaces the survey list and the seven steps (basic information, template, field rules, languages, schedule, owners and coverage) of the legacy MVC survey wizard, and adds wizard progress and publishing. A client creates an inactive survey, picks existing questions from the question bank, sets each question's options, arranges them one or two per row, adds rules that show or hide questions, translates the survey and publishes it. A Karyakar Report survey also gets a schedule, owner roles and coverage first. Every step is saved to the database, so a survey can be left and resumed. Clone and assign are not exposed yet.

## Data Model

The feature uses the legacy `dbo` tables (migration `GSS-002`), one column added by migration `GSS-006` and the `SurveyId` indexes added by migration `GSS-007`.

| Table | Use |
| --- | --- |
| `Survey` | Basic information. `IsActive = 0` for a new survey. |
| `SurveyTemplate` | A question on a survey: `IsMandatory`, `Remarks` (`varchar(250)`), `SectionId`, `QuestionOrder`, and `LayoutRow int NULL` (new). |
| `SurveyTemplateRegularExpression` | A validation of a survey question: expression and message. |
| `Code`, `CodeGroup` | Picker values, matched by group name. |
| `Question`, `QuestionResponse`, `Response` | Read only: the question bank. |
| `SurveyFieldRule`, `SurveyFieldRuleCondition`, `SurveyFieldRuleAction` | Field rules. `Name` and `ResponseValue` are `varchar`. |
| `SurveySchedule` | A Karyakar Report's geo level, dates (`date`), frequency and on-demand switch. |
| `SurveyOwner` | An owner role (MIS role ID) of type `Primary` or `Secondary`. |
| `SurveyEntity` | A coverage row: geo level, entity type and entity (MIS IDs; null means every one). |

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
| `GET /surveys/{id}/rules` | View | 200, by name (`[]` if none); `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/rules` | Update | 201, the rule; `Location` is the rule list; `[Idempotent]` | 400, 403, 404 |
| `PUT /surveys/{id}/rules/{ruleId}` | Update | 204 | 400, 403, 404 |
| `DELETE /surveys/{id}/rules/{ruleId}` | Update | 204 (also when already deleted) | 403, 404 |
| `GET /surveys/{id}/languages` | View | 200; `[ClientCache]` | 403, 404 |
| `PUT /surveys/{id}/languages` | Update | 204 | 400, 403, 404 |
| `GET /surveys/{id}/schedule` | View | 200, `schedule` (null when none) and `geoLevels`; `[ClientCache]` | 403, 404 |
| `PUT /surveys/{id}/schedule` | Update | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/owners` | View | 200; `[ClientCache]` | 400, 403, 404 |
| `PUT /surveys/{id}/owners` | Update | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/coverage` | View | 200, rows with names; `[ClientCache]` | 403, 404 |
| `GET /surveys/{id}/coverage/options` | View | 200, picker lists; `[ClientCache]` | 400, 403, 404, 409 |
| `POST /surveys/{id}/coverage` | Update | 200, `added` and `skipped` | 400, 403, 404, 409 |
| `DELETE /surveys/{id}/coverage/{surveyEntityId}` | Update | 204 (also when already deleted) | 403, 404, 409 |
| `GET /surveys/{id}/progress` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/publish` | Update | 204 (also when already published) | 403, 404, 409 |
| `POST /surveys/{id}/unpublish` | Update | 204 (also when not published) | 403, 404 |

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
| Languages | `Survey`: `EnableMultiLanguage`, `PrimaryLanguageId`, `LanguageMetadata` |
| Publish, unpublish | `Survey`: `IsActive` |
| Schedule | `SurveySchedule`: every column of the survey's one schedule |
| Owners, coverage | Rows are added and soft-deleted, never rewritten |

Each write to a survey's questions, rules, languages, schedule, owners, coverage or active state runs in one transaction that first takes an update lock on the `Survey` row, so two writers of one survey run one after the other.

## Question Layout

`PUT /surveys/{id}/layout` sends every row of the survey, first to last. A row has one or two `surveyTemplateIds` and an optional `sectionId`.

- The layout names each current question exactly once, else 409: the survey changed since it was loaded.
- The rows of a section, including "no section", follow each other (400). A section the stored order already splits (the legacy app orders without regard to sections) may stay split, but not into more parts.
- A section is an active section of the department, or the one the question already has (400).

Saved as `QuestionOrder` (1, 2, 3... across the survey, left before right), `SectionId`, and `LayoutRow`: the row number for both questions of a two-question row, null otherwise. Only changed rows are written.

Read rule: rows are ordered by `QuestionOrder`, then `SurveyTemplateId`. Two consecutive questions share a row when they have the same non-null `LayoutRow` and the same section; anything else is its own row. Legacy data (no `LayoutRow`) therefore reads as one question per row, and an order change or insert made by the legacy app cannot produce a row wider than two.

Sections have no stored order: a section appears where its first question is. Showing one question per row on phones is the client's job.

## Field Rules

A rule has a name (50), a logical operator (match any or all), conditions (`questionId`, `comparisonOperatorId`, and `responseId` or `responseValue` up to 500) and actions (`questionId`, `actionId`), with 1 to 1000 of each. `name` and `responseValue` accept only code page 1252 characters (400 otherwise). `POST` and `PUT` send the whole rule.

A requested row equal in every value to a stored row of the rule (a blank and a missing `responseValue` are equal) is **unchanged**: the stored row keeps its ID and is not checked, so legacy rules stay editable. Each stored row matches one requested row. Unmatched stored rows are soft-deleted and unmatched requested rows are new (400 when broken):

- The question is on the survey.
- The comparison operator or action is an active code of its group. The logical operator is checked when new or changed.
- A `Multiple CheckBox` question allows `Contains` and `Not Contains`; other types allow `Equal` and `Not Equal`.
- A question with responses needs one of its `responseId`s and no value; other questions need only a `responseValue`.
- A question has one action in a rule, and is not both a condition and an action of it.

Deleting a rule soft-deletes its conditions and actions. A save that changes nothing writes nothing. `SurveyTemplate.IsConditional` is never written (production data holds 0 everywhere).

## Languages

`PUT` sends `enableMultiLanguage` and, when true, `primaryLanguageId` (an active `PrimaryLanguageId` code, checked when changed) and `translations` (required, may be empty): only `gu`, with `name` (250) and `description` (512), both required. A translation is allowed whatever the primary language is.

`Survey.LanguageMetadata` holds the legacy JSON `{"gu":{"Name":"...","Description":"..."}}`, with Gujarati and markup unescaped. Languages and properties the API does not know are kept. Text that cannot be read (not JSON, not an object, a repeated property, or half of a Unicode character pair anywhere in it) reads as no translations and is replaced by the next save. Switching multi-language off clears the primary language and stores `{}`.

## Schedule

Schedule, owners and coverage apply to a `Karyakar Report` survey only: a write on another survey is 409, a read works for any. Their writes read MIS before the transaction; if the survey's department changes in between, the answer is 409. A department MIS does not know is 400 on a schedule, owner or coverage save and on coverage options, and gives empty lists and null names on other reads (deleting a coverage row needs no MIS).

`PUT` sends `geoLevelId`, `startDate`, `endDate`, `surveyFrequencyTypeId` and `allowOnDemandSurveyCreation`.

- `startDate` is before `endDate`.
- The frequency (an active `SurveyFrequencyTypeId` code) and geo level are checked only when new or changed, so a legacy schedule stays editable.
- A selectable geo level is one the department's division names `Region`, `Center`, `Center/Hari Mandir`, `Zone` or `Parasabha`.
- The geo level cannot change while the survey has coverage rows (409), because they were built for that level.
- A survey has one schedule. Where legacy data has two, the lowest ID is read and saved, and a save deletes the others.

## Owners

`PUT` sends `primaryRoleId` and 1 to 999 distinct `secondaryRoleIds` that do not include the primary. A role that is not already an owner of that type must be a role of the survey's department (400). Stored owners sent again are kept as they are. `GET` returns role IDs only; role names and geo levels come from the department roles endpoint.

## Coverage

What can be picked depends on the geo level of the schedule (409 without a selectable one). A center schedule takes regions, center types and centers; a zone schedule also takes zones; a region schedule takes regions only.

`GET .../coverage/options` takes `regionIds`, `centerTypeIds` and `centerIds` and returns `regions`, `centerTypes`, `centers` and `zones`. Centers narrow to the picked regions and types. Zones narrow to the picked centers, else to the centers of the picked types, else to the picked regions.

`POST` takes the four ID lists; a missing or empty list means every one. Each picked ID must exist in MIS at its level of the division (400). A picked center or zone need not lie inside a picked region, as in the legacy app. The first matching line makes the rows (at most 1000):

| Schedule level | Selection | Rows (geo level, entity type, entity) |
| --- | --- | --- |
| Zone | Zones picked | (zone, -, each zone) |
| Center or zone | Centers picked | (center, -, each center) |
| Center | Center types picked, no regions | (center, each type, -) |
| Zone | Center types picked, no regions | Rejected, 400: the legacy assignment ignores such rows |
| Center or zone | Center types and regions picked | (region, each type, each region) |
| Any | Regions picked | (region, -, each region) |
| Any | Nothing picked | (schedule level, -, -) |

Rows the survey already has are skipped, so repeating a request is harmless; the action calls MIS and so is not `[Idempotent]`. `GET .../coverage` lists rows as stored, with names (null where MIS no longer knows the ID).

## MIS Data

The division is that of the survey's department. Settings are under `MisService:Endpoint`.

| Data | Setting (default) | Query | Cached |
| --- | --- | --- | --- |
| Geo levels | `GeoLevel` (`Division/GeoLevel`) | None; filtered by division | 24 hours |
| Entity types | `EntityType` (`Division/EntityType`) | None; filtered by division | 24 hours |
| Entities | `Entity` (`Entity`) | `divId` | 24 hours per division |
| Child entities | `EntityChildren` (`Entity/Children`) | `entityId` (up to 100 per request), `childGeoLevelId`, `childTypeId`; 404 means none | No |

## Progress and Publishing

`progress` returns `canPublish`, `isActive` and seven steps (`key`, `applicable`, `blocksPublishing`, `status`, `issues`). `status` is `incomplete` when the step has issues, else `complete`, or `optional` when there is nothing to do.

| Step | Applies | Issue when | Blocks publishing |
| --- | --- | --- | --- |
| `basicInfo` | Always | The sub-type is no longer active in the survey's department | Yes |
| `questions` | Always | No questions | Yes |
| `rules` | Always (optional) | A rule lacks a condition or action, or uses a question not on the survey | Yes |
| `languages` | Always (optional) | Multi-language is on without a primary language | Yes |
| `schedule` | Karyakar Report | No schedule | Yes |
| `owners` | Karyakar Report | Not exactly one primary owner | Yes |
| `coverage` | Karyakar Report | No coverage rows | Yes |

Publish answers 409 naming the blocking issues. A published survey stays published when a later edit breaks a check; `progress` shows it.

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
| Field rules | [SurveyFieldRuleController.cs](../../src/GSS.Api/Controllers/SurveyFieldRuleController.cs), [SurveyFieldRuleService.cs](../../src/GSS.Business/Services/SurveyFieldRuleService.cs), [SurveyFieldRuleCheck.cs](../../src/GSS.Business/Helpers/SurveyFieldRuleCheck.cs), [SurveyFieldRuleRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyFieldRuleRepository.cs) and its condition and action repositories |
| Languages | [SurveyLanguageController.cs](../../src/GSS.Api/Controllers/SurveyLanguageController.cs), [SurveyLanguageService.cs](../../src/GSS.Business/Services/SurveyLanguageService.cs), [SurveyTranslations.cs](../../src/GSS.Business/Helpers/SurveyTranslations.cs) |
| Progress and publishing | [SurveyPublishController.cs](../../src/GSS.Api/Controllers/SurveyPublishController.cs), [SurveyProgressService.cs](../../src/GSS.Business/Services/SurveyProgressService.cs) |
| Schedule and owners | [SurveyScheduleController.cs](../../src/GSS.Api/Controllers/SurveyScheduleController.cs), [SurveyScheduleService.cs](../../src/GSS.Business/Services/SurveyScheduleService.cs), [SurveyOwnerController.cs](../../src/GSS.Api/Controllers/SurveyOwnerController.cs), [SurveyOwnerService.cs](../../src/GSS.Business/Services/SurveyOwnerService.cs), [SurveyGeoLevels.cs](../../src/GSS.Business/Helpers/SurveyGeoLevels.cs), [SurveyReport.cs](../../src/GSS.Business/Helpers/SurveyReport.cs) |
| Coverage | [SurveyCoverageController.cs](../../src/GSS.Api/Controllers/SurveyCoverageController.cs), [SurveyCoverageService.cs](../../src/GSS.Business/Services/SurveyCoverageService.cs), [SurveyCoverageExpansion.cs](../../src/GSS.Business/Helpers/SurveyCoverageExpansion.cs), [SurveyEntityRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyEntityRepository.cs), [MisService.cs](../../src/GSS.Infrastructure/Services/External/MisService.cs), [index migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-150000-GSS-007-Survey-Report-Step-Indexes.sql) |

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
| Rule conditions and actions saved and deleted one at a time | The whole rule is saved; unchanged rows are kept |
| Operator and response dropdowns built per question | `GET /surveys/{id}/questions` gives types and responses; `lookups` gives the codes |
| "Active" switch published a survey without checks | `publish` checks the steps first |
| "Include All" switches on the coverage form | A missing or empty list means every one |
| Coverage rows added one at a time, duplicates allowed | One request adds a selection and skips existing rows |
| Zone picker passed center type IDs as a zone type filter | Zones narrow through the centers of the picked types |
| Geo level changed under existing coverage | 409 until the coverage is removed |
| Center types alone on a zone schedule saved rows that assignment ignored | Rejected with 400 |

## Testing

- Unit: `SurveyLayoutTests` (row rules), `SurveyFieldRuleCheckTests` (rule rows), `SurveyTranslationsTests` (stored JSON), `SurveyGeoLevelsTests`, `SurveyCoverageExpansionTests` (selection to rows), and a service, validator and controller test class for each part (`Survey*ServiceTests`, `*ValidatorTests`, `Survey*ControllerTests`).
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests` (including the survey lock), `SurveyTemplateRepositoryIntegrationTests`, `SurveyLayoutMigrationIntegrationTests`, `SurveyFieldRuleRepositoryIntegrationTests`, `SurveyReportRepositoryIntegrationTests`, `SurveyQuestionApiIntegrationTests`, `SurveyPublishApiIntegrationTests` and `SurveyReportApiIntegrationTests` (end to end, with ASM permission, department scope and MIS data faked).

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Survey-taking app**: it must read `LayoutRow`, or two-per-row shows only in the builder.
- **Module code**: `SUR` is unconfirmed.
- **Deleted surveys keep their questions and rules**: their `SurveyTemplate` and rule rows stay active, so those questions and sections still cannot be deleted.
- **MIS contracts**: geo level, entity type, entity and child entity requests follow the legacy client and have not been run against MIS.
- **MIS response size**: `Entity?divId=` for the largest division must fit the 10 MB response limit; check before deploying.
- **Coverage is not re-checked**: rows at another level than the schedule's (legacy data) are listed as stored and count for the `coverage` step.
- **Legacy division**: the legacy app took the division from the signed-in user; the API takes it from the survey's department.
- **Legacy rules**: a rule on a question no longer on the survey blocks publishing until it is edited or deleted.
- **Basic information on a published survey**: edits apply at once and are not re-checked.
- **No database uniqueness**: "a question once per survey" is enforced under the survey lock by this API only.
- **Department change**: the "no questions" check is not under the survey lock, so a question added at the same moment can slip through.
- **Legacy writes**: the legacy app does not take the survey lock.

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
- [dbup-migrations.md](../guides/dbup-migrations.md) for the migration rules
- [survey-sub-types-feature.md](survey-sub-types-feature.md) for the classification a survey belongs to
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
