# Survey Render Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [Where the Columns Are Described](#where-the-columns-are-described)
  - [Other Features That Use the Render](#other-features-that-use-the-render)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Read](#order-of-checks-on-a-read)
  - [Reads](#reads)
  - [Languages](#languages)
  - [What the Renderer Applies](#what-the-renderer-applies)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

`GET api/v1/surveys/{id}/render` returns everything needed to draw a survey for the people answering it, in one request: basic information, questions and layout, sections, the field rules that are switched on with the codes they use, the design and thank-you page, and the languages it can be shown in. The Preview page and embedded surveys use it, and the legacy survey entry builds its form from the same read.

The slice writes nothing. It composes the existing reads of the [surveys](surveys-feature.md) and [survey design](survey-design-feature.md) features (`ISurveyService`, `ISurveyQuestionService`, `ISurveyFieldRuleService`, `ISurveyDesignService`, `ISurveyLanguageService`) plus one section read, so each part is exactly what its own endpoint returns. A draft renders as well as a published survey.

## Data Model

The feature adds no table and no migration. Every table it reads comes from `GSS-002` (`20261121-100000-GSS-002-Survey-Tables.sql`) or the later survey and design migrations described in [surveys-feature.md](surveys-feature.md#data-model) and [survey-design-feature.md](survey-design-feature.md#data-model).

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.Survey` | Read only | Scope check, basic information (`Name`, `Description`, `ShowSectionsAsSteps`, `ShowQuestionsSideBySide`) and languages (`EnableMultiLanguage`, `PrimaryLanguageId`, `LanguageMetadata`). Read once per composed part, each `IsDeleted = 0`. |
| `dbo.SurveySubType` | Read only | Left-joined by the survey detail read (sub-type name); not returned by the render. |
| `dbo.SurveyTemplate` | Read only | The survey's questions in layout order (`QuestionOrder`, `SectionId`, `LayoutRow`, `IsMandatory`, `Remarks`). |
| `dbo.Question` | Read only | Question text, type, settings and translations; also the names of the questions the field rules name. |
| `dbo.QuestionResponse`, `dbo.Response` | Read only | The active options of each question, with their names, order and translations; also the names of the responses the field rules name. |
| `dbo.SurveyTemplateRegularExpression`, `dbo.RegularExpression` | Read only | The validations of each survey question. |
| `dbo.Section` | Read only | Name, description and translations of the sections the questions are in, and of the sections field rule branches name. |
| `dbo.SurveyFieldRule`, `dbo.SurveyFieldRuleCondition`, `dbo.SurveyFieldRuleAction`, `dbo.SurveyFieldRuleBranch`, `dbo.SurveyFieldRuleEffect` | Read only | The survey's field rules with their conditions, actions, branches and effects. |
| `dbo.Code`, `dbo.CodeGroup` | Read only | Question type names, the assignment type name of the detail read, the primary language's code and the rule codes (`ActionId`, `LogicalOperatorId`, `ComparisonOperatorId`). |
| `dbo.SurveyDesign`, `dbo.SurveyTheme` | Read only | The design: theme, overrides and thank-you page. Image bytes (`dbo.DesignAsset`) are not read; the design names image IDs. |

MIS owns departments, so `DepartmentId` values are MIS department IDs with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Survey : "owns (DepartmentId, no FK)"
    SurveySubType ||--o{ Survey : "FK_Survey_SurveySubType"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Question ||--o{ SurveyTemplate : "FK_SurveyTemplate_Question"
    Section |o--o{ SurveyTemplate : "FK_SurveyTemplate_Section"
    Question ||--o{ QuestionResponse : "FK_QuestionResponse_Question"
    Response ||--o{ QuestionResponse : "FK_QuestionResponse_Response"
    SurveyTemplate ||--o{ SurveyTemplateRegularExpression : "FK_SurveyTemplateRegularExpression_SurveyTemplate"
    RegularExpression ||--o{ SurveyTemplateRegularExpression : "FK_SurveyTemplateRegularExpression_RegularExpression"
    Survey ||--o{ SurveyFieldRule : "FK_SurveyFieldRule_Survey"
    SurveyFieldRule ||--o{ SurveyFieldRuleCondition : "FK_SurveyFieldRuleCondition_SurveyFieldRule"
    SurveyFieldRule ||--o{ SurveyFieldRuleAction : "FK_SurveyFieldRuleAction_SurveyFieldRule"
    SurveyFieldRule ||--o{ SurveyFieldRuleBranch : "FK_SurveyFieldRuleBranch_SurveyFieldRule"
    SurveyFieldRule ||--o{ SurveyFieldRuleEffect : "FK_SurveyFieldRuleEffect_SurveyFieldRule"
    Section |o--o{ SurveyFieldRuleBranch : "FK_SurveyFieldRuleBranch_Section"
    Survey ||--o| SurveyDesign : "FK_SurveyDesign_Survey"
    SurveyTheme |o--o{ SurveyDesign : "FK_SurveyDesign_SurveyTheme (null = GSS default)"
    CodeGroup ||--o{ Code : "FK_Code_CodeGroup"
    Code |o--o{ Survey : "PrimaryLanguageId (no FK)"
    Code |o--o{ SurveyFieldRule : "LogicalOperatorId (no FK)"

    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int DepartmentId "MIS department"
        bit ShowSectionsAsSteps "GSS-010"
        bit ShowQuestionsSideBySide "GSS-015"
        bit EnableMultiLanguage
        int PrimaryLanguageId "Code, nullable"
        nvarchar_max LanguageMetadata "name and description translations"
        bit IsDeleted
    }
    SurveyTemplate {
        int SurveyTemplateId PK
        int SurveyId FK "IX_SurveyTemplate_SurveyId"
        int QuestionId FK "IX_SurveyTemplate_QuestionId"
        int SectionId FK "nullable, IX_SurveyTemplate_SectionId"
        int QuestionOrder
        int LayoutRow "nullable (GSS-006)"
        bit IsDeleted
    }
    SurveyFieldRule {
        int SurveyFieldRuleId PK
        int SurveyId FK "IX_SurveyFieldRule_SurveyId"
        bit IsActive "switched on (GSS-009)"
        bit IsDeleted
    }
    SurveyDesign {
        int SurveyDesignId PK
        int SurveyId FK "UX_SurveyDesign_SurveyId"
        int SurveyThemeId FK "nullable"
        bit IsDeleted
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter to the render are shown; the condition, action and effect links to `Question` and `Response` are in the [surveys diagram](surveys-feature.md#relationships-survey-builder).

### Where the Columns Are Described

| Part | Columns |
| --- | --- |
| Survey, questions, layout, field rules, languages | [surveys-feature.md](surveys-feature.md#data-model) |
| Questions and their settings | [questions-feature.md](questions-feature.md#data-model) |
| Options | [responses-feature.md](responses-feature.md#data-model) and [question-responses-feature.md](question-responses-feature.md#data-model) |
| Sections | [sections-feature.md](sections-feature.md#data-model) |
| Validations | [regular-expressions-feature.md](regular-expressions-feature.md#data-model) |
| Design and thank-you page | [survey-design-feature.md](survey-design-feature.md#data-model) |

### Other Features That Use the Render

| Reader | How it uses `ISurveyRenderService.GetAsync` |
| --- | --- |
| Legacy survey entry (`LegacySurveyEntryService`, `SurveyLaunchService`) | Opening a survey from an old link (`POST /survey-launches/legacy`) and reading its form again (`GET .../{launchId}/form`) return the render inside the launch form, without signing in. Saving answers (`PUT .../{launchId}/response`) reads the render again and checks the answers against its questions. See [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md). |

## Endpoints

The route is versioned (`api/v{version}/surveys/{id}/render`) and returns the `Response<T>` envelope. It needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` has the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/render` | View | 200; `[ClientCache]` | 403, 404 |

The response holds:

| Field | Content |
| --- | --- |
| `surveyId`, `name`, `description`, `showSectionsAsSteps`, `showQuestionsSideBySide` | Basic information |
| `questions` | As `GET /surveys/{id}/questions`: layout order with `row`, `sectionId`, `isMandatory`, `settings`, options (`responses`) and `validations`; questions and options carry their `translations` |
| `sections` | `sectionId`, `name`, `description` and `translations` of the sections those questions are in, ordered by ID, whatever department owns them |
| `fieldRules` | The rules that are switched on, each with its `conditions`, `actions`, `branches` (show or hide a section, go to a later section, end the survey with an optional ending) and `effects` (require, enable, disable or fill in a question) |
| `ruleLookups` | The `actions`, `logicalOperators` and `comparisonOperators` codes the rules use |
| `design` | As `GET /surveys/{id}/design`: `isSaved`, theme with every setting, overrides and thank-you page with its translations |
| `languages` | `enableMultiLanguage`, `primaryLanguage` and the survey's name and description `translations` |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

Not exposed: a render of one part only (each part has its own endpoint), and a render for people answering without signing in (the legacy survey entry wraps it in a launch instead).

## Business Rules

### Request Validation

The request has no body and no query parameters; the route constraint is the only input check.

### Order of Checks on a Read

```mermaid
flowchart TD
    A["GET /surveys/{id}/render"] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SUR View?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Department scope resolved<br/>(own + ASM granted)?"}
    D -- no --> R403b[403 Access denied]
    D -- yes --> E{"Survey in a manageable department?"}
    E -- no --> R404[404, same as a missing ID]
    E -- yes --> F{"Survey active<br/>(each composed read)?"}
    F -- no --> R404b[404]
    F -- yes --> G[("Read questions, rules, design,<br/>languages, sections, codes")]
    G --> OK["200 (304 on a matching If-None-Match)"]
```

The reads run one after another, outside a transaction. Each part checks that the survey is still active; a survey deleted between them answers 404, never a half-built render.

### Reads

| Part | Where | Query | Rule |
| --- | --- | --- | --- |
| Scope | Controller → `ISurveyService.IsInDepartmentsAsync` | `Survey` by ID, `DepartmentId IN (...)` | 404 for a survey outside the manageable departments, like a missing one |
| Basic information | `ISurveyService.GetDetailAsync` | `Survey` ⟕ `SurveySubType` ⟕ `Code`, `IsDeleted = 0` | 404 when the survey is missing or deleted |
| Questions | `ISurveyQuestionService.GetAsync` | `SurveyTemplate` by `SurveyId`, `IsDeleted = 0`, ordered by `QuestionOrder`, `SurveyTemplateId`; then `Question` ⟕ `Code`, active `QuestionResponse` ⋈ `Response`, `SurveyTemplateRegularExpression`, `RegularExpression` | As `GET /surveys/{id}/questions`; rows are built from `LayoutRow` ([surveys-feature.md](surveys-feature.md#question-layout)) |
| Field rules | `ISurveyFieldRuleService.GetAsync`, then `IsActive` | `SurveyFieldRule` by `SurveyId`, `IsDeleted = 0`, ordered by name and ID; its conditions, actions, branches and effects; names from `Section`, `Question`, `Response` | Only the rules switched on (`isActive = true`); switched-off rules are left out |
| Design | `ISurveyDesignService.GetAsync` | `SurveyDesign` by `SurveyId`, `IsDeleted = 0`; `SurveyTheme` by ID | The GSS default design (`isSaved: false`) when never saved; the GSS default theme when the theme was deleted, keeping the overrides |
| Languages | `ISurveyLanguageService.GetAsync` | `Survey`; `SurveyDesign`; `Code` when a primary language is set | See [Languages](#languages) |
| Sections | `ISectionRepository.FindByIdsAsync` | `Section` by the questions' distinct `SectionId`s, `IsDeleted = 0`; none when no question has a section | Ordered by `SectionId`; a section of another department is still returned |
| Rule codes | `ISurveyService.GetLookupsAsync` | `Code` ⋈ `CodeGroup` by group name, both `IsDeleted = 0` | Only `actions`, `logicalOperators` and `comparisonOperators` are returned |

The read carries `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every edit of any part. Design images are downloaded separately ([survey-design-feature.md](survey-design-feature.md#endpoints)).

### Languages

| Survey | `enableMultiLanguage` | `primaryLanguage` | `translations` |
| --- | --- | --- | --- |
| Single-language | `false` | `en` | `{}` |
| Multi-language, no primary language | `true` | `en` | Stored name and description translations |
| Multi-language, Gujarati primary | `true` | `gu` | Stored name and description translations |

Questions, options, sections and the thank-you page carry their own `translations`. With `enableMultiLanguage` false the renderer shows no language switch and opens in English.

### What the Renderer Applies

The API returns the rules; the renderer (the UI) applies them to the answers given:

- **Branches.** A hidden section's questions are not asked; a go-to skips the sections between the rule's last condition question and the target; an end stops the survey there and shows the rule's ending, or the survey's thank-you page when it has none. Questions skipped this way are not required.
- **Effects.** A matching rule's `Require` makes a question required. A disabled question (by `Disable` while its rule matches, or `Enable` until it does) cannot be changed and is not checked, but its answer is saved. A `SetValue` fills in the answer when its rule comes to match (never over saved answers being drawn) and puts back the earlier answer when the rule stops matching, unless the person changed it meanwhile.
- **Layout.** `showSectionsAsSteps` shows one section at a time with Back and Next; `showQuestionsSideBySide` puts each question's text beside its answer.
- **Design.** The theme's settings with the overrides on top, turned into CSS ([survey-design-feature.md](survey-design-feature.md#design-settings)).

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controller reuses that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| Get the render | View |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)).

- A survey of another department answers 404, the same as a missing ID, so IDs cannot be probed.
- Sections, questions, options and themes of other departments that the survey uses are returned: the survey's department decides, not theirs.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.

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
    "description": "Weekly",
    "showSectionsAsSteps": false,
    "showQuestionsSideBySide": false,
    "questions": [],
    "sections": [],
    "fieldRules": [],
    "ruleLookups": { "actions": [], "logicalOperators": [], "comparisonOperators": [] },
    "design": { "isSaved": false, "theme": { "name": "GSS default", "version": 1, "tokens": { "...": "every setting" }, "lockedPaths": [] }, "overrides": {}, "thankYou": { "heading": "Thank you", "message": "Your response has been recorded.", "picture": "check", "showClose": true, "translations": {} } },
    "languages": { "enableMultiLanguage": true, "primaryLanguage": "gu", "translations": { "gu": { "name": "સભા રિપોર્ટ", "description": "સાપ્તાહિક" } } }
  }
}
```

A survey of another department:

```http
HTTP/1.1 404 Not Found

{
  "succeeded": false,
  "message": "Survey not found",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 404, "message": "Survey not found" }]
}
```

## Code Map

| Layer | File |
| --- | --- |
| Business | [SurveyRenderService.cs](../../src/GSS.Business/Services/SurveyRenderService.cs), [ISurveyRenderService.cs](../../src/GSS.Business/Services/Interfaces/ISurveyRenderService.cs), [SurveyRenderDto.cs](../../src/GSS.Business/DTOs/SurveyRenderDto.cs) (`SurveyRenderDto`, `SurveyRenderLanguagesDto`, `SurveyRenderSectionDto`, `SurveyRuleLookupsDto`) |
| Api | [SurveyRenderController.cs](../../src/GSS.Api/Controllers/SurveyRenderController.cs) (on `SurveyScopedControllerBase`) |

The composed reads live in their own features: `SurveyService`, `SurveyQuestionService`, `SurveyFieldRuleService`, `SurveyLanguageService` ([surveys-feature.md](surveys-feature.md#code-map)) and `SurveyDesignService` ([survey-design-feature.md](survey-design-feature.md#code-map)). Service registration is in `Business/DependencyInjection.cs`.

## Testing

- Unit, `SurveyRenderServiceTests`: puts together everything the renderer needs (switched-off rules left out, sections of the questions only); a survey without sections reads none; a missing survey and one deleted between the reads are 404; languages open in the Gujarati primary, a single-language survey in English with no translations.
- Unit, `SurveyRenderControllerTests`: without a scope 403; a survey of another department 404 without calling the service; a survey in scope 200.
- Integration (needs SQL Server): `SurveyThemeApiIntegrationTests` reads a render with a design image; `SurveyPublishApiIntegrationTests` reads the field rules' branches and effects back through the render.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Signed-in managers only.** The endpoint needs `SUR` View and the survey's department in scope. People answering without signing in get the same content only inside a legacy survey launch.
- **Not a snapshot.** The reads are not one transaction, so a concurrent edit can mix old and new parts in one answer; the next read is whole again.
- **Many queries.** One render runs about two dozen short reads, `dbo.Survey` alone five times, because each part reuses its own service; none is cached on the server.
- **Drafts render too.** The endpoint does not check that the survey is published; the Preview page relies on that.

## References

- [surveys-feature.md](surveys-feature.md) for questions, layout, field rules and languages
- [survey-design-feature.md](survey-design-feature.md) for the design and its images
- [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md) for the legacy survey entry that wraps the render
- [survey-host-embedding.md](../architecture/survey-host-embedding.md) for embedding in host apps
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
