# Questions Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.Question Columns](#dboquestion-columns)
  - [Question Types](#question-types)
  - [Translations JSON](#translations-json)
  - [Settings JSON](#settings-json)
  - [Other Features That Read dbo.Question](#other-features-that-read-dboquestion)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [When a Survey Uses a Question](#when-a-survey-uses-a-question)
  - [Create](#create)
  - [Update](#update)
  - [Delete](#delete)
  - [Reads](#reads)
  - [Formatted Question Types](#formatted-question-types)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A question is the reusable unit a survey is built from: a text, a question type and one owning department, plus optional translations and type settings. A survey places questions through `dbo.SurveyTemplate`; a list-type question offers responses through `dbo.QuestionResponse`. The resource is `api/v1/questions`.

The slice writes `dbo.Question`, and for a Single Checkbox question or a type change also `dbo.Response` and `dbo.QuestionResponse`. It reads `dbo.Code`/`dbo.CodeGroup` for the question types, and `dbo.SurveyTemplate`, `dbo.Survey`, `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` to protect questions that surveys use or that have collected answers.

## Data Model

The feature uses tables created by migration `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`), the `Question.Settings` column added by `GSS-016`, and question types seeded by `GSS-005`, `GSS-018` and `GSS-020`.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.Question` | Read and write | The resource itself: list, get, create, update, soft delete. |
| `dbo.Code`, `dbo.CodeGroup` | Read only | The question types are the active codes of the `QuestionTypeId` group (`GET /questions/types`, and the "type exists" rule). |
| `dbo.Response` | Read and write | Single Checkbox only: the department's `Checked` and `Unchecked` responses are looked up by name, and created when missing. Managed otherwise by [responses-feature.md](responses-feature.md). |
| `dbo.QuestionResponse` | Read and write | A question's options. Written on Single Checkbox create and on a type change; managed otherwise by [question-responses-feature.md](question-responses-feature.md). |
| `dbo.SurveyTemplate` | Read only | One row per question on a survey. Delete guard, type and department guard, `GET /questions/{id}/surveys`. |
| `dbo.Survey` | Read only | Joined for the guards and the surveys list: name, department, published flag, deleted flag. |
| `dbo.SurveyResponse`, `dbo.SurveyResponseAnswer` | Read only | Collected answers: a survey that has answers to the question still uses it after the question was removed from the survey. |

MIS owns departments, so `Question.DepartmentId` and `Survey.DepartmentId` are MIS department IDs with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Question : "owns (DepartmentId, no FK)"
    MIS_DEPARTMENT ||--o{ Response : "owns (DepartmentId, no FK)"
    CodeGroup ||--o{ Code : "FK_Code_CodeGroup"
    Code ||--o{ Question : "QuestionTypeId (no FK)"
    Question ||--o{ QuestionResponse : "FK_QuestionResponse_Question"
    Response ||--o{ QuestionResponse : "FK_QuestionResponse_Response"
    Question ||--o{ SurveyTemplate : "FK_SurveyTemplate_Question"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    SurveyResponse ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_SurveyResponse"
    Question ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_Question"

    Question {
        int QuestionId PK
        nvarchar_512 Name "the text"
        int QuestionTypeId "Code of group QuestionTypeId"
        int DepartmentId "MIS department"
        nvarchar_max LanguageMetadata "translations JSON, nullable"
        nvarchar_max Settings "type settings JSON, nullable (GSS-016)"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
    }
    Code {
        int CodeId PK
        varchar_200 Name "e.g. Text Box, Ranking"
        int CodeGroupId FK "IX_Code_CodeGroupId"
        int DisplayOrder
        bit IsDeleted
    }
    CodeGroup {
        int CodeGroupId PK
        varchar_100 Name "QuestionTypeId"
    }
    QuestionResponse {
        int QuestionResponseId PK
        int QuestionId FK "IX_QuestionResponse_QuestionId"
        int ResponseId FK
        int DisplayOrder
        bit IsDeleted
    }
    Response {
        int ResponseId PK
        nvarchar_512 Name
        int DepartmentId "MIS department"
        bit IsDeleted
    }
    SurveyTemplate {
        int SurveyTemplateId PK
        int SurveyId FK
        int QuestionId FK "IX_SurveyTemplate_QuestionId"
        bit IsDeleted
    }
    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int DepartmentId "MIS department"
        bit IsActive "published"
        bit IsDeleted
    }
    SurveyResponse {
        int SurveyResponseId PK
        int SurveyId FK
        bit IsDeleted
    }
    SurveyResponseAnswer {
        int SurveyResponseAnswerId PK
        int SurveyResponseId FK
        int QuestionId FK
        bit IsDeleted
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter to questions are shown for the other tables. `Question.QuestionTypeId` has no foreign key to `dbo.Code`; the service checks it.

- A question on a survey must belong to the survey's department: the survey builder only offers and accepts questions of that department, and the [department guard](#update) keeps it true afterwards.
- The question's responses are responses of its department; see [question-responses-feature.md](question-responses-feature.md).
- Field rule conditions, actions and effects also reference `QuestionId` (`IX_SurveyFieldRuleCondition_QuestionId`, `IX_SurveyFieldRuleAction_QuestionId`); they belong to a survey question, so the guards above already cover them.

The foreign keys are real constraints, but rows are soft deleted (`IsDeleted = 1`), so they never fire on a delete. The "in use" rules are enforced by the service instead.

### dbo.Question Columns

| Column | Type | Notes |
| --- | --- | --- |
| `QuestionId` | `int identity` | Primary key (`PK_Question`, clustered). |
| `Name` | `nvarchar(512)` not null | The question text. Required. Unique among the active questions of one department **and** question type, compared with the column's collation (case-insensitive under SQL Server's default collation). |
| `QuestionTypeId` | `int` not null | A `CodeId` of the `QuestionTypeId` code group; no foreign key. |
| `DepartmentId` | `int` not null | Owning MIS department; no foreign key and no index. |
| `LanguageMetadata` | `nvarchar(max)` null | Translations as JSON (see [Translations JSON](#translations-json)). |
| `Settings` | `nvarchar(max)` null | Type settings as JSON (see [Settings JSON](#settings-json)). Added by `GSS-016`; nullable, so rows inserted without it (by the GSS web app that shares this database, or by an old pod during a rolling deploy) have none. |
| `IsDeleted` | `bit` not null | Soft delete flag. No default: the repository writes `0` on insert. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider` (the `getdate()` defaults are never used). `LastUpdated` is returned as `lastUpdated` (UTC) on every record for the grid. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`), never a posted field. |

`Question` maps `Id => QuestionId`. Batch columns declare `NVARCHAR(512)`, `NVARCHAR(MAX)` and `NVARCHAR(MAX)`. `SchemaDesignIntegrationTests` lists the table among the known `datetime` tables of the copied schema.

### Question Types

A question type is a code of the `QuestionTypeId` group (`CodeGroupId` 12 in the reference data). Clients and code match a type **by name**, never by `CodeId`, because the formatted types get their identity per environment.

| Source | Types |
| --- | --- |
| Reference data `GSS-005` (every environment) | Center Drop Down, Date, Drop Down, KathaSevak Drop Down, Multiple CheckBox, Multiple Radio Button, Pujya Saint Name Drop Down, Text Area (Multiline Text Box), Text Box, Time, Zone Drop Down, Rating Star, Rating Options, Rating Slider, Reorder Response Options, Single Checkbox |
| Seed `GSS-018` (every environment, by name, only when missing) | Number, Decimal, Currency, Email, Phone, Date Time, Signature, Consent ([below](#formatted-question-types)) |
| Seed `GSS-020` | Renames Reorder Response Options to **Ranking**, keeping its `CodeId`; migration `GSS-019` makes the `SurveyDataAnalysis` procedure match the new name. The GSS web app that shares this database matches it too, so the four release together. |

Types that offer a list of responses (`QuestionResponseService.OptionTypeNames`): Drop Down, Multiple CheckBox, Multiple Radio Button, Single Checkbox, Rating Options, Rating Slider and Ranking. Only Text Box and Text Area take [regular expressions](regular-expressions-feature.md).

`GET /questions/types` lists the active codes of the active group ordered by `DisplayOrder`, then name, then ID. Every seeded code has `DisplayOrder` 1, so the list is alphabetical.

### Translations JSON

`translations` is a map of language code to `{ name }`; `QuestionTranslations` converts it to and from `LanguageMetadata`.

| Stored `LanguageMetadata` | API `translations` |
| --- | --- |
| `{"gu":{"Name":"તમે કેટલી વાર હાજરી આપો છો?"}}` | `{ "gu": { "name": "તમે કેટલી વાર હાજરી આપો છો?" } }` |
| `null`, `{}`, not JSON, not an object, or no language with a string `Name` | `null` |

Writes store the shape that the GSS web app that shares this database reads. Unreadable stored JSON reads as no translations, so a bad stored value never fails a request. The renderer shows the Gujarati text when a person switches a survey to Gujarati ([survey-render-feature.md](survey-render-feature.md)).

### Settings JSON

`settings` holds options that depend on the type; `QuestionSettings` converts it to and from `Settings` (camelCase JSON, null fields left out).

| Field | Used by | Rule | Default when not set |
| --- | --- | --- | --- |
| `decimalPlaces` | Decimal, Currency | 0 to 6 | 2 |
| `currencyCode` | Currency | three ASCII letters, stored upper-case | `USD` |
| `termsText` | Consent | at most 4000 characters, trimmed | none |
| `termsUrl` | Consent | absolute `https` address with a host, at most 2000 characters, trimmed | none |
| `ratingCount` | Rating Star | 3 to 10 | 5 |
| `ratingIcon` | Rating Star | `star`, `heart` or `thumb`, stored lower-case | `star` |

Example stored value: `{"decimalPlaces":0,"currencyCode":"INR"}`. A setting the type does not use is stored and ignored. Blank strings are stored as absent. Unreadable stored JSON, or JSON with no field set, reads as `null`. The settings belong to the question, so every survey that uses it shares them; the GSS web app that shares this database never reads or writes them.

### Other Features That Read dbo.Question

| Reader | What it reads |
| --- | --- |
| Survey builder (`SurveyTemplateRepository.GetAvailableQuestionsAsync`) | The active questions of the survey's department not yet on the survey, with their type name. Adding a question of another department is refused (400 "Questions {ids} do not exist in the Survey's Department."). |
| Survey questions, render and field rules (`SurveyTemplateRepository.GetQuestionInfosAsync`) | Text, type name, department, translations and settings of the questions on a survey, **deleted ones included**, so a survey never loses a question it shows. |
| Survey question settings | The type name: only Text Box and Text Area take a new regular expression. |
| Question responses (`QuestionResponseService`) | The question's type (only list types take options) and `GetSurveyUsagesAsync` (options of a used question can't be removed). |
| Responses (`ResponseRepository`) | Which responses are linked to an active question (a response delete guard). |
| Answer save (`SurveyLaunchService`) | Type and settings, to check typed answers ([below](#formatted-question-types)). |

## Endpoints

All routes are versioned (`api/v{version}/questions`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `QUE`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /questions` | View | 200, list ordered by text, then ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /questions/types` | View | 200 `[{ codeId, name }]`, in display order; `[ClientCache]` | 403 |
| `GET /questions/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `GET /questions/{id}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /questions` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409, 422 |
| `PUT /questions/{id}` | Update | 204; null or omitted fields keep their value | 400, 403, 404, 409 |
| `DELETE /questions/{id}` | Delete | 204 (404 when already deleted) | 403, 404, 409 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: PATCH, batch create/update/delete and paging. `IQuestionService` still inherits them from `IEntityService`; note that the inherited `CreateAsync`/`UpdateAsync` skip the Single Checkbox options and the type-change fit, which only `CreateWithOptionsAsync`/`UpdateWithOptionsAsync` do.

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field.

| Field | Create (`CreateQuestionDtoValidator`) | Update (`UpdateQuestionDtoValidator`) |
| --- | --- | --- |
| `name` | Required, not blank, at most 512 characters | Checked only when sent: not blank, at most 512 characters |
| `questionTypeId` | Required, greater than 0 | Checked only when sent: greater than 0 |
| `departmentId` | Required, greater than 0 | Checked only when sent: greater than 0 |
| `translations` | Optional; `QuestionTranslationsValidator` when sent | As on create; omitted or null keeps the stored ones, `{}` removes them |
| `settings` | Optional; `QuestionSettingsValidator` when sent | As on create; omitted or null keeps the stored ones, `{}` removes them |

- `QuestionTranslationsValidator`: every key is a supported language (only `gu`), and each value has a non-blank `name` of at most 512 characters. Errors name the language: `Translations[gu].Name` for a field of one translation, `Translations[hi]` for an unsupported language or a null translation.
- `QuestionSettingsValidator`: the rules of the [settings table](#settings-json); a field that is null (or blank, for the strings) is not checked.

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has QUE Create / Update / Delete?"}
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
    F -- yes --> G{"Question (PUT, DELETE) active and in a manageable department?<br/>Target departmentId (POST, PUT) a manageable one?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Service rules<br/>(EntityServiceBase hooks)"}
    H -- invalid --> R400c[400 unknown type]
    H -- conflict --> R409b[409 Conflict]
    H -- ok --> I[("Write dbo.Question<br/>(+ Response, QuestionResponse<br/>in one transaction when needed)")]
    I --> OK[201 / 204]
```

The service hooks in `QuestionService` run on every write path of `EntityServiceBase` (single and batch), so a future batch endpoint inherits them.

### When a Survey Uses a Question

`QuestionRepository.GetSurveyUsagesAsync` decides it, and the type guard, the department guard, the second delete check and `GET /questions/{id}/surveys` all use it. A **non-deleted** survey uses a question when it has a `SurveyTemplate` row for the question that is either:

- active (`SurveyTemplate.IsDeleted = 0`): the question is on the survey now; or
- removed, but the survey has collected answers to the question (an active `SurveyResponseAnswer` of an active `SurveyResponse` of that survey).

Answers keep a question in use because the exports and reports read them through the question: the exports of the GSS web app that shares this database leave out answers to a deleted question, and answers stored for one type do not fit another.

### Create

`POST` runs `CreateWithOptionsAsync`.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `CreateQuestionDtoValidator` | none | 400 |
| `departmentId` is a manageable department | Controller, against the scope | none | 404 "Department not found" |
| **Type exists**: `questionTypeId` is an active code of the active `QuestionTypeId` group | `ValidateCreateAsync` → `GetQuestionTypesAsync` | `Code` join `CodeGroup`, both `IsDeleted = 0` | 400 "Question Type {id} does not exist." |
| (department, type, text) not repeated in the request (case-insensitive) | `ValidateCreateAsync` | none | 409 "Question '{name}' appears more than once for this Department and Question Type." |
| No active question of the department and type has the text | `ValidateCreateAsync` → `ExistsAsync` | `Question` by `DepartmentId`, `QuestionTypeId`, `Name`, `IsDeleted = 0` | 409 "Question '{name}' already exists for this Department and Question Type." |

The service does not check that the department exists in MIS: MIS owns departments, and the controller accepts only the caller's own and granted ones. On success the repository inserts the row (`IsDeleted = 0`, audit stamps, `LanguageMetadata` and `Settings` from the request, null when not sent) and returns 201 with the new `questionId`.

**Single Checkbox**: when the type's name is `Single Checkbox`, the insert runs in a transaction with its options. For each of `Checked` and `Unchecked`, the department's active response of that exact name is reused (the lowest `ResponseId`), or a new one is created; the two are linked with `DisplayOrder` 1 and 2. A failed rule rolls everything back. Under `[Idempotent]` the transaction is the request's own (joined, not nested), so the question, its options and the stored response commit together.

### Update

`PUT` runs `UpdateWithOptionsAsync` and sends any subset of `name`, `questionTypeId`, `departmentId`, `translations`, `settings`; a null or omitted field keeps the current value (Mapster `IgnoreNullValues`).

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid (sent fields only) | `UpdateQuestionDtoValidator` | none | 400 |
| The question is active and in a manageable department | Controller → `IsInDepartmentsAsync` | `Question` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 |
| A new `departmentId`, if sent, is a manageable department | Controller, against the scope | none | 404 "Department not found" |
| The row exists and is active | `EntityServiceBase.UpdateAsync` | `GetByIdAsync` | 404 |
| **Type guard**: when `questionTypeId` changes, [no survey uses](#when-a-survey-uses-a-question) the question | `ValidateUpdateAsync` → `GetSurveyUsagesAsync` | only when the type or department changes | 409 "The type of a Question used by surveys can't be changed." |
| **Department guard**: when `departmentId` changes, no survey uses the question | as above | as above | 409 "The Department of a Question used by surveys can't be changed." |
| **Type exists** on the type the row will have | `ValidateUpdateAsync` → `GetQuestionTypesAsync` | as on create | 400 "Question Type {id} does not exist." |
| **Unique text** on the values the row will have (new or current department, type and text), ignoring the row itself | `ValidateUpdateAsync` → `ExistsAsync` | `Question` by `DepartmentId`, `QuestionTypeId`, `Name`, `IsDeleted = 0`, `QuestionId <> @id` | 409 "Question '{name}' already exists for this Department and Question Type." |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

Sending the stored type or department is not a change and reads no surveys. Text, translations and settings of a used question can change freely; every survey shows the new values at once. A client calls `GET /questions/{id}/surveys` first to warn the user and to lock the type and department pickers; the API itself does not ask for confirmation. The update writes `Name`, `QuestionTypeId`, `DepartmentId`, `LanguageMetadata`, `Settings`, `LastUpdated` and `LastUpdatedBy`.

**Type change** (only possible while no survey uses the question): the update and the options fit run in one transaction.

| Old type → new type | Options |
| --- | --- |
| Any type except Single Checkbox → a list type other than Single Checkbox | Kept |
| Anything → Single Checkbox | Removed, then the `Checked` and `Unchecked` options are added (as on create) |
| Single Checkbox → anything else | Removed |
| Anything → a type without options (or a type whose name is not found) | Removed |

"Removed" soft-deletes the question's `QuestionResponse` links; the responses themselves stay. A request without `questionTypeId`, or with the stored one, never touches the options for a type change.

**Department change** (only possible while no survey uses the question): a question offers only responses of its own department, so the move removes every option in the same transaction, and a Single Checkbox question gets the new department's `Checked` and `Unchecked` (reused or created, as on create). Other list types are left without options; assign the new department's responses through [question responses](question-responses-feature.md). Sending the stored department changes nothing.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The question is active and in a manageable department | Controller → `IsInDepartmentsAsync` | as for update | 404 (also when already deleted) |
| **On a survey**: no live survey has the question (an active `SurveyTemplate` row of a non-deleted survey) | `ValidateDeleteAsync` → `FindIdsWithActiveSurveyTemplatesAsync` | `SurveyTemplate` by `QuestionId`, `IsDeleted = 0`, join `Survey` `IsDeleted = 0` | 409 "Questions used by active Survey Templates can't be deleted." |
| **Collected answers**: no non-deleted survey has answers to it | `ValidateDeleteAsync` → `GetSurveyUsagesAsync` | as in [When a Survey Uses a Question](#when-a-survey-uses-a-question) | 409 "Questions with collected answers can't be deleted." |

The 409 messages do not name the surveys; `GET /questions/{id}/surveys` lists them. Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`. The question's `QuestionResponse` links are left as they are.

Deleting a survey leaves its `SurveyTemplate` rows active, so the first check joins the survey: a question whose only survey was deleted can be deleted. Both checks count only surveys that `GET /questions/{id}/surveys` lists, so a 409 always has a survey to show.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /questions` | Active questions (`IsDeleted = 0`) of the manageable departments, ordered by text then `QuestionId`. An empty department list returns `[]` without a query. |
| `GET /questions/types` | The question types (see [Question Types](#question-types)). Not department-scoped and reads no caller scope. |
| `GET /questions/{id}` | 404 unless the question is active and in a manageable department. |
| `GET /questions/{id}/surveys` | 404 unless the question is active and in a manageable department. Lists the surveys that [use it](#when-a-survey-uses-a-question), once per survey, ordered by survey name then ID; those of the caller's manageable departments are named, the rest only counted (`otherSurveyCount`). |

The four reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write.

### Formatted Question Types

Eight types answer with a typed or drawn value in a fixed form. They take no options or regular expressions. The answer form (gss-ui) checks the form in the browser, and `SurveyLaunchService` checks it again on save through `SurveyAnswerFormats`, refusing the whole save with 400 `Question {id}: {message}`. A blank answer is not checked there: required answers are still checked only in the browser (gap D1). The same check refuses a Rating Star answer that is not a whole number from 0 (none chosen, as the GSS web app that shares this database stores it) to the rating's count: its options' count when it has any, else `ratingCount` (default 5).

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

The GSS web app that shares this database reads the same code table, so these types also appear in its type picker, but it cannot create or answer them: use the API for questions of these types.

Not built, by decision (2026-12-07): Name, Address, Geolocation and Barcode Scan. A Text Box per part takes a name or an address, and a Text Box takes a typed place or code; Geolocation would need the browser's location permission (and `allow="geolocation"` on every host's iframe), and scanning the camera and the Barcode Detection API, which most browsers lack. Gaps C10 and C13 of [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md#c-question-types) record it.

## Authorization and Department Scoping

The module code `QUE` (`ModuleCode.Questions`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| List, get, get surveys, types | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). A grant widens every operation; the module permission still decides whether the caller may view, create, update or delete.

- The list returns only questions of those departments.
- Get, get surveys, update and delete answer 404 for a question of another department, the same response as a missing ID, so IDs cannot be probed.
- Create, and update when `departmentId` is sent, answer 404 for a department that is not one of the caller's.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.
- A request with an empty department list sees nothing and can change nothing.
- `GET /questions/types` needs only the View permission: types are shared.

There is no division-wide listing: a caller never sees every department of its division.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Create a Currency question with a Gujarati translation:

```http
POST /api/v1/questions
Idempotency-Key: 2c9e7a41-5f0b-4b8d-a6e3-71d4c0f9b2a5

{
  "name": "How much did you donate?", "questionTypeId": 70, "departmentId": 30,
  "translations": { "gu": { "name": "તમે કેટલું દાન આપ્યું?" } },
  "settings": { "decimalPlaces": 0, "currencyCode": "inr" }
}
```

```http
HTTP/1.1 201 Created
Location: /api/v1/questions/41

{
  "succeeded": true,
  "message": "Question created successfully",
  "data": {
    "questionId": 41, "name": "How much did you donate?", "questionTypeId": 70, "departmentId": 30,
    "translations": { "gu": { "name": "તમે કેટલું દાન આપ્યું?" } },
    "settings": { "decimalPlaces": 0, "currencyCode": "INR" }, "lastUpdated": "2026-12-09T10:15:00Z"
  }
}
```

`Settings` now holds `{"decimalPlaces":0,"currencyCode":"INR"}`. The `questionTypeId` of Currency differs per environment; read it from `GET /questions/types`.

Changing the type of a question a survey uses:

```http
PUT /api/v1/questions/41

{ "questionTypeId": 46 }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "The type of a Question used by surveys can't be changed.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "The type of a Question used by surveys can't be changed." }]
}
```

A duplicate text in the same department and type answers 409 "Question 'How much did you donate?' already exists for this Department and Question Type." in the same envelope.

## Code Map

| Layer | File |
| --- | --- |
| Core | [Question.cs](../../src/GSS.Core/Entities/Question.cs), [Response.cs](../../src/GSS.Core/Entities/Response.cs), [QuestionResponse.cs](../../src/GSS.Core/Entities/QuestionResponse.cs), [IQuestionRepository.cs](../../src/GSS.Core/Interfaces/IQuestionRepository.cs), [SurveyUsage.cs](../../src/GSS.Core/Models/SurveyUsage.cs) |
| Business | [QuestionService.cs](../../src/GSS.Business/Services/QuestionService.cs), [IQuestionService.cs](../../src/GSS.Business/Services/Interfaces/IQuestionService.cs), DTOs ([QuestionDto.cs](../../src/GSS.Business/DTOs/QuestionDto.cs), [CreateQuestionDto.cs](../../src/GSS.Business/DTOs/CreateQuestionDto.cs), [UpdateQuestionDto.cs](../../src/GSS.Business/DTOs/UpdateQuestionDto.cs), [QuestionSettingsDto.cs](../../src/GSS.Business/DTOs/QuestionSettingsDto.cs), [QuestionTranslationDto.cs](../../src/GSS.Business/DTOs/QuestionTranslationDto.cs), [QuestionTypeDto.cs](../../src/GSS.Business/DTOs/QuestionTypeDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateQuestionDtoValidator.cs](../../src/GSS.Business/Validators/CreateQuestionDtoValidator.cs), [UpdateQuestionDtoValidator.cs](../../src/GSS.Business/Validators/UpdateQuestionDtoValidator.cs), [QuestionTranslationsValidator.cs](../../src/GSS.Business/Validators/QuestionTranslationsValidator.cs), [QuestionSettingsValidator.cs](../../src/GSS.Business/Validators/QuestionSettingsValidator.cs)), [QuestionTranslations.cs](../../src/GSS.Business/Helpers/QuestionTranslations.cs), [QuestionSettings.cs](../../src/GSS.Business/Helpers/QuestionSettings.cs), [QuestionTypeNames.cs](../../src/GSS.Business/Helpers/QuestionTypeNames.cs), [SurveyAnswerFormats.cs](../../src/GSS.Business/Helpers/SurveyAnswerFormats.cs), [QuestionMappingConfig.cs](../../src/GSS.Business/Mappings/QuestionMappingConfig.cs), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs) |
| Infrastructure | [QuestionRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionRepository.cs), [ResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/ResponseRepository.cs), [QuestionResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionResponseRepository.cs), registered in `DataAccessExtensions`; migrations [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql), [GSS-016](../../src/GSS.Infrastructure/DbUp/Migrations/20261206-150000-GSS-016-Question-Settings.sql), [GSS-017](../../src/GSS.Infrastructure/DbUp/Migrations/20261206-150100-GSS-017-Report-Values-For-New-Question-Types.sql), [GSS-019](../../src/GSS.Infrastructure/DbUp/Migrations/20261207-100000-GSS-019-Ranking-Question-Type.sql); seeds `GSS-005`, `GSS-018` and `GSS-020` under `DbUp/Seeds/{Environment}/` |
| Api | [QuestionController.cs](../../src/GSS.Api/Controllers/QuestionController.cs), `ModuleCode.Questions` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, `QuestionServiceTests`: create (new identity, unknown type 400, duplicate in department and type 409, translations stored as the JSON shape above); update (null fields keep values, null translations keep them and `{}` clears them, a new type or department for a used question 409, for an unused one allowed, a new text for a used question allowed); delete (on a survey 409, off every survey but with collected answers 409, unused deleted); surveys list names the caller's and counts the rest; options (Single Checkbox create in one transaction, reusing an existing response, joining an open transaction, rolled back on a duplicate; a type change removing options that do not fit, replacing them for Single Checkbox, keeping them between list types, for the same type and when the retype is refused; a move removing a list question's options, relinking a Single Checkbox to the new department's fixed options, and the same department keeping them).
- Unit, `QuestionControllerTests`: list scoped to the caller's departments, invalid caller 403, another department's question 404 (get, surveys), create in another department 404 without creating, create in a granted department, moving to another department 404, an in-scope update 204, types.
- Unit, `QuestionTranslationsTests` and `QuestionSettingsTests`: stored shapes, unusable JSON as null, round trips, trimming and casing, null versus `{}`, default decimal places, and both validators. `SurveyAnswerFormatsTests` covers every stored answer format.
- Unit, `MapsterConfigurationTests` compiles the strict mappings; `EntityServiceBaseTests` covers the shared update, delete and race paths.
- Architecture: `RepositorySqlTests` checks the repositories build SQL from constants; `RouteConstraintTests` the `{id:int:min(1)}` routes; `SeedScriptTests.QuestionTypeSeed_InsertsEachTypeByNameOnlyWhenMissing` the type seed and `RankingSeed_OnlyRenamesTheQuestionType` the rename.
- Integration (needs SQL Server): `QuestionTypeIntegrationTests` runs the type seed and the Ranking rename after the reference data (twice each) and reads Signature answers through `GetResponseValue`; `SurveyRepositoryIntegrationTests` covers the surveys-of-a-question query, the delete guard skipping deleted surveys (`DeleteGuards_CountOnlyQuestionsOnLiveSurveys`) and the question lock (`QuestionLock_FindsOnlyAnActiveQuestion`); `LegacySurveyEntryApiIntegrationTests.AnswerNotInItsTypesFormat_IsRefused_AndTheTypesSettingsReachTheForm` covers settings reaching the form and the save check. The other repository queries have no integration test yet.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: the unique-text rule is checked in the service. Two concurrent creates can both pass; a filtered unique index on `(DepartmentId, QuestionTypeId, Name) WHERE IsDeleted = 0` needs a migration and a check for existing duplicates first.
- **The guards are not atomic**: a survey question or an answer created between a check and the write is not caught.
- **Deleted surveys keep their rows**: a deleted survey's `SurveyTemplate` rows stay active but no longer count. Restoring a survey directly in the database could bring back a question deleted meanwhile (the survey render reads deleted questions too, so it would still show).
- **Answers of deleted surveys do not count**: a question whose only answers belong to deleted surveys can be deleted once no survey question uses it.
- **A move clears the options**: an unused list question moved to another department loses its options (they were the old department's); the client assigns new ones.
- **Two Single Checkbox creates at once** in a department without `Checked`/`Unchecked` responses can each create them, leaving duplicate responses; later creates reuse the lowest ID.
- **Only Gujarati** translations: `SupportedLanguages` is `["gu"]`.
- **Legacy indexing**: `dbo.Question` has no index on `DepartmentId`, so the list, the scope check and the duplicate lookup scan the table; the guards seek through `IX_SurveyTemplate_QuestionId` and `IX_SurveyResponseAnswer_QuestionId` (see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md)).
- **Options are managed elsewhere**: response texts are the [responses](responses-feature.md) slice; linking and ordering a question's options is the [question responses](question-responses-feature.md) slice.

## References

- [responses-feature.md](responses-feature.md) for the response texts a question links to
- [question-responses-feature.md](question-responses-feature.md) for linking and ordering a question's options
- [surveys-feature.md](surveys-feature.md) for placing questions on a survey
- [survey-render-feature.md](survey-render-feature.md) for how questions, translations and settings are shown
- [regular-expressions-feature.md](regular-expressions-feature.md) for validations of Text Box and Text Area questions
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base
- [mapster-code-generation-guide.md](../guides/mapster-code-generation-guide.md) for the mapping rules
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
