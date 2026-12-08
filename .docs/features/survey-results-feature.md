# Survey Results Feature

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

`GET api/v1/surveys/{id}/results/summary` returns a survey's response summary: the number of responses, when the last one was saved, and for each current question how it was answered (counts per option, averages, the latest typed answers). It reads the answers that both the legacy app and GSS save, aggregated in SQL, so the response stays small whatever the survey's size. The gss-ui Results page polls it every 30 seconds while it is open. Gap A1 of the [survey feature gap analysis](../architecture/survey-feature-gap-analysis.md).

There are no filters: the summary covers everything the survey has collected, as Microsoft Forms and Google Forms show it.

## Data Model

None. The feature only reads the legacy `dbo.SurveyResponse` and `dbo.SurveyResponseAnswer` tables (with `dbo.Response` and `dbo.MisEntity` for names) and adds no migration or index.

How each control stores its answer:

| Question types | Stored as |
| --- | --- |
| Drop Down, Multiple Radio Button, Rating Options, Rating Slider, external drop downs | `ResponseId` = the chosen option (or MIS entity or person); a Rating Slider without options stores `Value` = its position, 1 to 5 |
| Multiple CheckBox | `Value` = comma list of option IDs |
| Ranking | `Value` = comma list of option IDs in the respondent's order |
| Single Checkbox | `Value` = `true` / `false` (a legacy row may hold the Checked or Unchecked option's `ResponseId`) |
| Rating Star | `Value` = number of stars, `0` for none |
| Number, Decimal, Currency | `Value` = the number as text |
| Text Box, Text Area, Email, Phone, Date, Time, Date Time | `Value` = the text |
| Consent | `Value` = `Agreed` |
| Signature | `Value` = the drawn image as text |

## Endpoints

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/results/summary` | View | 200; `[ClientCache]` (an unchanged summary answers a poll with 304) | 403, 404 |

The response holds:

| Field | Content |
| --- | --- |
| `surveyId`, `responseCount` | The survey and its active responses |
| `lastResponseAt` | The newest response's `LastUpdated`, as stored, sent as UTC; null without responses |
| `questions` | One entry per current question in survey order: `surveyTemplateId`, `questionId`, `name`, `questionTypeName`, `sectionId`, `sectionName`, `answeredCount`, `kind`, then the members of its kind |

## Business Rules

### What Counts

- A response is a `dbo.SurveyResponse` row of the survey with `IsDeleted = 0`, from any application, event, occurrence or person.
- An answer is a `dbo.SurveyResponseAnswer` row with `IsDeleted = 0` of such a response, with a `ResponseId` or a `Value` holding more than spaces. A star rating of `0` is no answer.
- Counts are responses, not rows: a duplicate legacy answer row, or an option listed twice in one answer, counts once.
- Questions are the survey's current questions. Answers to a question removed from the survey are not shown; answers to an option no longer offered are, with `offered: false`.
- Percentages are of `answeredCount`. The API sends counts and the UI works out the percentages.

### Question Kinds

| `kind` | Question types | Members |
| --- | --- | --- |
| `Choice` | Drop Down, Multiple Radio Button | `options`: offered options in display order (zero counts kept), then answered options no longer offered |
| `Scale` | Rating Options, Rating Slider | `options`, as `Choice`; a slider without options lists its positions 1 to 5 (named by number, `responseId` 0) |
| `MultiChoice` | Multiple CheckBox | `options`; a response counts once per ticked option |
| `Switch` | Single Checkbox | `options`: Checked and Unchecked |
| `Stars` | Rating Star | `stars`: `average` of the non-zero answers (2 places) and `distribution` from 1 star to the number of the question's options, else its `RatingCount` (default 5), as the form draws it |
| `Ranking` | Ranking | `ranking`: each option's `averagePosition` (1 = first, 2 places), best first |
| `Number` | Number, Decimal, Currency | `numbers` (`average`, `min`, `max`; null without numeric answers), `decimalPlaces` (0 for Number, else the setting, default 2), `currencyCode` (Currency only, default USD), `latest` |
| `Text` | Text Box, Text Area, Email, Phone, Date, Time, Date Time | `latest` |
| `Consent`, `Signature`, `Other` | Consent, Signature, any other type | `answeredCount` only; a signature's image is never returned |
| `External` | Region, Center, Zone, KathaSevak, Pujya Saint Name Drop Down | `options`: the 10 most chosen, then `otherCount` for the rest |

`latest` holds up to 5 newest answers (by the response's `LastUpdated`, then answer ID), as stored, each cut to 200 characters plus `…`. Values that are not numbers (`12abc`, `1,000`) are left out of `numbers`; malformed lists (`3,,4`, `abc`) are skipped item by item for Multiple CheckBox and whole for Ranking.

External names: Region, Center and Zone come from `dbo.MisEntity`; KathaSevak and Pujya Saint Name answers, and IDs `dbo.MisEntity` does not hold, show as `#<id>` (no MIS call is made).

### Performance

`SurveyResultsRepository` runs one batch: the survey's active responses into `#r` (through `IX_SurveyResponse_SurveyId_IsDeleted`), one pass over their active answers into a narrow `#a` (the value only for the questions whose value is aggregated: a Multiple CheckBox or Ranking list cut to 4,000 characters, which a cut list is then left out of; any other value to 201, one more than a shown latest answer), then one result set per aggregate from `#a`. Measured on 25,000 responses and 2.85 million answers, for a survey of 5,000 responses with 10 questions: about 0.7 s, against 2.2 s for one pass per aggregate. A survey with few answers seeks `IX_SurveyResponseAnswer_SurveyResponseId` (45 logical reads in the same database); for a survey holding a large share of the table, SQL Server prefers one scan of `dbo.SurveyResponseAnswer`. No index was added: answers are read with their `Value` (`nvarchar(max)`), which no index can cover.

## Authorization and Department Scoping

`[AsmAuthorize(ModuleCode.Surveys, AccessType.View)]`, then `SurveyScopedControllerBase.RejectSurveyAsync`: a survey outside the caller's manageable departments is a 404, as for every survey route. Typed answers are shown for anonymous surveys too; the summary never says who answered.

## Request and Response Examples

```http
GET /api/v1/surveys/42/results/summary
```

```json
{
  "succeeded": true,
  "message": "Survey results summary retrieved successfully",
  "data": {
    "surveyId": 42,
    "responseCount": 2,
    "lastResponseAt": "2026-12-02T10:30:00Z",
    "questions": [
      {
        "surveyTemplateId": 7,
        "questionId": 101,
        "name": "Attending",
        "questionTypeName": "Drop Down",
        "sectionId": null,
        "sectionName": null,
        "answeredCount": 2,
        "kind": "Choice",
        "options": [
          { "responseId": 5, "name": "Yes", "count": 2, "offered": true },
          { "responseId": 6, "name": "No", "count": 0, "offered": true }
        ],
        "otherCount": 0,
        "stars": null,
        "ranking": [],
        "numbers": null,
        "currencyCode": null,
        "decimalPlaces": null,
        "latest": []
      }
    ]
  }
}
```

## Code Map

| Layer | File |
| --- | --- |
| Core | [SurveyResultsAggregate.cs](../../src/GSS.Core/Models/SurveyResultsAggregate.cs), [ISurveyResultsRepository.cs](../../src/GSS.Core/Interfaces/ISurveyResultsRepository.cs) |
| Infrastructure | [SurveyResultsRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyResultsRepository.cs) |
| Business | [SurveyResultsService.cs](../../src/GSS.Business/Services/SurveyResultsService.cs), [SurveyResultKinds.cs](../../src/GSS.Business/Helpers/SurveyResultKinds.cs), [SurveyResultsMapper.cs](../../src/GSS.Business/Helpers/SurveyResultsMapper.cs), [SurveyResultsSummaryDto.cs](../../src/GSS.Business/DTOs/SurveyResultsSummaryDto.cs) |
| Api | [SurveyResultsController.cs](../../src/GSS.Api/Controllers/SurveyResultsController.cs) |

## Differences from the Legacy MVC Controller

New in GSS: the legacy app has no results page. Its readable answer text (`dbo.GetResponseValue`, `dbo.vw_ResponseValues`) names Center and Zone answers from `dbo.MisEntity` too; the summary also names Region answers that way.

## Testing

- Unit: `SurveyResultsMapperTests` (every kind, the type-name table), `SurveyResultsServiceTests`.
- Integration: `SurveyResultsRepositoryIntegrationTests` (each aggregate on seeded legacy rows: deleted rows, malformed lists, non-numbers, long values, 10+ question IDs), `SurveyResultsApiIntegrationTests` (200, no responses, 404, 304).

## Known Limits

- **No filters**: always the whole survey (filters are gap A6).
- **Latest 5 only**: every typed answer is gap A2 (browse responses).
- **Legacy times**: `LastUpdated` is a legacy `datetime` that legacy rows may hold in server-local time; `lastResponseAt` inherits it.
- **Person drop downs by ID**: KathaSevak and Pujya Saint Name answers show `#<id>`.
- **Not a snapshot**: the question read and the answer aggregate are separate reads, so an answer saved between them shows on the next poll.

## References

- [surveys-feature.md](surveys-feature.md) for questions and their options
- [survey-feature-gap-analysis.md](../architecture/survey-feature-gap-analysis.md) for gap A1
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and department scope
