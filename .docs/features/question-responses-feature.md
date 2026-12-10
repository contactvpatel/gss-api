# Question Responses Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.QuestionResponse Columns](#dboquestionresponse-columns)
  - [Option Question Types](#option-question-types)
  - [Other Features That Use dbo.QuestionResponse](#other-features-that-use-dboquestionresponse)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [When a Survey Uses a Question](#when-a-survey-uses-a-question)
  - [Which Links Count](#which-links-count)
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

A question of an option type (drop down, radio buttons, checkboxes, rating, ranking) offers a list of responses in a fixed order. The resource is `api/v1/question-responses`, keyed by question: the resource of a question is its ordered list of response IDs. The API never exposes a single link row.

The slice writes only `dbo.QuestionResponse`. It reads `dbo.Question` and the question types in `dbo.Code` to check the question, `dbo.Response` to check and name the responses, and `dbo.SurveyTemplate`, `dbo.Survey`, `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` to keep the options of a question that surveys use. It adds no migration: every table comes from `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`).

`QuestionResponseService` does not extend `EntityServiceBase`: the resource is a replaceable list per question, not an entity with its own ID, so its rules live in the service methods instead of the base hooks.

## Data Model

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.QuestionResponse` | Read and write | The resource itself: one row per (question, response) link with its `DisplayOrder`. Create inserts, update soft-deletes, reorders and inserts, delete soft-deletes. |
| `dbo.Question` | Read only | The question must be active and in a manageable department; its type decides whether it takes options, and its department decides which responses it may offer. |
| `dbo.Code`, `dbo.CodeGroup` | Read only | The question type's name (codes of the `QuestionTypeId` group), checked against the [option types](#option-question-types) and returned as `questionType`. |
| `dbo.Response` | Read only | The active responses of the question's department: the only ones a question may offer, and the source of `responseNames`. Managed by [responses-feature.md](responses-feature.md). |
| `dbo.SurveyTemplate`, `dbo.Survey` | Read only | Which non-deleted surveys hold the question, for the "used by surveys" rule and `GET /question-responses/{questionId}/surveys`. |
| `dbo.SurveyResponse`, `dbo.SurveyResponseAnswer` | Read only | Collected answers: a survey that has answers to the question still uses it after the question was taken off. |

MIS owns departments, so `Question.DepartmentId`, `Response.DepartmentId` and `Survey.DepartmentId` are MIS department IDs with no table or foreign key here.

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Question : "owns (DepartmentId, no FK)"
    MIS_DEPARTMENT ||--o{ Response : "owns (DepartmentId, no FK)"
    Code ||--o{ Question : "QuestionTypeId (no FK)"
    Question ||--o{ QuestionResponse : "FK_QuestionResponse_Question"
    Response ||--o{ QuestionResponse : "FK_QuestionResponse_Response"
    Question ||--o{ SurveyTemplate : "FK_SurveyTemplate_Question"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    SurveyResponse ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_SurveyResponse"
    Question ||--o{ SurveyResponseAnswer : "FK_SurveyResponseAnswer_Question"

    QuestionResponse {
        int QuestionResponseId PK
        int QuestionId FK "IX_QuestionResponse_QuestionId"
        int ResponseId FK "IX_QuestionResponse_ResponseId"
        int DisplayOrder "1-based position"
        bit IsDeleted
        datetime Created
        int CreatedBy
        datetime LastUpdated
        int LastUpdatedBy
    }
    Question {
        int QuestionId PK
        nvarchar_512 Name
        int QuestionTypeId "Code of group QuestionTypeId"
        int DepartmentId "MIS department"
        bit IsDeleted
    }
    Code {
        int CodeId PK
        varchar_200 Name "e.g. Drop Down, Ranking"
        int CodeGroupId FK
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
        int QuestionId FK "IX_SurveyResponseAnswer_QuestionId"
        int ResponseId "single choice, no FK"
        nvarchar_max Value "multiple choice: IDs as text"
        bit IsDeleted
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter here are shown for the other tables.

- `dbo.QuestionResponse` is a many-to-many link: a question offers many responses, and a response can be offered by many questions of its department.
- A question offers only active responses of its own department. The rule is checked on every write here; a response moved later is covered in [Which Links Count](#which-links-count).
- The foreign keys are real constraints, but rows are soft deleted, so they never fire on a delete. Nothing in the database stops the same response being linked twice to one question; the service prevents it with a per-question lock, and tolerates repeats written before (see [Which Links Count](#which-links-count)).

### dbo.QuestionResponse Columns

| Column | Type | Notes |
| --- | --- | --- |
| `QuestionResponseId` | `int identity` | Primary key (`PK_QuestionResponse`, clustered). Never exposed. |
| `QuestionId` | `int` not null | Foreign key `FK_QuestionResponse_Question`, index `IX_QuestionResponse_QuestionId`. |
| `ResponseId` | `int` not null | Foreign key `FK_QuestionResponse_Response`, index `IX_QuestionResponse_ResponseId`. |
| `DisplayOrder` | `int` not null | 1-based position in the list, written from the order of `responseIds`. Reads order by `DisplayOrder`, then `QuestionResponseId`. |
| `IsDeleted` | `bit` not null | Soft delete flag. A removed option keeps its row with `IsDeleted = 1`; adding it back inserts a new row. |
| `Created`, `LastUpdated` | `datetime` not null | Written as UTC by the repository base from the injected `TimeProvider`. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user (`pid` claim through `IUserContext`). |

`QuestionResponse` maps `Id => QuestionResponseId`. Batch columns: `QuestionId`, `ResponseId`, `DisplayOrder`. Every write here is a set-based batch statement (`AddRangeAsync`, `UpdateRangeAsync`, `DeleteRangeAsync`).

### Option Question Types

Only questions whose type name is in `QuestionResponseService.OptionTypeNames` take options (compared case-insensitively):

| Type | Answer |
| --- | --- |
| Drop Down, Multiple Radio Button, Rating Options, Rating Slider | One option, its ID in `SurveyResponseAnswer.ResponseId` |
| Multiple CheckBox, Ranking | Several options, their IDs as text in `Value` (in rank order for Ranking) |
| Single Checkbox | One box ticked or not; its two options are `Checked` and `Unchecked` |

The [questions](questions-feature.md#create) slice gives a Single Checkbox question its two options when the question is created, and fits the options when a question's type changes ([questions-feature.md](questions-feature.md#update)). Both write `dbo.QuestionResponse` directly, without the rules below. The list can still be edited here.

### Other Features That Use dbo.QuestionResponse

| Feature | What it does with the links |
| --- | --- |
| Questions (`QuestionService`) | Inserts `Checked`/`Unchecked` for a new Single Checkbox question; soft-deletes the links that no longer fit after a type change. |
| Responses (`ResponseRepository`) | A response linked to an active question can't be deleted; links lead from a response to the surveys that use it ([responses-feature.md](responses-feature.md#when-a-survey-uses-a-response)). |
| Survey builder, render, progress and field rules (`SurveyTemplateRepository.GetQuestionOptionsAsync`) | The active links to active responses, in `DisplayOrder`, with names and translations: the options a survey shows, and the only options a field rule may name. |
| Reports of the GSS web app that shares this database (`SurveyDataAnalysis`, `GSS-019`) | One row per active link with the share of answers that picked it. A removed option drops out of that report, which is why a question that surveys use keeps its options. |

## Endpoints

All routes are versioned (`api/v{version}/question-responses`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{questionId}` has the route constraint `int:min(1)`.

| Method and route | ASM permission (module `QUERES`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /question-responses` | View | 200, one entry per question that has options (`[]` if none); `[ClientCache]` | 403 |
| `GET /question-responses/{questionId}` | View | 200; `[ClientCache]` | 403, 404 |
| `GET /question-responses/{questionId}/surveys` | View | 200 `{ surveys: [{ surveyId, name, isActive }], otherSurveyCount }`; `[ClientCache]` | 403, 404 |
| `POST /question-responses` | Create | 201 with `Location` and the full entry; `[Idempotent]` | 400, 403, 404, 409, 422 |
| `PUT /question-responses/{questionId}` | Update | 204 | 400, 403, 404, 409 |
| `DELETE /question-responses/{questionId}` | Delete | 204 (also when the question has none) | 403, 404, 409 |

Every endpoint can also answer 401, 429 and 5xx, as described in [error-contract.md](../architecture/error-contract.md).

`POST` assigns options to a question that has none; `PUT` replaces the complete list of a question that has some; `DELETE` removes them all. Reads and the `POST` answer return one entry per question, so a grid needs no further calls: `questionId`, `question` (text), `questionType` (name), `departmentId`, `responseIds` and `responseNames` (same order).

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per broken rule, written `"{Field}: {message}"`.

| Field | Create (`CreateQuestionResponseDtoValidator`) | Update (`UpdateQuestionResponseDtoValidator`) |
| --- | --- | --- |
| `questionId` | Greater than 0 ("Question is required.") | From the route |
| `responseIds` | `ResponseIdsValidator` | `ResponseIdsValidator` |

`ResponseIdsValidator`: at least one ID ("At least one Response is required."), at most 200 ("A Question can have at most 200 Responses."), every ID positive ("Response IDs must be positive."), no repeats ("A Response can be assigned only once."). Omitting `responseIds` reads as an empty list and fails the first rule; `"responseIds": null` fails a `NotNull` rule in both DTO validators with the same message (a child validator skips a null value, so it needs its own rule).

### Order of Checks on a Write

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has QUERES Create / Update / Delete?"}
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
    F -- yes --> G{"Question active and in a<br/>manageable department?"}
    G -- no --> R404[404 Question not found]
    G -- yes --> H{"POST / PUT: type takes options?<br/>every response active in the question's department?"}
    H -- no --> R400c[400]
    H -- yes --> T[["Transaction: lock the question row<br/>(UPDLOCK; 404 if deleted meanwhile)"]]
    T --> I{"POST: no options yet?<br/>PUT: has options, none removed<br/>that a used question keeps?"}
    I -- no --> R409b[404 / 409, rolled back]
    I -- yes --> W[("Write dbo.QuestionResponse")]
    W --> OK[201 / 204]
```

`DELETE` skips the type and response checks; it takes the same lock, then runs the survey check and one batch statement in the transaction.

The lock is `QuestionRepository.LockAsync`: `SELECT ... FROM dbo.Question WITH (UPDLOCK, ROWLOCK)` on the active question, held until the transaction ends (the pattern of the per-survey lock in [surveys-feature.md](surveys-feature.md)). Writers of one question's options therefore run one after the other, and the next one reads what the last one committed. A question update or delete writes the same row, so it waits too.

### When a Survey Uses a Question

`QuestionRepository.GetSurveyUsagesAsync` decides it, the same rule as in [questions-feature.md](questions-feature.md#when-a-survey-uses-a-question). A **non-deleted** survey uses a question when it has a `SurveyTemplate` row for the question that is either active (the question is on the survey now), or removed while the survey has collected answers to the question (an active `SurveyResponseAnswer` of an active `SurveyResponse` of that survey).

While any survey uses the question, its options can't be removed: answers store response IDs, so a removed option would leave collected answers without a label in the survey, and it drops out of the GSS web app's analysis report. Adding and reordering stay allowed, and an added option is kept like the others once saved. Taking the question off every survey that holds no answers to it frees the list.

### Which Links Count

Only links to **active responses of the question's department** count. A link whose response was deleted, or moved to another department, is:

- left out of `responseIds` and `responseNames` on every read;
- not a "removed option" on update: a `PUT` drops it without asking whether surveys use the question, because a caller never saw it and can't send it back;
- not counted by delete: when every link of a used question points at such a response, `DELETE` goes ahead;
- not an option at all: a question whose links all point at such responses **has no options**. `GET` and `PUT` answer 404, the list leaves it out, and `POST` soft-deletes those links and inserts the new ones.

Moves no longer create such links: a response that an active question offers can't change department ([responses-feature.md](responses-feature.md#update)), and moving a question removes its options ([questions-feature.md](questions-feature.md#update)). They can still come from a response deleted or moved before those rules, or by the GSS web app.

A response linked **twice** to one question (from two creates at once before the lock, or from the GSS web app that shares this database) counts once, at its first place: reads show it once, and a `PUT` keeps the first link and soft-deletes the repeats without asking whether surveys use the question, because nothing a survey shows is lost. Leaving the response out altogether is still a removal.

### Create

`POST` takes `{ questionId, responseIds }`.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `CreateQuestionResponseDtoValidator` | none | 400 |
| The question is active and in a manageable department | Controller → `IQuestionService.IsInDepartmentsAsync` | `Question` by ID, `DepartmentId IN (...)`, `IsDeleted = 0` | 404 "Question not found" |
| The question still exists | `CheckAsync` → `GetByIdAsync` | `Question` by ID, `IsDeleted = 0` | 404 |
| The question row can be locked (inside the transaction) | `QuestionRepository.LockAsync` | `Question` `WITH (UPDLOCK, ROWLOCK)`, `IsDeleted = 0` | 404 when it was deleted meanwhile |
| **Option type**: its type is one of the [option types](#option-question-types) | `CheckAsync` → `GetQuestionTypesAsync` | `Code` join `CodeGroup` | 400 "Question type '{name}' does not take Responses." |
| **Same department**: every ID is an active response of the question's department | `CheckAsync` → `ResponseRepository.GetByDepartmentsAsync` | `Response` by `DepartmentId`, `IsDeleted = 0` | 400 "Responses {ids} do not exist in the Question's Department." |
| **Create once**: the question has no [counted](#which-links-count) links (inside the transaction) | `CreateAsync` → `GetByQuestionAsync` | `QuestionResponse` by `QuestionId`, `IsDeleted = 0` | 409 "The Question already has Responses. Update them instead." |

On success the links are inserted with `DisplayOrder` 1 to n in the order sent, and the answer is 201 with `Location: /api/v1/question-responses/{questionId}` and the entry read back inside the same transaction. Under `[Idempotent]` the transaction is the request's own (joined, not nested), so the links and the stored response commit together.

### Update

`PUT` takes `{ responseIds }`: the complete list in display order.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `UpdateQuestionResponseDtoValidator` | none | 400 |
| Question in scope, still exists, option type, same-department responses | as for create | as for create | 404 / 400 as for create |
| The question row can be locked (inside the transaction) | `QuestionRepository.LockAsync` | as for create | 404 when it was deleted meanwhile |
| The question has [counted](#which-links-count) links | `UpdateAsync` → `GetByQuestionAsync` | `QuestionResponse` by `QuestionId`, `IsDeleted = 0` | 404 "Question not found"; use `POST` |
| **Kept by surveys**: when the list leaves out a [counted](#which-links-count) option, [no survey uses](#when-a-survey-uses-a-question) the question | `UpdateAsync` → `GetSurveyUsagesAsync` | only when a counted option is left out | 409 "Responses of a Question that surveys use can't be removed." |
| The reordered links were not changed meanwhile (only possible from a writer outside the lock, such as the GSS web app) | `UpdateRangeAsync` (locks the active rows, writes only if all are still active) | the update itself | 409 "The Question's Responses changed meanwhile. Reload and try again." |

When the checks pass, in one transaction:

1. Links not in the list, and repeats of a response linked twice, are soft-deleted.
2. Kept links whose position changed get the new `DisplayOrder`; unchanged ones are not written.
3. New responses are inserted at their position.

Any failure rolls the whole transaction back, so a refused `PUT` writes nothing. Sending the same list again writes nothing.

### Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The question is active and in a manageable department | Controller → `IsInDepartmentsAsync` | as for create | 404 "Question not found" |
| The question row can be locked (in a transaction) | `QuestionRepository.LockAsync` | as for create | 404 when it was deleted meanwhile |
| The question has active links | `DeleteAsync` → `GetByQuestionAsync` | `QuestionResponse` by `QuestionId`, `IsDeleted = 0` | none: 204 without a write |
| **Kept by surveys**: no survey uses the question, or none of its links [counts](#which-links-count) | `DeleteAsync` → `GetSurveyUsagesAsync`, then the read | `Question` usage, `Response` by department | 409 "Responses of a Question that surveys use can't be removed." |

Delete soft-deletes every active link of the question; the responses themselves stay. A second delete answers 204.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /question-responses` | One entry per active question of the manageable departments that has at least one [counted](#which-links-count) link, in `QuestionId` order. An empty department list returns `[]` without a query. |
| `GET /question-responses/{questionId}` | 404 unless the question is active, in a manageable department and has at least one [counted](#which-links-count) link. A response linked twice is listed once (also in the list above). |
| `GET /question-responses/{questionId}/surveys` | 404 unless the question is active and in a manageable department. The surveys that [use the question](#when-a-survey-uses-a-question), once per survey, ordered by name then ID; those of the caller's manageable departments named, the rest counted. Same data as `GET /questions/{id}/surveys`. |

The three reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304.

## Authorization and Department Scoping

The module code `QUERES` (`ModuleCode.QuestionsResponses`) must match the module configured in ASM; confirm it before deploying. It is separate from the questions module (`QUE`), so a caller can be allowed to manage questions without managing their options, or the other way round.

| Action | ASM access type |
| --- | --- |
| List, get, get surveys | View |
| Create | Create |
| Update | Update |
| Delete | Delete |

Callers work only inside their **manageable departments** (own plus ASM-granted; see [asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). Scope is checked on the **question**, through `IQuestionService.IsInDepartmentsAsync`:

- The list returns only questions of those departments.
- Every route with a `questionId`, and `POST` for the `questionId` in its body, answers 404 "Question not found" for a question of another department, the same as a missing one, so IDs cannot be probed.
- The responses need no separate scope check: they must belong to the question's department, which is already in scope.
- A scope that cannot be resolved answers 403 "Access denied"; an ASM failure is an outage (503).

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Assign three options to a Drop Down question:

```http
POST /api/v1/question-responses
Idempotency-Key: 5d0a8c14-6b3e-4f27-8e91-0c4a7f2b1d36

{ "questionId": 7, "responseIds": [12, 10, 11] }
```

```http
HTTP/1.1 201 Created
Location: /api/v1/question-responses/7

{
  "succeeded": true,
  "message": "Question responses created successfully",
  "data": {
    "questionId": 7, "question": "How did you hear about the event?", "questionType": "Drop Down", "departmentId": 30,
    "responseIds": [12, 10, 11], "responseNames": ["Friend", "Email", "Notice board"]
  }
}
```

Reorder and drop `11` while a survey uses the question:

```http
PUT /api/v1/question-responses/7

{ "responseIds": [10, 12] }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "Responses of a Question that surveys use can't be removed.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "Responses of a Question that surveys use can't be removed." }]
}
```

`{ "responseIds": [10, 12, 11, 14] }` (reorder and add) answers 204 for the same question.

## Code Map

| Layer | File |
| --- | --- |
| Core | [QuestionResponse.cs](../../src/GSS.Core/Entities/QuestionResponse.cs), [IQuestionResponseRepository.cs](../../src/GSS.Core/Interfaces/IQuestionResponseRepository.cs), [IQuestionRepository.cs](../../src/GSS.Core/Interfaces/IQuestionRepository.cs) (`GetSurveyUsagesAsync`) |
| Business | [QuestionResponseService.cs](../../src/GSS.Business/Services/QuestionResponseService.cs), [IQuestionResponseService.cs](../../src/GSS.Business/Services/Interfaces/IQuestionResponseService.cs), DTOs ([QuestionResponseDto.cs](../../src/GSS.Business/DTOs/QuestionResponseDto.cs), [CreateQuestionResponseDto.cs](../../src/GSS.Business/DTOs/CreateQuestionResponseDto.cs), [UpdateQuestionResponseDto.cs](../../src/GSS.Business/DTOs/UpdateQuestionResponseDto.cs), [UsingSurveysDto.cs](../../src/GSS.Business/DTOs/UsingSurveysDto.cs)), validators ([CreateQuestionResponseDtoValidator.cs](../../src/GSS.Business/Validators/CreateQuestionResponseDtoValidator.cs), [UpdateQuestionResponseDtoValidator.cs](../../src/GSS.Business/Validators/UpdateQuestionResponseDtoValidator.cs), [ResponseIdsValidator.cs](../../src/GSS.Business/Validators/ResponseIdsValidator.cs)), [SurveyUsages.cs](../../src/GSS.Business/Helpers/SurveyUsages.cs), [UnitOfWorkExtensions.cs](../../src/GSS.Business/Helpers/UnitOfWorkExtensions.cs) |
| Infrastructure | [QuestionResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionResponseRepository.cs), [QuestionRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionRepository.cs), [ResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/ResponseRepository.cs), registered in `DataAccessExtensions`; migration [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql) |
| Api | [QuestionResponseController.cs](../../src/GSS.Api/Controllers/QuestionResponseController.cs), `ModuleCode.QuestionsResponses` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

The service is registered in `Business/DependencyInjection.cs`; validators are discovered by assembly scanning. There is no Mapster config: `ToDto` builds the entry by hand.

## Testing

- Unit, `QuestionResponseServiceTests`: create (links in the order sent, already has options 409, type without options 400, response of another department 400, unknown question 404); update (removes, reorders and adds in one set, question without options 404, removing an option of a used question 409 and writes nothing, adding and reordering for a used question saved, a link to a response that is gone does not block the save); delete (removes every link and succeeds when there are none, used question 409, only links to gone responses succeeds); the lock (taken before create reads the links; create, update and delete of a question deleted meanwhile 404 and write nothing); a response linked twice (shown once, a `PUT` keeps the first link and drops the repeat even for a used question, leaving it out is still a removal); only links to gone responses count as none (`GET` and `PUT` 404, `POST` replaces them); surveys list names the caller's and counts the rest; list groups links per question in display order and shows only responses of the question's department.
- Unit, `QuestionResponseDtoValidatorTests`: a valid request, a missing question, `"responseIds": null` on create and update, an empty list, a zero ID, a repeat, more than 200.
- Unit, `QuestionResponseControllerTests`: list scoped to the caller's departments, update of another department's question 404 without calling the service, create conflict 409, surveys named for the caller's departments, surveys of another department's question 404, in-scope delete 204.
- Architecture: `RepositorySqlTests` checks the repository builds SQL from constants; `RouteConstraintTests` the `{questionId:int:min(1)}` routes.
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests.QuestionSurveyUsages_CoverSurveysTheQuestionIsOn_AndOnesWithCollectedAnswers` and `QuestionSurveyUsages_NameEachLiveSurveyOnce_ByName` cover the usage query, and `QuestionLock_FindsOnlyAnActiveQuestion` the lock. The repository's own reads have no integration test.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No database uniqueness**: there is no unique index on `(QuestionId, ResponseId) WHERE IsDeleted = 0`. This API never links a response twice (the per-question lock), but the GSS web app that shares this database can; such a repeat shows twice in a survey (the render reads every active link) until a `PUT` of the question drops it.
- **A question without options answers "Question not found"**: `GET` and `PUT` of a question that exists but has no counted links return 404 with that message; a client must treat it as "no options yet" and `POST`.
- **Concurrent writes are last write wins**: two `PUT`s of the same question run one after the other under the lock and both apply; nothing detects that the list changed between a client's read and its write.
- **The survey check is not atomic**: a question put on a survey, or an answer saved, between the check and the write is not caught.
- **Answers of deleted surveys do not count**: a question whose only answers belong to deleted surveys has a free option list once no live survey holds it.
- **The GSS web app does not enforce the rule**: the GSS web app that shares this database can still remove an option of a used question.
- **Deleting a question leaves its links**: they stay active but are no longer read, because every read joins the question with `IsDeleted = 0`. They still block the delete of their responses only while the question is active.

## References

- [questions-feature.md](questions-feature.md) for question types, the Single Checkbox options and the type-change fit
- [responses-feature.md](responses-feature.md) for the responses a question links to
- [survey-render-feature.md](survey-render-feature.md) for how options are shown
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [dapper-hybrid-approach.md](../architecture/dapper-hybrid-approach.md) for the repository base and batch writes
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
