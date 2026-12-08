# Survey Render Feature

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

`GET api/v1/surveys/{id}/render` returns everything needed to draw a survey for the people answering it, in one request: questions and layout, sections, active field rules with their codes, the design, and the languages it can be shown in. Embedded surveys use it.

## Data Model

None. It composes existing reads of the [surveys](surveys-feature.md) and [survey design](survey-design-feature.md) features.

## Endpoints

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/render` | View | 200; `[ClientCache]` | 403, 404 |

The response holds:

| Field | Content |
| --- | --- |
| `surveyId`, `name`, `description`, `showSectionsAsSteps`, `showQuestionsSideBySide` | Basic information |
| `questions` | As `GET /surveys/{id}/questions`: layout order with `row` |
| `sections` | `sectionId`, `name`, `description` and `translations` of the sections those questions are in, whatever department owns them |
| `fieldRules` | The rules that are switched on, each with its `conditions`, `actions`, `branches` (show or hide a section, go to a later section, end the survey with an optional ending) and `effects` (require, enable, disable or fill in a question) |
| `ruleLookups` | `actions`, `logicalOperators`, `comparisonOperators` codes the rules use |
| `design` | As `GET /surveys/{id}/design`: theme, overrides and thank-you page |
| `languages` | `enableMultiLanguage`, `primaryLanguage` (`en`, or `gu` when Gujarati is the primary language) and the survey's name and description `translations`; questions and options carry their own `translations` |

## Business Rules

- Read only; writes nothing.
- The reads run one after another, outside a transaction. A survey deleted between them answers 404; one edited between them is drawn as it is next time.
- Rules switched off (`isActive = false`) are left out.
- The renderer applies branches from the answers given: a hidden section's questions are not asked; a go-to skips the sections between the rule's last condition question and the target; an end stops the survey there and shows the rule's ending (or the survey's thank-you page when it has none). Questions skipped this way are not required. It applies effects too: a matching rule's `Require` makes a question required, a disabled question (by `Disable` while its rule matches, or `Enable` until it does) cannot be changed and is not checked but its answer is saved, and a `SetValue` fills in the answer when its rule comes to match (never over saved answers being drawn) and puts back the earlier answer when the rule stops matching, unless the person changed it meanwhile.
- A survey whose design was never saved gets the GSS default design.
- A single-language survey has `enableMultiLanguage` false, `primaryLanguage` `en` and no translations. The renderer then shows no language switch.

## Authorization and Department Scoping

Module `SUR` View (placeholder; confirm in ASM). A survey of a department outside the caller's manageable departments (own plus ASM-granted) answers 404, like a missing one. See [asm-authorization.md](../architecture/asm-authorization.md).

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

```http
GET /api/v1/surveys/12/render
```

```json
{
  "succeeded": true,
  "message": "Survey render retrieved successfully",
  "data": {
    "surveyId": 12,
    "name": "Sabha report",
    "showSectionsAsSteps": false,
    "showQuestionsSideBySide": false,
    "questions": [],
    "sections": [],
    "fieldRules": [],
    "ruleLookups": { "actions": [], "logicalOperators": [], "comparisonOperators": [] },
    "design": { "isSaved": false },
    "languages": { "enableMultiLanguage": true, "primaryLanguage": "gu", "translations": { "gu": { "name": "સભા રિપોર્ટ", "description": "સાપ્તાહિક" } } }
  }
}
```

## Code Map

| Layer | File |
| --- | --- |
| Business | [SurveyRenderService.cs](../../src/GSS.Business/Services/SurveyRenderService.cs), [ISurveyRenderService.cs](../../src/GSS.Business/Services/Interfaces/ISurveyRenderService.cs), [SurveyRenderDto.cs](../../src/GSS.Business/DTOs/SurveyRenderDto.cs) |
| Api | [SurveyRenderController.cs](../../src/GSS.Api/Controllers/SurveyRenderController.cs) |

## Differences from the Legacy MVC Controller

New in GSS; the legacy app has no single render read.

## Testing

- Unit: `SurveyRenderServiceTests`, `SurveyRenderControllerTests`.
- Integration: `SurveyThemeApiIntegrationTests` reads a render with design images.

## Known Limits

- **Managers only**: the endpoint needs `SUR` View and the survey's department in scope. Respondents need a permission of their own once GSS takes answers.
- **Not a snapshot**: the reads are not one transaction, so a concurrent edit can mix old and new parts in one answer.

## References

- [surveys-feature.md](surveys-feature.md) for questions, layout and field rules
- [survey-design-feature.md](survey-design-feature.md) for the design
- [survey-host-embedding.md](../architecture/survey-host-embedding.md) for embedding in host apps
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and department scope
