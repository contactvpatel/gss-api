# Question Responses Feature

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

A question of an option-based type (drop down, radio buttons, checkboxes, rating options, ...) offers a list of responses in a fixed order. This slice replaces `QuestionResponseController` of the legacy MVC app with a REST resource at `api/v1/question-responses`, keyed by question: the resource of a question is its ordered list of response IDs. It builds on the response slice ([responses-feature.md](responses-feature.md)) and the question slice ([questions-feature.md](questions-feature.md)).

## Data Model

The feature uses the existing `dbo.QuestionResponse` table (migration `GSS-002`); it adds no migration. It reads `dbo.SurveyTemplate`, `dbo.Survey` and the collected answers to find the surveys that use a question.

| Column | Type | Notes |
| --- | --- | --- |
| `QuestionResponseId` | `int identity` | Primary key. |
| `QuestionId` | `int` | The question; foreign key to `dbo.Question`, indexed. |
| `ResponseId` | `int` | The response; foreign key to `dbo.Response`, indexed. |
| `DisplayOrder` | `int` | 1-based position among the question's responses. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | audit columns | Soft delete and audit stamps, written by the repository base. |

The API never exposes a link row: a question's links are read and written as one ordered `responseIds` list.

## Endpoints

All routes are versioned (`api/v{version}/question-responses`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown.

| Method and route | ASM permission (module `QUERES`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /question-responses` | View | 200, one entry per question that has responses (`[]` if none); `[ClientCache]` | 403 |
| `GET /question-responses/{questionId}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /question-responses` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404, 409 |
| `GET /question-responses/{questionId}/surveys` | View | 200 with `surveys` (`surveyId`, `name`, `isActive`) and `otherSurveyCount`; `[ClientCache]` | 403, 404 |
| `PUT /question-responses/{questionId}` | Update | 204 | 400, 403, 404, 409 |
| `DELETE /question-responses/{questionId}` | Delete | 204 (also when the question has none) | 403, 404, 409 |

`POST` assigns responses to a question that has none; `PUT` replaces the complete list of a question that has some. Both take `responseIds` in display order.

Every read (and the `POST` answer) returns display text with the IDs, so a grid needs no further calls: `questionId`, `question` (text), `questionType` (name), `departmentId`, `responseIds` and `responseNames` (same order). A link to a response that is no longer active is left out of both lists.

## Business Rules

Enforced in `QuestionResponseService`:

- **Option types only** (create, update): the question's type must be one of `Drop Down`, `Multiple CheckBox`, `Multiple Radio Button`, `Single Checkbox`, `Rating Options`, `Rating Slider` or `Reorder Response Options`, else 400.
- **Same department**: every response must be an active response of the question's own department, else 400 naming the IDs.
- **Create only once**: a question that already has responses answers 409; use `PUT`.
- **Update replaces the set**: in one transaction, responses left out are soft-deleted, kept ones get their new `DisplayOrder`, new ones are added. A question without responses answers 404 on `PUT`.
- **A used question keeps its responses** (update, delete): a non-deleted survey uses a question when the question is on it, or when it has collected answers to the question (even after the survey question was removed). While any survey does, a `PUT` that leaves out a response and a `DELETE` answer 409 and write nothing. Adding and reordering stay allowed, and an added response is kept like the others once saved. A link to a response that is no longer active is never shown, so it does not count: a `PUT` drops it as before. Taking the question off every survey that holds no answers to it frees the list.
- **Surveys listing**: `GET /question-responses/{questionId}/surveys` names the surveys of the caller's manageable departments and only counts the others.
- **Validation** (`CreateQuestionResponseDtoValidator`, `UpdateQuestionResponseDtoValidator`, `ResponseIdsValidator`): `QuestionId > 0` on create; `responseIds` has 1 to 200 positive IDs without repeats.

A `Single Checkbox` question gets its two fixed options when it is created ([questions-feature.md](questions-feature.md)); it can still be changed here, but the UI does not offer it when creating.

## Authorization and Department Scoping

The module code `QUERES` (`ModuleCode.QuestionsResponses`) is the legacy app's code; confirm it in ASM before deploying. Scoping follows the other slices: callers work in their manageable departments (own plus ASM-granted, see [asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)). The controller checks the question's department through `IQuestionService.IsInDepartmentsAsync`; another department's question answers 404, the same as a missing one. The module permission still decides whether the caller may view, create, update or delete.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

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
  "data": { "questionId": 7, "responseIds": [12, 10, 11] }
}
```

```http
PUT /api/v1/question-responses/7

{ "responseIds": [10, 12] }
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [QuestionResponse.cs](../../src/GSS.Core/Entities/QuestionResponse.cs), [IQuestionResponseRepository.cs](../../src/GSS.Core/Interfaces/IQuestionResponseRepository.cs) |
| Business | [QuestionResponseService.cs](../../src/GSS.Business/Services/QuestionResponseService.cs), [IQuestionResponseService.cs](../../src/GSS.Business/Services/Interfaces/IQuestionResponseService.cs), [DTOs](../../src/GSS.Business/DTOs/QuestionResponseDto.cs), [validators](../../src/GSS.Business/Validators/CreateQuestionResponseDtoValidator.cs) |
| Infrastructure | [QuestionResponseRepository.cs](../../src/GSS.Infrastructure/Repositories/QuestionResponseRepository.cs), registered in `DataAccessExtensions` |
| Api | [QuestionResponseController.cs](../../src/GSS.Api/Controllers/QuestionResponseController.cs), `ModuleCode.QuestionsResponses` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |

The service does not extend `EntityServiceBase`: the resource is a replaceable list per question, not an entity with an ID. It is registered in `Business/DependencyInjection.cs`; validators are discovered by assembly scanning.

## Differences from the Legacy MVC Controller

| Legacy action | API |
| --- | --- |
| `Index` (grouped per question, session departments) | `GET /question-responses`, one entry per question, scoped by the caller's departments; question, type and response names come in the same payload; only department names come from MIS |
| `Creator` POST (a row per posted response) | `POST` with the ordered `responseIds`; the audit user is the authenticated user |
| `Editor` GET (assigned and available lists) | `GET /question-responses/{questionId}` (carries `departmentId`) plus `GET /responses`; the available list is the department's responses minus the assigned ones |
| `Editor` POST (insert or update rows) | `PUT` replaces the set in one transaction |
| `Delete` (soft-deletes each link, `ok` / `error` text) | `DELETE` with 204 or 404 |
| `GetQuestion` (questions of a department for the drop down) | `GET /questions`; the UI filters by option type and by questions without responses |
| `GetResponse` (responses of a department) | `GET /responses` |
| No check of the question type or department | Both are validated (400) |

## Testing

- Unit: `QuestionResponseServiceTests` (create, replace, delete, type, department and survey-use rules) and `QuestionResponseControllerTests` (department scoping and result mapping).
- Integration: `QuestionSurveyUsages_CoverSurveysTheQuestionIsOn_AndOnesWithCollectedAnswers` in `SurveyRepositoryIntegrationTests` covers the question usage query it relies on; the repository's own reads have no integration test.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Concurrent writes are last write wins**: two `PUT`s of the same question run one after the other, but nothing detects that the list changed between a client's read and its write.
- **No database uniqueness**: `(QuestionId, ResponseId)` is not unique; the service never adds a duplicate, but two concurrent `POST`s can both pass the "has none" check.
- **The survey check is not atomic**: a question put on a survey between the check and the write is not caught.
- **The legacy app has no such rule**: it can still unassign a response of a used question.

## References

- [responses-feature.md](responses-feature.md) for the responses a question links to
- [questions-feature.md](questions-feature.md) for question types and the fixed single-checkbox options
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
