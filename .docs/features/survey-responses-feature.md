# Survey Responses Feature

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

`GET api/v1/surveys/{id}/responses` lists a survey's respondents a page at a time, and `GET api/v1/surveys/{id}/responses/{responseId}` returns one response: who answered and when, its place among the responses, its neighbours and its answers. The gss-ui Results page uses them for its Responses tab, which draws each response read-only as the survey, with "n of N" arrows and a respondent picker, as Microsoft Forms and Google Forms do. Gap A2 of the [survey feature gap analysis](../architecture/survey-feature-gap-analysis.md).

Responses are in arrival order (`SurveyResponseId`). The survey itself (questions, sections, rules, design) comes from `GET /surveys/{id}/render`.

## Data Model

None. The feature only reads the legacy `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` tables (with `dbo.MisEntity` for entity names) and asks MIS `Person/Profile` for person names. It adds no migration or index.

Who a response row names (from the legacy links, [survey-host-embedding.md](../architecture/survey-host-embedding.md)):

| Column | Meaning |
| --- | --- |
| `CreatedBy` | The user who filled it in (the link's `uid`, a MIS person ID); `0` when the link had none |
| `PersonId` | The person the answers are about (ERS's `prid`, possibly a family member); null on every EMS row and on anonymous answers |
| `EntityId` | The EMS context entity |
| `PersonEntityId` | The ERS member's centre |

## Endpoints

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/responses?page=&pageSize=` | View | 200; `[ClientCache]` | 400 (`page` below 1, `pageSize` outside 1-100), 403, 404 |
| `GET /surveys/{id}/responses/{responseId}` | View | 200; `[ClientCache]` | 403, 404 (survey missing, or not an active response of it) |

A respondent (list item) holds `surveyResponseId`, `number` (place in arrival order, from 1), `anonymous`, `name`, `subjectName`, `entityName`, `created`, `lastUpdated`. A page adds `page`, `pageSize` (default 50), `total`, `hasMore` and `namesUnavailable`. One response adds `total`, `previousId`, `nextId`, `answers` (`questionId`, `responseId`, `value`; the first per question, as the answer form reads them), `externalOptions` and `namesUnavailable`.

## Business Rules

### Who Answered

- `name` is the MIS name of the respondent ("First Middle Last", blank parts left out): `CreatedBy`, or `PersonId` when `CreatedBy` is 0 (a link without a `uid`: the person the response is about is taken as having answered, rather than shown as unknown); null when neither is set or MIS has no such person.
- `subjectName` is the MIS name of `PersonId` when it is set and differs from the respondent (an ERS answer about a family member); else null.
- `entityName` is the `dbo.MisEntity` name of `EntityId`, else of `PersonEntityId`.
- Names are asked of MIS once per request, after the database reads and outside any transaction. If MIS fails, the names are null, `namesUnavailable` is true, the failure is logged once at Warning (EventId 3217) and the request still succeeds.

### Anonymity

A response is anonymous when the survey's anonymity is `Yes`, or it is `Optional` and the row stores no `PersonId`. On an `Optional` survey such a row may be an anonymous choice or an EMS row (EMS never sends a person), and nothing tells them apart, so it is never named. An anonymous response has `name`, `subjectName` and `entityName` null, `created` and `lastUpdated` cut to their UTC day (midnight), and its people are never sent to MIS. The day only, because a launch tells its host the exact time of every save together with the person, anonymous or not, so an exact time would match the response to that person at a glance; the UI shows that day in UTC, without a time. This hides the time, not the respondent: responses stay in arrival order (`number`, the page order, `previousId` and `nextId`), so anyone holding the host's records of who saved when can still line the two up in order. Like Microsoft Forms and Google Forms, GSS keeps arrival order; anonymity here means no name, subject or entity, not that a host-data holder cannot match a response.

No response of either endpoint carries a person, position or role ID (`CreatedBy`, `LastUpdatedBy`, `PersonId`, `PositionId`, `RoleId`), nor `PersonEntityId`, `EventId` or `SurveyOccurrenceId`.

### Organization and Person Drop Downs

`externalOptions` holds, for each answered Region, Center, Zone, KathaSevak or Pujya Saint Name drop down, only the chosen value with its name: from `dbo.MisEntity` for Region, Center and Zone, from MIS (in the same call as the respondent's name) for KathaSevak and Pujya Saint Name, else `#<id>`. The renderer then shows the chosen name without loading every choice.

### Performance

Every read seeks `IX_SurveyResponse_SurveyId_IsDeleted`, whose rows carry the clustered `SurveyResponseId`: a page is `OFFSET … FETCH` over that index's IDs plus a count, then reads the full rows and entity names for those IDs only (a deferred join), and a response's place is four counts and bounds over the same index. Skipping and counting still grow with the survey's size: on a 25,000-response survey among 250,000 rows, page 500 took about 5 ms (66 ms when the page read every skipped row too) and page 1 about 1 ms, warm cache, local SQL Server. One response's answers seek `IX_SurveyResponseAnswer_SurveyResponseId`.

## Authorization and Department Scoping

`[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`, then `SurveyScopedControllerBase.RejectSurveyAsync`: a survey outside the caller's manageable departments is a 404, as for every survey route. A response ID of another survey is a 404 too.

## Request and Response Examples

```http
GET /api/v1/surveys/42/responses?page=1&pageSize=2
```

```json
{
  "succeeded": true,
  "message": "Survey responses retrieved successfully",
  "data": {
    "items": [
      {
        "surveyResponseId": 901,
        "number": 1,
        "anonymous": false,
        "name": "Ramesh Patel",
        "subjectName": "Mira Patel",
        "entityName": "Bochasan",
        "created": "2026-12-07T10:30:00Z",
        "lastUpdated": "2026-12-08T09:12:00Z"
      },
      {
        "surveyResponseId": 905,
        "number": 2,
        "anonymous": true,
        "name": null,
        "subjectName": null,
        "entityName": null,
        "created": "2026-12-07T11:00:00Z",
        "lastUpdated": "2026-12-07T11:00:00Z"
      }
    ],
    "page": 1,
    "pageSize": 2,
    "total": 1284,
    "hasMore": true,
    "namesUnavailable": false
  }
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyResponseBrowse.cs](../../src/GSS.Core/Models/SurveyResponseBrowse.cs), [ISurveyResponseBrowseRepository.cs](../../src/GSS.Core/Interfaces/ISurveyResponseBrowseRepository.cs) |
| Infrastructure | [SurveyResponseBrowseRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResponseBrowseRepository.cs) |
| Business | [SurveyResponsesService.cs](../../src/GSS.Business/Services/SurveyResponsesService.cs), [SurveyRespondents.cs](../../src/GSS.Business/Helpers/SurveyRespondents.cs), [SurveyResponseBrowseDto.cs](../../src/GSS.Business/DTOs/SurveyResponseBrowseDto.cs) |
| Api | [SurveyResponsesController.cs](../../src/GSS.Api/Controllers/SurveyResponsesController.cs), [SurveyResponsesQuery.cs](../../src/GSS.Api/Models/SurveyResponsesQuery.cs), [SurveyResponsesQueryValidator.cs](../../src/GSS.Api/Validators/SurveyResponsesQueryValidator.cs) |

## Differences from the Legacy MVC Controller

New in GSS: the legacy app has no response browser; owners read answers in data dumps.

## Testing

- Unit: `SurveyRespondentsTests` (anonymity by setting and row, respondent and subject, IDs sent to MIS, names), `SurveyResponsesServiceTests` (names, subjects, anonymous and optional surveys, `CreatedBy` 0, MIS failure, place, answers, drop-down labels).
- Integration: `SurveyResponseBrowseRepositoryIntegrationTests` (order, total, entity fallback, place and neighbours, other survey and deleted rows), `SurveyResponsesApiIntegrationTests` (page, paging limits, one response, another survey's response, no person IDs in any response).

## Known Limits

- **No name search**: names live in MIS; the picker scrolls and jumps by number.
- **EMS rows on Optional surveys are anonymous**: their names are hidden because an anonymous choice cannot be told apart.
- **Current questions only**: answers to questions no longer on the survey are returned but not drawn.
- **Current state only**: a response is updated in place; there is no history.
- **Legacy times**: `Created` and `LastUpdated` are legacy `datetime` values that legacy rows may hold in server-local time.

## References

- [survey-results-feature.md](survey-results-feature.md) for the response summary
- [survey-host-embedding.md](../architecture/survey-host-embedding.md) for the legacy link parameters
- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md) for gap A2
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and department scope
