# Surveys Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships: Survey Builder](#relationships-survey-builder)
  - [Relationships: Karyakar Report and Activity](#relationships-karyakar-report-and-activity)
  - [dbo.Survey Columns](#dbosurvey-columns)
  - [dbo.SurveyTemplate Columns](#dbosurveytemplate-columns)
  - [Field Rule Tables](#field-rule-tables)
  - [Karyakar Report Tables](#karyakar-report-tables)
  - [Other Features That Read the Survey Tables](#other-features-that-read-the-survey-tables)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [Writes and Locking](#writes-and-locking)
  - [Basic Information](#basic-information)
  - [Survey Questions](#survey-questions)
  - [Question Layout](#question-layout)
  - [Field Rules](#field-rules)
  - [Languages](#languages)
  - [Schedule](#schedule)
  - [Owners](#owners)
  - [Coverage](#coverage)
  - [Clone](#clone)
  - [Assignment](#assignment)
  - [MIS Data](#mis-data)
  - [Progress and Publishing](#progress-and-publishing)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

A survey is a questionnaire owned by one department. This feature covers the survey list and the seven wizard steps: basic information, template (questions and layout), field rules, languages, schedule, owners and coverage. It also covers wizard progress, publishing, cloning and assignment. Routes are under `api/v1/surveys`; the Design step is [survey-design-feature.md](survey-design-feature.md).

A client creates an inactive survey and picks existing questions from the question bank. It sets each question's options and arranges the questions one to three per row. It then adds rules that show or hide questions and sections, require, enable, disable or fill in questions, skip to a later section or end the survey. Finally it translates the survey and publishes it. A Karyakar Report survey also gets a schedule, owner roles and coverage first. Every step is saved to the database, so a survey can be left and resumed. From the list, a survey can be cloned, and a published Karyakar Report survey can be assigned to the people holding its owner roles.

The tables come from the production copy in `GSS-002`. Later migrations add columns (`GSS-006` `LayoutRow`, `GSS-009` rule `IsActive`, `GSS-010` `ShowSectionsAsSteps`, `GSS-015` `ShowQuestionsSideBySide`), indexes (`GSS-007`, `GSS-008`) and two tables (`GSS-021` branches, `GSS-022` effects).

## Data Model

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.Survey` | Read and write | Basic information, languages and the published flag (`IsActive`). |
| `dbo.SurveyTemplate` | Read and write | A question on a survey: order, section, row, required flag and remarks. |
| `dbo.SurveyTemplateRegularExpression` | Read and write | A validation of a survey question: the expression and the message shown when an answer fails it. |
| `dbo.SurveyFieldRule`, `dbo.SurveyFieldRuleCondition`, `dbo.SurveyFieldRuleAction` | Read and write | Field rules: conditions, and the show and hide actions the GSS web app that shares this database also applies. |
| `dbo.SurveyFieldRuleBranch` | Read and write | New in `GSS-021`: show, hide, go to a section, end the survey. |
| `dbo.SurveyFieldRuleEffect` | Read and write | New in `GSS-022`: require, enable, disable, set a value. |
| `dbo.SurveySchedule`, `dbo.SurveyOwner`, `dbo.SurveyEntity` | Read and write | The Karyakar Report steps: schedule, owner roles, coverage. |
| `dbo.SurveyAssignment`, `dbo.SurveyAssignmentOwner`, `dbo.SurveyOccurrence` | Read and write (insert only) | Assignment: who reports on which entity, and for which dates. |
| `dbo.SurveyDesign` | Read and write | The Languages step writes the thank-you translations into `ThankYouJson` ([survey-design-feature.md](survey-design-feature.md)). |
| `dbo.SurveyType`, `dbo.SurveySubType` | Read only | The sub-type of a survey must belong to an active survey type of its department. |
| `dbo.Code`, `dbo.CodeGroup` | Read only | Picker values (assignment type, anonymity, language, frequency, owner type, rule action and operators), matched by group name. |
| `dbo.Question`, `dbo.QuestionResponse`, `dbo.Response`, `dbo.QuestionType` | Read only | The question bank and each question's options. |
| `dbo.Section`, `dbo.RegularExpression` | Read only | Sections a question or branch can use; expressions a validation can use. |
| `dbo.SurveyResponse` | Read only | Collected answers: an answered survey cannot be deleted or change anonymity. |

MIS owns departments, divisions, geo levels, entities, roles and positions, so their IDs (`DepartmentId`, `GeoLevelId`, `EntityTypeId`, `EntityId`, `RoleId`, `PositionId`, `PersonId`) have no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

Every delete is soft (`IsDeleted = 1`). The foreign keys are real constraints, but a soft delete never fires them, so the "in use" rules are enforced by the services. Audit columns (`Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy`) are written by the repository base: UTC from the injected `TimeProvider`, and the authenticated user (`pid` claim), never a posted field.

### Relationships: Survey Builder

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Survey : "owns (DepartmentId, no FK)"
    SurveyType ||--o{ SurveySubType : "FK_SurveySubType_SurveyType"
    SurveySubType ||--o{ Survey : "FK_Survey_SurveySubType"
    CodeGroup ||--o{ Code : "FK_Code_CodeGroup"
    Code |o--o{ Survey : "assignment type, anonymity, language (no FK)"
    Survey ||--o{ SurveyTemplate : "FK_SurveyTemplate_Survey"
    Question ||--o{ SurveyTemplate : "FK_SurveyTemplate_Question"
    Section |o--o{ SurveyTemplate : "FK_SurveyTemplate_Section"
    SurveyTemplate ||--o{ SurveyTemplateRegularExpression : "FK_SurveyTemplateRegularExpression_SurveyTemplate"
    RegularExpression ||--o{ SurveyTemplateRegularExpression : "FK_SurveyTemplateRegularExpression_RegularExpression"
    Survey ||--o{ SurveyFieldRule : "FK_SurveyFieldRule_Survey"
    SurveyFieldRule ||--o{ SurveyFieldRuleCondition : "FK_SurveyFieldRuleCondition_SurveyFieldRule"
    SurveyFieldRule ||--o{ SurveyFieldRuleAction : "FK_SurveyFieldRuleAction_SurveyFieldRule"
    SurveyFieldRule ||--o{ SurveyFieldRuleBranch : "FK_SurveyFieldRuleBranch_SurveyFieldRule"
    SurveyFieldRule ||--o{ SurveyFieldRuleEffect : "FK_SurveyFieldRuleEffect_SurveyFieldRule"
    Question ||--o{ SurveyFieldRuleCondition : "FK_SurveyFieldRuleCondition_Question"
    Response |o--o{ SurveyFieldRuleCondition : "FK_SurveyFieldRuleCondition_Response"
    Question ||--o{ SurveyFieldRuleAction : "FK_SurveyFieldRuleAction_Question"
    Section |o--o{ SurveyFieldRuleBranch : "FK_SurveyFieldRuleBranch_Section"
    Question ||--o{ SurveyFieldRuleEffect : "FK_SurveyFieldRuleEffect_Question"
    Response |o--o{ SurveyFieldRuleEffect : "FK_SurveyFieldRuleEffect_Response"
    Survey ||--o{ SurveyDesign : "FK_SurveyDesign_Survey"

    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int SurveySubTypeId FK "IX_Survey_SurveySubTypeId"
        int DepartmentId "MIS department, no index"
        bit IsActive "published"
        nvarchar_max LanguageMetadata "translations JSON"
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
    SurveyTemplateRegularExpression {
        int SurveyTemplateRegularExpressionId PK
        int SurveyTemplateId FK "IX_SurveyTemplateRegularExpression_SurveyTemplateId"
        int RegularExpressionId FK "IX_SurveyTemplateRegularExpression_RegularExpressionId"
        nvarchar_500 ValidationMessage
        bit IsDeleted
    }
    SurveyFieldRule {
        int SurveyFieldRuleId PK
        int SurveyId FK "IX_SurveyFieldRule_SurveyId"
        varchar_50 Name
        int LogicalOperatorId "Code, no FK"
        bit IsActive "default 1 (GSS-009)"
        bit IsDeleted
    }
    SurveyFieldRuleCondition {
        int SurveyFieldRuleConditionId PK
        int QuestionId FK
        int ComparisonOperatorId "Code, no FK"
        int ResponseId FK "nullable"
        varchar_500 ResponseValue "nullable"
    }
    SurveyFieldRuleAction {
        int SurveyFieldRuleActionId PK
        int QuestionId FK
        int ActionId "Code, no FK"
    }
    SurveyFieldRuleBranch {
        int SurveyFieldRuleBranchId PK
        varchar_20 BranchType "check constraint"
        int SectionId FK "nullable"
        nvarchar_max EndingJson "nullable, ISJSON"
    }
    SurveyFieldRuleEffect {
        int SurveyFieldRuleEffectId PK
        varchar_20 EffectType "check constraint"
        int QuestionId FK
        int ResponseId FK "nullable"
        nvarchar_500 Value "nullable"
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the columns that matter to surveys are shown; [questions-feature.md](questions-feature.md), [sections-feature.md](sections-feature.md), [regular-expressions-feature.md](regular-expressions-feature.md) and [responses-feature.md](responses-feature.md) describe the bank tables.

- A survey question names a question of the survey's department, and a section of that department or none.
- `Code` IDs (`SurveyAssignmentTypeId`, `SurveyAnonymousTypeId`, `PrimaryLanguageId`, `LogicalOperatorId`, `ComparisonOperatorId`, `ActionId`) have no foreign key: the services check the code's group by name.
- Every rule child table has an index on its rule and on each referenced question, response or section (`IX_SurveyFieldRule*_...`).

### Relationships: Karyakar Report and Activity

```mermaid
erDiagram
    Survey ||--o{ SurveySchedule : "FK_SurveySchedule_Survey"
    Survey ||--o{ SurveyOwner : "FK_SurveyOwner_Survey"
    Survey ||--o{ SurveyEntity : "FK_SurveyEntity_Survey"
    Survey ||--o{ SurveyAssignment : "FK_SurveyAssignment_Survey"
    SurveyAssignment ||--o{ SurveyAssignmentOwner : "FK_SurveyAssignmentOwner_SurveyAssignment"
    SurveyAssignment ||--o{ SurveyOccurrence : "FK_SurveyOccurrence_SurveyAssignment"
    Survey ||--o{ SurveyResponse : "FK_SurveyResponse_Survey"
    SurveyOccurrence |o--o{ SurveyResponse : "FK_SurveyResponse_SurveyOccurrence"

    SurveySchedule {
        int SurveyScheduleId PK
        int SurveyId FK "IX_SurveySchedule_SurveyId (GSS-007)"
        int GeoLevelId "MIS"
        date StartDate
        date EndDate
        int SurveyFrequencyTypeId "Code, no FK"
        bit AllowOnDemandSurveyCreation
    }
    SurveyOwner {
        int SurveyOwnerId PK
        int SurveyId FK "IX_SurveyOwner_SurveyId (GSS-007)"
        int SurveyOwnerTypeId "Code: Primary or Secondary"
        int RoleId "MIS role"
    }
    SurveyEntity {
        int SurveyEntityId PK
        int SurveyId FK "IX_SurveyEntity_SurveyId (GSS-007)"
        int GeoLevelId "MIS"
        int EntityTypeId "MIS, null = every type"
        int EntityId "MIS, null = every entity"
    }
    SurveyAssignment {
        int SurveyAssignmentId PK
        int SurveyId FK "IX_SurveyAssignment_SurveyId (GSS-008)"
        int GeoLevelId "MIS"
        int EntityId "MIS"
        int SurveyOwnerTypeId "Code"
        int PositionId "MIS"
        int PersonId "MIS, null = vacant"
    }
    SurveyAssignmentOwner {
        int SurveyAssignmentOwnerId PK
        int SurveyAssignmentId FK "IX_SurveyAssignmentOwner_SurveyAssignmentId (GSS-008)"
        int SurveyOwnerTypeId "Code"
        int PositionId "MIS"
        int PersonId "MIS, nullable"
    }
    SurveyOccurrence {
        int SurveyOccurrenceId PK
        int SurveyAssignmentId FK "IX_SurveyOccurrence_SurveyAssignmentId (GSS-008)"
        date SurveyEndDate
        date SurveyDueDate
        datetime SurveySubmittedDate "survey-taking app"
    }
    SurveyResponse {
        int SurveyResponseId PK
        int SurveyId FK "IX_SurveyResponse_SurveyId_IsDeleted"
        int SurveyOccurrenceId FK "nullable"
        bit IsDeleted
    }
```

A non-deleted `SurveyAssignment` row makes a survey **assigned**, and a non-deleted `SurveyResponse` row makes it **answered** (`SurveyRepository.GetActivityAsync`). Both limit what can change; see [Basic Information](#basic-information).

### dbo.Survey Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyId` | `int identity` | Primary key (`PK_Survey`). |
| `Name` | `nvarchar(250)` not null | Required. Not unique. |
| `Description` | `nvarchar(512)` not null | Required. |
| `SurveySubTypeId` | `int` not null | `FK_Survey_SurveySubType`; indexed (`IX_Survey_SurveySubTypeId`). |
| `DepartmentId` | `int` not null | Owning MIS department; no foreign key and no index. |
| `SurveyAssignmentTypeId` | `int` not null | Code of group `SurveyAssignmentTypeId`. `Karyakar Report` adds the schedule, owner and coverage steps. |
| `SurveyAnonymousTypeId` | `int` not null | Code of group `SurveyAnonymousTypeId`. |
| `IsActive` | `bit` not null | Published. 0 for a new survey; written only by publish and unpublish. |
| `EnableMultiLanguage` | `bit` not null, default 0 | Written only by the Languages step. |
| `PrimaryLanguageId` | `int` null | Code of group `PrimaryLanguageId`; null when multi-language is off. |
| `LanguageMetadata` | `nvarchar(max)` null | Translations as JSON (see [Languages](#languages)). |
| `AllowDeletedQuestionResponseInDataDump` | `bit` not null, default 0 | Keep answers to removed questions in data dumps. Stored and returned; no query of this API, and no procedure from `GSS-003`/`GSS-004`, reads it. |
| `ShowSectionsAsSteps` | `bit` not null, default 0 (`GSS-010`) | 1 shows one section at a time with Back (from the second section) and Next; 0 every section on one page. |
| `ShowQuestionsSideBySide` | `bit` not null, default 0 (`GSS-015`) | 1 shows every question's text beside its answer, 0 above it. One survey-wide setting, never per question. |
| `IsDeleted` | `bit` not null | Soft delete flag. |
| `Created`, `LastUpdated` | `datetime` not null | UTC from the repository base. `LastUpdated` is returned as `lastUpdated`. |
| `CreatedBy`, `LastUpdatedBy` | `int` not null | The authenticated user. |

`Survey` maps `Id => SurveyId`. Batch columns declare `NVARCHAR(250)` for `Name`, `NVARCHAR(512)` for `Description` and `NVARCHAR(MAX)` for `LanguageMetadata`. The new columns have defaults, so the GSS web app that shares this database, and old pods during a rolling deploy, can still insert without them.

### dbo.SurveyTemplate Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyTemplateId` | `int identity` | Primary key; the `surveyTemplateId` of the question routes. |
| `SurveyId`, `QuestionId` | `int` not null | Foreign keys, each indexed. A question is on a survey at most once (checked by the service, under the survey lock). |
| `IsMandatory` | `bit` not null | Required answer. |
| `IsConditional` | `bit` not null | Never written by this API: inserts store 0 (production data holds 0 everywhere). |
| `QuestionOrder` | `int` not null | 1, 2, 3... across the survey, left before right within a row. |
| `Remarks` | `varchar(250)` null | Code page 1252 only, because the column is `varchar`. |
| `SectionId` | `int` null | `FK_SurveyTemplate_Section`; null means no section. |
| `LayoutRow` | `int` null (`GSS-006`) | The row number of a question in a row of two or three; null for a row of its own (all legacy data). |
| `IsDeleted` and audit columns | | As on `Survey`. |

### Field Rule Tables

| Table | Columns that matter |
| --- | --- |
| `SurveyFieldRule` | `Name varchar(50)`, `LogicalOperatorId` (match any or all), `IsActive bit NOT NULL DEFAULT 1` (`GSS-009`) switches a rule off. |
| `SurveyFieldRuleCondition` | `QuestionId`, `ComparisonOperatorId`, and `ResponseId` (a question with responses) or `ResponseValue varchar(500)` (any other). |
| `SurveyFieldRuleAction` | `QuestionId`, `ActionId` (show or hide, a code). |
| `SurveyFieldRuleBranch` | `BranchType varchar(20)` (`ShowSection`, `HideSection`, `GoToSection`, `EndSurvey`; `CK_SurveyFieldRuleBranch_BranchType`), `SectionId int NULL` (null only for `EndSurvey`), `EndingJson nvarchar(max) NULL` (`ISJSON`, only for `EndSurvey`); `CK_SurveyFieldRuleBranch_Target` ties them together. Audit columns are `datetime2(3)`. |
| `SurveyFieldRuleEffect` | `EffectType varchar(20)` (`Require`, `Enable`, `Disable`, `SetValue`; `CK_SurveyFieldRuleEffect_EffectType`), `QuestionId`, `ResponseId int NULL`, `Value nvarchar(500) NULL`: a `SetValue` has exactly one of the two, the others neither (`CK_SurveyFieldRuleEffect_Value`). Audit columns are `datetime2(3)`. |

`Name` and `ResponseValue` are `varchar`, so they accept only code page 1252 characters. The GSS web app that shares this database never reads branches or effects.

### Karyakar Report Tables

| Table | Columns that matter |
| --- | --- |
| `SurveySchedule` | `GeoLevelId`, `StartDate` and `EndDate` (`date`), `SurveyFrequencyTypeId` (a code), `AllowOnDemandSurveyCreation`. One per survey. |
| `SurveyOwner` | `SurveyOwnerTypeId` (`Primary` or `Secondary`, codes of group `SurveyOwnerTypeId`) and `RoleId` (MIS). |
| `SurveyEntity` | A coverage row: `GeoLevelId`, `EntityTypeId` and `EntityId` (MIS IDs; null means every one). |
| `SurveyAssignment` | One per survey, entity, primary owner position and person (`PersonId` null for a vacant position). |
| `SurveyAssignmentOwner` | A secondary owner of an assignment: position and person. |
| `SurveyOccurrence` | A date an assignment reports on: `SurveyEndDate` and `SurveyDueDate` (`date`). `SurveySubmittedDate` belongs to the survey-taking app. |

### Other Features That Read the Survey Tables

| Reader | What it reads |
| --- | --- |
| Sections, questions, regular expressions, responses | Their move and delete guards join `SurveyTemplate` (and `SurveyTemplateRegularExpression`) to `Survey` with `IsDeleted = 0`, so only non-deleted surveys protect a bank item. |
| Survey types and sub-types | Their delete guards count non-deleted surveys of a sub-type. |
| Design ([survey-design-feature.md](survey-design-feature.md)) | `SurveyDesign` of a non-deleted survey; the themes a survey uses. |
| Render, launch, results, responses and exports | The survey, its questions in layout order, options, rules, branches and effects ([survey-render-feature.md](survey-render-feature.md), [survey-results-feature.md](survey-results-feature.md), [survey-responses-feature.md](survey-responses-feature.md), [survey-response-export-feature.md](survey-response-export-feature.md)). |
| The GSS web app that shares this database | Its own builder and answer form, and the data and data-dump procedures from `GSS-004` (`SurveyData`, `SurveyDataDump`, `SurveyDataAnalysis`, `SurveyPersonDataDump`, `KaryakarReportDataDump`). It does not take the survey lock and never reads `LayoutRow`, rule `IsActive`, branches or effects. |

## Endpoints

All routes are versioned (`api/v{version}/surveys`) and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown (module `SUR` unless another code is named). Every ID in a route has the constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | Permission | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys` | View | 200, ordered by name then ID (`[]` if none); `[ClientCache]` | 403 |
| `GET /surveys/lookups` | View | 200, picker values; `[ClientCache]` | 403 |
| `GET /surveys/{id}` | View | 200 with `surveyTypeId`, `surveySubTypeName` and `assignmentTypeName`; `[ClientCache]` | 403, 404 |
| `POST /surveys` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404 |
| `PUT /surveys/{id}` | Update | 204; null fields keep their value | 400, 403, 404, 409 |
| `GET /surveys/{id}/activity` | View | 200 `{ isAssigned, hasAnswers }`; `[ClientCache]` | 403, 404 |
| `DELETE /surveys/{id}` | Delete | 204 (also when already deleted) | 403, 404, 409 |
| `POST /surveys/{id}/clone` | `SURCLON` Access | 201, the new survey, with `Location`; `[Idempotent]` | 400, 403, 404 |
| `GET /surveys/{id}/available-questions` | View | 200, question bank; `[ClientCache]` | 403, 404 |
| `GET /surveys/{id}/questions` | View | 200, layout order with `row`; `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/questions` | Update | 201, the added questions; `[Idempotent]` | 400, 403, 404, 409 |
| `PUT /surveys/{id}/questions/{surveyTemplateId}` | Update | 204 | 400, 403, 404, 409 |
| `DELETE /surveys/{id}/questions/{surveyTemplateId}` | Update | 204 (also when already removed) | 403, 404, 409 |
| `PUT /surveys/{id}/layout` | Update | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/rules` | View | 200, by name (`[]` if none); `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/rules` | Update | 201, the rule; `Location` is the rule list; `[Idempotent]` | 400, 403, 404 |
| `PUT /surveys/{id}/rules/{ruleId}` | Update | 204 | 400, 403, 404 |
| `POST /surveys/{id}/rules/{ruleId}/enable` | Update | 204 (also when already on) | 403, 404 |
| `POST /surveys/{id}/rules/{ruleId}/disable` | Update | 204 (also when already off) | 403, 404 |
| `DELETE /surveys/{id}/rules/{ruleId}` | Update | 204 (also when already deleted) | 403, 404 |
| `GET /surveys/{id}/languages` | View | 200; `[ClientCache]` | 403, 404 |
| `PUT /surveys/{id}/languages` | Update | 204 | 400, 403, 404 |
| `GET /surveys/{id}/schedule` | View | 200, `schedule` (null when none) and `geoLevels`; `[ClientCache]` | 403, 404 |
| `PUT /surveys/{id}/schedule` | Update | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/owners` | View | 200; `[ClientCache]` | 400, 403, 404 |
| `PUT /surveys/{id}/owners` | Update | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/coverage` | View | 200, rows with names; `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/coverage/options` | View | 200, picker lists; reads only | 400, 403, 404, 409 |
| `POST /surveys/{id}/coverage` | Update | 200, `added` and `skipped` | 400, 403, 404, 409 |
| `DELETE /surveys/{id}/coverage/{surveyEntityId}` | Update | 204 (also when already deleted) | 403, 404, 409 |
| `GET /surveys/{id}/progress` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /surveys/{id}/publish` | Update | 204 (also when already published) | 403, 404, 409 |
| `POST /surveys/{id}/unpublish` | Update | 204 (also when not published) | 403, 404 |
| `GET /surveys/{id}/assignment/periods` | `SURASG` Access | 200, months and dates; `[ClientCache]` | 400, 403, 404, 409 |
| `POST /surveys/{id}/assignment/preview` | `SURASG` Access | 200, what would be added; writes nothing | 400, 403, 404, 409 |
| `POST /surveys/{id}/assignment` | `SURASG` Access | 200, what was added | 400, 403, 404, 409 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md). A `[Idempotent]` POST can also answer 409 (the same key still running) and 422 (the same key with another body).

Not exposed: PATCH, batch create/update/delete and paging; `ISurveyService` still inherits them from `IEntityService`, and the hooks below run on those paths too. The lists are not paged.

The coverage, coverage-options, preview and assignment POSTs are not `[Idempotent]`: they call MIS, which may not run inside the idempotency transaction, and the writes skip rows that already exist, so a retry is harmless.

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per broken rule, written `"{Field}: {message}"`. Every string of the request arrives trimmed ([validation-filter.md](../architecture/validation-filter.md)).

**Basic information** (`CreateSurveyDtoValidator`, `UpdateSurveyDtoValidator`):

| Field | Create | Update |
| --- | --- | --- |
| `name` | Required ("Name is required."), at most 250 characters | Checked only when sent: not blank ("Name cannot be empty or whitespace if provided."), at most 250 |
| `description` | Required ("Description is required."), at most 512 characters | Checked only when sent: not blank, at most 512 |
| `departmentId` | Greater than 0 ("Department is required.") | Checked only when sent: greater than 0 ("Department must be a valid ID.") |
| `surveySubTypeId` | Greater than 0 ("Survey sub-type is required.") | Checked only when sent: greater than 0 |
| `surveyAssignmentTypeId` | Greater than 0 ("Assignment type is required.") | Checked only when sent: greater than 0 |
| `surveyAnonymousTypeId` | Greater than 0 ("Anonymity is required.") | Checked only when sent: greater than 0 |
| `allowDeletedQuestionResponseInDataDump`, `showSectionsAsSteps`, `showQuestionsSideBySide` | Optional booleans, default false | Optional; null keeps the stored value |

**Questions and layout**:

| Request | Rules |
| --- | --- |
| Add Questions (`AddSurveyQuestionsDtoValidator`) | `questionIds`: 1 to 1000 ("At least one question is required."), positive, distinct ("A question can be added only once."). `sectionId`: positive when sent. |
| Question settings (`UpdateSurveyQuestionDtoValidator`) | `isMandatory` required. `remarks`: at most 250, code page 1252 only ("Remarks can use only English and Western European characters."). `validations` required, `[]` for none ("Validations is required; send an empty list for none."), no nulls, each expression once; each with `regularExpressionId` > 0 and a `validationMessage` of 1 to 500 characters. |
| Layout (`SurveyLayoutDtoValidator`) | `rows` required, no null row; each row has 1 to 3 positive `surveyTemplateIds` ("A row holds one to 3 questions.") and a positive `sectionId` when sent. |

**Field rules** (`SaveSurveyFieldRuleDtoValidator`, `SurveyRuleEndingValidator`):

| Field | Rules |
| --- | --- |
| `name` | Required, at most 50, code page 1252 only. |
| `logicalOperatorId` | Greater than 0. |
| `conditions` | 1 to 1000, no nulls; each with `questionId` and `comparisonOperatorId` > 0, `responseId` > 0 when sent, `responseValue` at most 500 and code page 1252 only. |
| `actions` | Required (may be empty); at most 1000, no nulls; each with `questionId` and `actionId` > 0. A rule needs at least one action, branch or effect ("At least one action is required."). |
| `branches` | Optional, at most 1000, no nulls. `type` is one of the four branch types; `sectionId` required for all but `EndSurvey`, which takes none ("Ending the survey takes no section."); only `EndSurvey` takes an `ending` ("Only ending the survey takes an ending page."). |
| `ending` | `heading` required, at most 120; `message` at most 1000 (may be empty); `translations` as for the thank-you page. |
| `effects` | Optional, at most 1000, no nulls. `type` is one of the four effect types; `questionId` > 0; `value` at most 500. A `SetValue` takes either a `responseId` or a `value` ("Setting a value takes either a response or a value."); the others take neither ("Only setting a value takes a response or a value."). |

**Other steps**:

| Request | Rules |
| --- | --- |
| Languages (`UpdateSurveyLanguagesDtoValidator`) | `enableMultiLanguage` required. When true: `primaryLanguageId` required and > 0, `translations` required (`{}` for none) and checked by `SurveyTranslationsValidator`, `thankYouTranslations` checked by `SurveyThankYouTranslationsValidator` when sent. Translation errors name the language, for example `Translations[gu].Description: Translation description is required.` |
| Schedule (`SaveSurveyScheduleDtoValidator`) | `geoLevelId` and `surveyFrequencyTypeId` > 0; `startDate` and `endDate` required; `startDate` not before 1900-01-01 (a year typed short) and before `endDate`. |
| Owners (`SaveSurveyOwnersDtoValidator`) | `primaryRoleId` > 0; `secondaryRoleIds` 1 to 999, positive, distinct, without the primary ("The primary owner cannot also be a secondary owner."). |
| Coverage and options (`SurveyCoverageSelectionDtoValidator`) | `regionIds`, `centerTypeIds`, `centerIds`, `zoneIds`: each optional, at most 1000, positive and distinct. |
| Clone (`CloneSurveyDtoValidator`) | `name` required, at most 250. |
| Assignment (`SurveyAssignmentRequestDtoValidator`) | `periods`: 1 to 1000 ("Pick at least one period."), each `yyyy-MM` ("Periods must be months written yyyy-MM."), distinct. |

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SUR / SURCLON / SURASG access?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Idempotency-Key ([Idempotent] POSTs only)<br/>well-formed, not in progress, same body?"}
    D -- bad key --> R400a[400]
    D -- in progress --> R409a[409]
    D -- other body --> R422[422]
    D -- stored response --> REPLAY[Replay stored 201]
    D -- new key or none --> E{Body passes validator?}
    E -- no --> R400b[400 field errors]
    E -- yes --> F{"Department scope resolved<br/>(own + ASM granted)?"}
    F -- no --> R403b[403 Access denied]
    F -- yes --> G{"Survey {id} in a manageable department?<br/>Target departmentId (POST, PUT) a manageable one?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> M{"Karyakar Report step or assignment:<br/>MIS read (before any transaction)"}
    M --> T["Transaction: lock the Survey row<br/>(UPDLOCK, ROWLOCK)"]
    T --> L{Survey still active?}
    L -- no --> R404b[404]
    L -- yes --> H{"Step rules"}
    H -- invalid --> R400c[400]
    H -- conflict --> R409b[409]
    H -- ok --> I[("Write, commit")]
    I --> OK[200 / 201 / 204]
```

The department check (`SurveyRepository.IsInDepartmentsAsync`) does not look at `IsDeleted`: a deleted survey of the caller's department passes it, and the next step answers. Its reads and writes are 404, and a repeated `DELETE` is 204. Create has no survey to lock; it checks the target department and the service rules only.

### Writes and Locking

Each write changes only its own columns (plus the audit columns). It never puts back an older value of the rest, including a change the GSS web app that shares this database made meanwhile:

| Write | Columns |
| --- | --- |
| Basic information | `Survey`: name, description, sub-type, department, assignment type, anonymity, data-dump flag, `ShowSectionsAsSteps`, `ShowQuestionsSideBySide` (never `IsActive` or the language columns) |
| Question settings | `SurveyTemplate`: `IsMandatory`, `Remarks` |
| Adding questions (rows moved down) | `SurveyTemplate`: `QuestionOrder` |
| Layout | `SurveyTemplate`: `QuestionOrder`, `SectionId`, `LayoutRow` |
| Languages | `Survey`: `EnableMultiLanguage`, `PrimaryLanguageId`, `LanguageMetadata`; `SurveyDesign`: the `translations` of `ThankYouJson` |
| Publish, unpublish | `Survey`: `IsActive` |
| Rule switch | `SurveyFieldRule`: `IsActive` |
| Schedule | `SurveySchedule`: every column of the survey's one schedule |
| Owners, coverage | Rows are added and soft-deleted, never rewritten |
| Clone, assignment | Rows are only added |

Each write to a survey's basic information, questions, rules, languages, schedule, owners, coverage, assignments or active state runs in one transaction. The transaction first takes an update lock on the `Survey` row (`SurveyRepository.LockAsync`: `UPDLOCK, ROWLOCK`, active rows only), so two writers of one survey run one after the other. A clone locks its source. The lock is held until commit; with `READ_COMMITTED_SNAPSHOT` on, readers are never blocked.

### Basic Information

Enforced by `SurveyService` through the `EntityServiceBase` hooks, so a future batch endpoint inherits them.

**Create** (`POST /surveys`):

| Check | Where | Result |
| --- | --- | --- |
| Body valid | `CreateSurveyDtoValidator` | 400 |
| `departmentId` is a manageable department | Controller, against the scope | 404 "Department not found" |
| The sub-type is active and belongs to an active survey type of that department | `ValidateCreateAsync` → `FindActiveSubTypeOwnersAsync` | 400 "Survey sub-type {id} does not exist in department {departmentId}." |
| The assignment type and anonymity are active codes of `SurveyAssignmentTypeId` and `SurveyAnonymousTypeId` | `ValidateCreateAsync` → `GetCodesAsync` | 400 "Assignment type {id} does not exist." / "Anonymity option {id} does not exist." |

`OnCreating` makes the survey inactive and single-language (`IsActive = 0`, `EnableMultiLanguage = 0`, `PrimaryLanguageId = null`); the request cannot set them. Names are not unique. The answer is 201 "Survey created successfully" with the new survey.

**Update** (`PUT /surveys/{id}`): any subset of the fields; null or omitted keeps the current value.

| Check | Where | Result |
| --- | --- | --- |
| Body valid (sent fields only) | `UpdateSurveyDtoValidator` | 400 |
| The survey is in a manageable department; a new `departmentId` is a manageable one | Controller | 404 |
| The survey is active (locked first) | `UpdateBasicInfoAsync` → `LockAsync` | 404 |
| **Department move**: the survey has no active questions | `ValidateUpdateAsync` → `FindIdsWithActiveQuestionsAsync` | 409 "A Survey with questions can't move to another Department." |
| **Department move**: the survey has no coverage rows | `ValidateUpdateAsync` → `FindIdsWithCoverageAsync` | 409 "Remove the survey's coverage before changing the Department." |
| **Assignment type change**: the survey is neither assigned nor answered | `ValidateUpdateAsync` → `GetActivityAsync` | 409 "The assignment type of an assigned or answered Survey can't be changed." |
| **Anonymity change**: the survey is not answered | as above | 409 "The anonymity of a Survey with collected answers can't be changed." |
| A new or changed sub-type (or any sub-type after a move), assignment type or anonymity is valid | `CheckReferencesAsync` | 400, as on create |
| The row was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | 404 |

- Questions belong to a department, and coverage names places of the department's division, so a survey with either cannot move.
- Assignments, schedule and owners follow the assignment type; each collected answer was given named or anonymously under the setting of its time.
- Sending the stored value is not a change, and a referenced value is checked only when new or changed, so a legacy survey with retired values stays editable.
- The update never changes `IsActive` or the language columns.

**Delete** (`DELETE /surveys/{id}`), locked first; the first failing check answers:

| Check | Where | Result |
| --- | --- | --- |
| The survey is in a manageable department (deleted ones included) | Controller → `IsInDepartmentsAsync` | 404 |
| No collected answers | `ValidateDeleteAsync` → `GetActivityAsync` | 409 "Surveys with collected answers can't be deleted." |
| Not assigned | as above | 409 "Assigned Surveys can't be deleted." |
| Not published | `IsActive` of the loaded row | 409 "Unpublish the Survey before deleting it." |

Delete soft-deletes the survey row only (`IsDeleted`, `LastUpdated`, `LastUpdatedBy`); its questions, rules and Karyakar Report rows stay active (see [Known Limits](#known-limits)). An already deleted survey answers 204. The data exports refuse a deleted survey, and deleting would free the questions and responses the survey keeps; that is why answered, assigned and published surveys are refused.

**Reads**:

| Endpoint | Rule |
| --- | --- |
| `GET /surveys` | Active surveys of the manageable departments, with sub-type name, survey type and assignment type name, ordered by `Name` then `SurveyId`. An empty department list returns `[]` without a query. |
| `GET /surveys/{id}` | 404 unless the survey is active and in a manageable department. |
| `GET /surveys/lookups` | Active codes of the groups `SurveyAssignmentTypeId`, `SurveyAnonymousTypeId`, `PrimaryLanguageId`, `SurveyFrequencyTypeId`, `SurveyOwnerTypeId`, `ActionId`, `LogicalOperatorId` and `ComparisonOperatorId`, by `DisplayOrder` then ID. |
| `GET /surveys/{id}/activity` | `isAssigned` and `hasAnswers`, so a client can lock what cannot change. |

### Survey Questions

Enforced in `SurveyQuestionService`, under the survey lock.

**Add** (`POST .../questions`):

| Check | Result |
| --- | --- |
| The survey is active | 404 |
| The survey keeps at most 1000 questions | 400 "A Survey can have at most 1000 questions." |
| Every question is an active question of the survey's department | 400 "Questions {ids} do not exist in the Survey's Department." |
| No question is already on the survey | 409 "Questions {ids} are already on the Survey." |
| `sectionId`, when sent, is an active section of the department | 400 "Section {id} does not exist in the Survey's Department." |

The questions are placed in the given order, optional, one per row, after the last question of the chosen section (at the end when it has none); the questions below move down. A row that moved in between answers 409 "The survey's questions changed. Reload and try again."

**Settings** (`PUT .../questions/{surveyTemplateId}`) replaces `isMandatory`, `remarks` and the validations:

| Check | Result |
| --- | --- |
| The survey is active and the survey question belongs to it | 404 |
| A newly used expression is on a `Text Box` or `Text Area (Multiline Text Box)` question | 400 "Only a text question takes validations." |
| A newly used expression is active | 400 "Regular Expressions {ids} do not exist." |
| The validations were not changed meanwhile | 409 "The question's validations changed. Reload and try again." |

A kept expression is not checked again: an existing link to a deleted expression, or on another question type, can stay.

**Remove** (`DELETE .../questions/{surveyTemplateId}`):

| Check | Result |
| --- | --- |
| The survey is active; the survey question belongs to it | 404 (204 when it was already removed from this survey) |
| No field rule of the survey uses the question | 409 "The question is used by field rules: {names}." |

Removing soft-deletes the survey question and its validations.

### Question Layout

`PUT /surveys/{id}/layout` sends every row of the survey, first to last. A row has one to three `surveyTemplateIds` and an optional `sectionId`.

- The layout names each current question exactly once, else 409 "The survey's questions changed. Reload and try again.": the survey changed since it was loaded.
- The rows of a section, including "no section", follow each other (400 "The rows of a section must follow each other."). A section the stored order already splits may stay split, but not into more parts: the GSS web app that shares this database orders without regard to sections.
- A section is an active section of the department, or the one the question already has (400 "Section {id} does not exist in the survey's department.").

Saved as `QuestionOrder` (1, 2, 3... across the survey, left before right), `SectionId`, and `LayoutRow`: the row number for every question of a row of two or three, null otherwise. Only changed rows are written.

Read rule: rows are ordered by `QuestionOrder`, then `SurveyTemplateId`. Consecutive questions share a row, up to three, when they have the same non-null `LayoutRow` and the same section; anything else is its own row. Legacy data (no `LayoutRow`) therefore reads as one question per row. An order change or insert made by the GSS web app that shares this database cannot produce a row wider than three.

Sections have no stored order: a section appears where its first question is. The client does the rest of the layout:

- one question per row on phones;
- `ShowQuestionsSideBySide`, which puts every question's text beside its answer for the whole survey and is stacked on narrow screens;
- `ShowSectionsAsSteps`, where each section (the questions without one form their own) is a step in the order the sections appear, shown one at a time with Back and Next. GSS UI shows no Back on the first step.

### Field Rules

A rule has:

- a name (50) and a logical operator (match any or all);
- conditions: `questionId`, `comparisonOperatorId`, and `responseId` or `responseValue` up to 500;
- actions: `questionId`, `actionId`;
- branches ([below](#branches-logic-and-branching)) and effects ([below](#effects-require-enable-disable-set-value)).

It has 1 to 1000 conditions and up to 1000 each of actions, branches and effects, with at least one action, branch or effect. `POST` and `PUT` send the whole rule, and every rule write locks the survey. A rule of another survey answers 404.

A requested row equal in every value to a stored row of the rule (a blank and a missing `responseValue` are equal) is **unchanged**: the stored row keeps its ID and is not checked, so legacy rules stay editable. Each stored row matches one requested row. Unmatched stored rows are soft-deleted, and unmatched requested rows are new. A new row that breaks one of these answers 400:

- The question is on the survey.
- The comparison operator or action is an active code of its group. The logical operator is checked when new or changed.
- A `Multiple CheckBox` question allows `Contains` and `Not Contains`; other types allow `Equal` and `Not Equal`.
- A question with responses needs one of its `responseId`s and no value; other questions need only a `responseValue`.
- A question has one action in a rule, and is not both a condition and an action of it.

Deleting a rule soft-deletes its conditions, actions, branches and effects. A save that changes nothing writes nothing.

#### Branches (logic and branching)

Besides question actions, a rule can have `branches` (0 to 1000): `{ type, sectionId, ending }`.

| `type` | `sectionId` | What the renderer does while the rule matches |
| --- | --- | --- |
| `ShowSection` | Required | Shows the section, which is hidden until one of the rules showing it matches |
| `HideSection` | Required | Hides the section; a hide wins over a show |
| `GoToSection` | Required | After the rule is decided, goes on at the section, skipping the sections between |
| `EndSurvey` | None | After the rule is decided, ends the survey: the sections after are skipped and Save submits. `ending` (optional) is the page shown instead of the thank-you page: `heading` (required, 120), `message` (1000, may be empty) and `translations` (only `gu`, heading required), the thank-you page's limits; its picture and Close button are the thank-you page's |

A go-to or end is decided at the last stretch of the layout that holds one of the rule's condition questions. A stretch is a run of consecutive questions of one section, in question order. The decision uses the answers in the sections reached so far, and the first matching rule there, by name, wins. A go-to continues at the section's first stretch after that one. Sections left out (hidden, skipped or after an end) are neither shown nor checked; their answers stay, like those of a hidden question.

`branches` follows the row rules above: a branch equal to a stored one (type, section and ending) is unchanged and not checked; the others are replaced. A new branch that breaks one of these answers 400:

- The section has a question on the survey.
- A section has one branch in a rule, and a rule has at most one `GoToSection` or `EndSurvey`.
- A shown or hidden section holds none of the rule's condition questions (an answer could hide the question that decides it).
- A go-to section has a stretch after the rule's condition questions, so a survey only moves forward. This is checked again for stored go-tos whenever a condition changes.

`branches` left out (`null`) keeps the stored ones, so a client that knows no branches does not delete them; `[]` removes them. Moving questions can leave a go-to pointing backwards or a branch on a section no longer used; `progress` then names the rule and blocks publishing.

Branches are invisible to the GSS web app that shares this database. Its rule rows are unchanged, so it keeps showing and hiding questions, and a survey answered there shows every section and ends normally. A rule with branches and no question action is listed there with no action.

#### Effects (require, enable, disable, set value)

Besides showing and hiding, a rule can have `effects` (0 to 1000): `{ type, questionId, responseId, value }`. Like branches they are not `ActionId` codes, so the rule form of the GSS web app that shares this database never offers them.

| `type` | `responseId` / `value` | What the renderer does |
| --- | --- | --- |
| `Require` | Neither | While the rule matches, the question needs an answer, whatever its own setting |
| `Enable` | Neither | The question cannot be answered until the rule matches |
| `Disable` | Neither | The question cannot be answered while the rule matches |
| `SetValue` | One of the two | When the rule comes to match, fills in the answer, and takes it back when the rule stops matching. `responseId` is one of the question's options (Drop Down, Multiple Radio Button, Rating Options, Multiple CheckBox, Single Checkbox). `value` (up to 500, any characters) is typed into a Text Box, Text Area, Number, Decimal, Currency, Email or Phone question in its type's format |

Of the rules enabling or disabling one question, the last in list order decides, as for show and hide. A disabled question keeps its answer, which is saved, and is not checked (required or format).

A set value is filled in once, when an answer makes the rule match. The person can change it afterwards unless a rule disables the question, and the rules asking about it are applied in turn. When an answer makes the rule stop matching, the question gets back the answer it held before the rule filled it in (blank, or what the person had given), unless the person changed the filled-in answer since. Saved answers drawn into a reopened survey are never overwritten. An answer filled in before the survey was saved is not taken back after it is reopened, because the renderer cannot tell it from one the person chose.

`effects` follows the row rules above: an effect equal to a stored one (type, question, option and value) is unchanged and not checked. A new effect that breaks one of these answers 400:

- The question is on the survey and is not one of the rule's condition questions.
- A question has each type once in a rule, and not both `Enable` and `Disable`.
- A `SetValue` names an option of its question, or a value its type accepts (other types, such as dates, ratings and signatures, cannot be set).

`effects` left out (`null`) keeps the stored ones; `[]` removes them. `progress` blocks publishing when an effect's question has left the survey or a set option is no longer one of the question's options. The GSS web app that shares this database never reads effects: a survey answered there shows and hides questions only.

#### Switching a Rule Off

A rule can be switched off instead of deleted. `.../disable` sets `IsActive = 0` and `.../enable` sets it back, writing only that column, so the rule keeps its rows and can be switched on again unchanged.

- A new rule is on, and `POST`/`PUT` never change the switch (it is not in the body).
- `GET` returns every rule with `isActive`.
- A rule that is off shows or hides nothing, blocks no publishing, and stays off in a clone.
- A rule that is off still uses its questions, so they cannot be removed from the survey while it exists.

`SurveyTemplate.IsConditional` is never written.

### Languages

`PUT` sends `enableMultiLanguage` and, when true:

- `primaryLanguageId`: an active `PrimaryLanguageId` code, checked when changed (400 "Language {id} does not exist.");
- `translations` (required, may be empty): only `gu`, with `name` (250) and `description` (512), both required. A translation is allowed whatever the primary language is.

`thankYouTranslations` (optional) is the thank-you page's text: only `gu`, with `heading` (required, 120) and `message` (1000, may be empty). Left out or null, the stored ones are kept; `{}` removes them. They are stored in the survey's design (`SurveyDesign.ThankYouJson`, [survey-design-feature.md](survey-design-feature.md)), whose `PUT` keeps them. A survey without a design gets the default one with them, so its `design` step reads `complete`. `GET` returns them, `{}` when there are none.

`Survey.LanguageMetadata` holds the legacy JSON, with Gujarati and markup unescaped:

| Stored `LanguageMetadata` | API `translations` |
| --- | --- |
| `{"gu":{"Name":"...","Description":"..."}}` | `{ "gu": { "name": "...", "description": "..." } }` |
| Not JSON, not an object, a repeated property, or half of a Unicode character pair anywhere in it | No translations; replaced by the next save |

Languages and properties the API does not know are kept. Switching multi-language off clears the primary language, stores `{}` and removes the thank-you translations.

`GET` also returns `primaryLanguage`, read only: `gu` when the primary language's code is named Gujarati, else `en`, the language a drawn survey opens in. `GET .../questions` and `.../available-questions` give each question's and option's own `translations` (from `Question` and `Response.LanguageMetadata`), so a renderer can switch language without other calls ([survey-render-feature.md](survey-render-feature.md)).

### Schedule

Schedule, owners and coverage apply to a `Karyakar Report` survey only.

- A write on another survey is 409 "Only a Karyakar Report survey has this step."; a read works for any survey.
- Their writes read MIS before the transaction. If the survey's department changes in between, the answer is 409 "The survey changed meanwhile. Try again."
- A department MIS does not know is 400 "The survey's department is not known to MIS." on a schedule, owner or coverage save and on coverage options. On other reads it gives empty lists and null names. Deleting a coverage row needs no MIS.

`PUT` sends `geoLevelId`, `startDate`, `endDate`, `surveyFrequencyTypeId` and `allowOnDemandSurveyCreation`.

- `startDate` is before `endDate`, and not before 1900-01-01, which catches a year typed short.
- The frequency (an active `SurveyFrequencyTypeId` code, else 400 "Frequency {id} does not exist.") and geo level are checked only when new or changed, so a legacy schedule stays editable.
- A selectable geo level is one the department's division names `Region`, `Center`, `Center/Hari Mandir`, `Zone` or `Parasabha` (400 "Geo level {id} cannot be used for a schedule.").
- The geo level cannot change while the survey has coverage rows (409 "Remove the survey's coverage before changing the geo level."), because they were built for that level.
- A survey has one schedule. Where legacy data has two, the lowest ID is read and saved, and a save deletes the others.

### Owners

`PUT` sends `primaryRoleId` and 1 to 999 distinct `secondaryRoleIds` that do not include the primary. A role that is not already an owner of that type must be a role of the survey's department (400 "Role {id} is not a role of the survey's department."). Stored owners sent again are kept as they are. Missing owner type codes answer 400 "Survey owner types are not configured.". `GET` returns role IDs only; role names and geo levels come from the department roles endpoint.

### Coverage

What can be picked depends on the geo level of the schedule (409 "The survey needs a schedule with a Region, center or zone geo level." without a selectable one). A center schedule takes regions, center types and centers; a zone schedule also takes zones; a region schedule takes regions only.

`POST .../coverage/options` takes `regionIds`, `centerTypeIds` and `centerIds` in the body (`{}` for nothing picked) and returns `regions`, `centerTypes`, `centers` and `zones`. It only reads; it is a `POST` because hundreds of picked IDs do not fit a URL. Centers narrow to the picked regions and types. Zones narrow to the picked centers, else to the centers of the picked types, else to the picked regions.

`POST` takes the four ID lists; a missing or empty list means every one. Each picked ID must exist in MIS at its level of the division (400). A picked center or zone need not lie inside a picked region. The first matching line makes the rows (at most 1000):

| Schedule level | Selection | Rows (geo level, entity type, entity) |
| --- | --- | --- |
| Zone | Zones picked | (zone, -, each zone) |
| Center or zone | Centers picked | (center, -, each center) |
| Center | Center types picked, no regions | (center, each type, -) |
| Zone | Center types picked, no regions | Rejected, 400: assignment would ignore such rows |
| Center or zone | Center types and regions picked | (region, each type, each region) |
| Any | Regions picked | (region, -, each region) |
| Any | Nothing picked | (schedule level, -, -) |

Rows the survey already has are skipped, so repeating a request is harmless. `GET .../coverage` lists rows as stored, with names (null where MIS no longer knows the ID). Deleting a row soft-deletes it.

### Clone

`POST /surveys/{id}/clone` takes `name` (required, 250) and, in one transaction under the source's lock, copies the survey into a new one in the same department:

- The survey row with every column except the name. The copy is inactive.
- Active questions (order, required and conditional flags, remarks, section, `LayoutRow`) and their validations.
- Field rules with their conditions, actions, branches (endings included), effects and on/off state.
- The schedule (the lowest ID where there are two), owners and coverage.

Assignments, occurrences and responses are not copied. Stored values are copied without new validation, so any legacy survey can be cloned. A translated name in `LanguageMetadata` is copied unchanged. The answer is 201 "Survey cloned successfully" with the new survey.

### Assignment

Only a published `Karyakar Report` survey with a schedule (known frequency), a primary owner and coverage can be assigned. Otherwise all three routes answer 409 naming what is missing:

- "Only a Karyakar Report survey can be assigned."
- "Publish the survey before assigning it."
- "The survey needs a schedule." / "The survey's schedule has an unknown frequency."
- "The survey needs a primary owner."
- "The survey needs coverage."

Missing owner type codes answer 400 instead. The steps are checked directly, because surveys published by the GSS web app that shares this database may lack them.

A period is a month, `yyyy-MM`. `GET .../assignment/periods` lists each with its `dates` and `assignedDates`, without calling MIS. At most 600 months from the schedule's start month are listed. A term schedule's whole terms are counted in calendar months, so the last term listed may end after the schedule's end date.

| Frequency (code name) | Months offered | Dates in a month |
| --- | --- | --- |
| `Monthly` | Start month through end month | Last day |
| `Quarterly` | Last month of each calendar quarter from the start date's to the end date's | Last day |
| `Term` | Last month of each whole 4-month term counted from the start date | Last day |
| `One Time Only` | The end date's month | Last day |
| `Weekly` | Months with a date | Every Sunday from start to end date |
| `Bi Weekly` | Months with a date | The month's first and third Sunday, from start to end date |

`preview` and the assignment take `periods`: 1 to 1000, distinct, each listed (else 400). Both also need:

- a division MIS knows (400);
- a Region, center or zone schedule level (409 "The survey's schedule has a geo level that can't be assigned.").

One request holds at most 100,000 report dates (matched assignments times chosen dates) and 100,000 secondary owners (400 otherwise).

Covered entities are at the schedule's level:

| Schedule level | Row level | Row (entity type, entity) | Covers |
| --- | --- | --- | --- |
| Region | Any | (any, none) | Every region of the division |
| Region | Any | (any, entity) | That entity |
| Center | Region | (none or type, region) | The region's centers, of the type when given |
| Center | Center | (none or type, none) | Every center of the division, of the type when given |
| Center | Center | (any, center) | That center |
| Zone | Region | (none or type, region) | The region's zones, of the type when given |
| Zone | Center | (none, center) | The center's zones |
| Zone | Zone | (none, none) | Every zone of the division |
| Zone | Zone | (any, zone) | That zone |

Any other row covers nothing and is counted in `ignoredCoverageRowCount`.

Owners:

- Primary: each position of the primary owner role whose entity is covered, once per entity, position and person. A vacant position is assigned without a person.
- Secondary: each position of a secondary role one of whose assigned hierarchy names is contained in one of the primary's (plain, case-sensitive text).

The assignment reads MIS, then locks the survey. If the department, schedule, owners or coverage changed in between, nothing is written (409). It adds the missing `SurveyAssignment`, `SurveyAssignmentOwner` and `SurveyOccurrence` rows (due date 5 days after the end date). It never updates or removes one, so repeating it is harmless. When no covered entity has a primary position the answer is 409 "Nobody can be assigned: no covered entity has a primary owner position."; `preview` answers 200 with zero counts.

Both return the dates and one entry per covered entity, with these totals: `coveredEntityCount`, `assignableEntityCount`, `primaryPositionCount`, `vacantPositionCount`, `newAssignmentCount`, `newOwnerCount`, `newOccurrenceCount`, `existingOccurrenceCount` and `ignoredCoverageRowCount`.

### MIS Data

The division is that of the survey's department. Settings are under `MisService:Endpoint`.

| Data | Setting (default) | Query | Cached |
| --- | --- | --- | --- |
| Geo levels | `GeoLevel` (`Division/GeoLevel`) | None; filtered by division | 24 hours |
| Entity types | `EntityType` (`Division/EntityType`) | None; filtered by division | 24 hours |
| Entities | `Entity` (`Entity`) | `divId` | 24 hours per division |
| Child entities | `EntityChildren` (`Entity/Children`) | `entityId` (up to 100 per request), `childGeoLevelId`, `childTypeId`; 404 means none | No |
| Owner positions (`positionId`, `roleId`, `entityId`, `personId`, `assignedEntity[].hierarchyName`) | `Position` (`Position`) | `roleId` (up to 100 per request); 404 means none | No |

### Progress and Publishing

`progress` returns `canPublish`, `isActive` and seven steps (`key`, `applicable`, `blocksPublishing`, `status`, `issues`). `status` is `incomplete` when the step has issues, else `complete`, or `optional` when there is nothing to do.

| Step | Applies | Issue when | Blocks publishing |
| --- | --- | --- | --- |
| `basicInfo` | Always | The sub-type is no longer active in the survey's department | Yes |
| `questions` | Always | No questions, or a question answered by choosing (the types that take responses) has no active response | Yes |
| `rules` | Always (optional) | A rule that is on lacks a condition or an action (question action, branch or effect), uses a question not on the survey, uses a response its question no longer offers (in a condition or a set value), has a branch on a section no question of the survey is in, or goes to a section that no longer comes after its questions | Yes |
| `languages` | Always (optional) | Multi-language is on without a primary language | Yes |
| `schedule` | Karyakar Report | No schedule | Yes |
| `owners` | Karyakar Report | Not exactly one primary owner | Yes |
| `coverage` | Karyakar Report | No coverage rows | Yes |

Publish locks the survey and answers 409 "The survey can't be published: {issues}" naming the blocking issues. Publish and unpublish write only `IsActive`. A published survey stays published when a later edit breaks a check; `progress` shows it.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) is a placeholder: confirm the ASM code before deploying. Clone and assignment use the codes `SURCLON` (`ModuleCode.CloneSurvey`) and `SURASG` (`ModuleCode.SurveyAssignment`). `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controllers reuse that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | Module and access type |
| --- | --- |
| Every read, coverage options | `SUR` View |
| Create | `SUR` Create |
| Basic information, questions, layout, rules, languages, schedule, owners, coverage, publish, unpublish | `SUR` Update |
| Delete | `SUR` Delete |
| Clone | `SURCLON` Access |
| Assignment periods, preview, assign | `SURASG` Access |
| Share links (see [survey-share-links-feature.md](survey-share-links-feature.md)) | `SURLINK` Access |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)).

- The list returns only surveys of those departments.
- Every route with a survey ID answers 404 for another department's survey, the same response as a missing ID, so IDs cannot be probed.
- Create, and a department change, answer 404 for a department outside the scope.
- A question, rule or coverage route answers 404 for a survey question, rule or coverage row of another survey.
- A scope that cannot be resolved answers 403 "Access denied". An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.

## Request and Response Examples

Illustrative values; headers other than `Idempotency-Key` are omitted.

Create a survey:

```http
POST /api/v1/surveys
Idempotency-Key: 5b0e7c2a-3d41-4f6e-8a92-1c7d3e5f9b20

{
  "name": "Youth Feedback 2026",
  "description": "Feedback after the youth convention",
  "departmentId": 30,
  "surveySubTypeId": 4,
  "surveyAssignmentTypeId": 11,
  "surveyAnonymousTypeId": 15,
  "showSectionsAsSteps": true
}
```

```http
HTTP/1.1 201 Created
Location: /api/v1/surveys/12
```

The body carries the new survey with `isActive: false`.

Add two questions to a section, then put them side by side:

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

Delete a published survey:

```http
DELETE /api/v1/surveys/12
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "Unpublish the Survey before deleting it.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "Unpublish the Survey before deleting it." }]
}
```

## Code Map

| Area | Files |
| --- | --- |
| Basic information | [SurveyController.cs](../../src/GSS.Api/Controllers/SurveyController.cs), [SurveyService.cs](../../src/GSS.Business/Services/SurveyService.cs), DTOs ([SurveyDto.cs](../../src/GSS.Business/DTOs/SurveyDto.cs), [CreateSurveyDto.cs](../../src/GSS.Business/DTOs/CreateSurveyDto.cs), [UpdateSurveyDto.cs](../../src/GSS.Business/DTOs/UpdateSurveyDto.cs), [SurveyActivityDto.cs](../../src/GSS.Business/DTOs/SurveyActivityDto.cs), [SurveyLookupsDto.cs](../../src/GSS.Business/DTOs/SurveyLookupsDto.cs)), [CreateSurveyDtoValidator.cs](../../src/GSS.Business/Validators/CreateSurveyDtoValidator.cs), [UpdateSurveyDtoValidator.cs](../../src/GSS.Business/Validators/UpdateSurveyDtoValidator.cs), [SurveyMappingConfig.cs](../../src/GSS.Business/Mappings/SurveyMappingConfig.cs), [Survey.cs](../../src/GSS.Core/Entities/Survey.cs), [ISurveyRepository.cs](../../src/GSS.Core/Interfaces/ISurveyRepository.cs), [SurveyRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyRepository.cs), `ModuleCode` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |
| Questions and layout | [SurveyQuestionController.cs](../../src/GSS.Api/Controllers/SurveyQuestionController.cs), [SurveyQuestionService.cs](../../src/GSS.Business/Services/SurveyQuestionService.cs), [SurveyLayout.cs](../../src/GSS.Business/Helpers/SurveyLayout.cs), [AddSurveyQuestionsDtoValidator.cs](../../src/GSS.Business/Validators/AddSurveyQuestionsDtoValidator.cs), [UpdateSurveyQuestionDtoValidator.cs](../../src/GSS.Business/Validators/UpdateSurveyQuestionDtoValidator.cs), [SurveyLayoutDtoValidator.cs](../../src/GSS.Business/Validators/SurveyLayoutDtoValidator.cs), [SurveyTemplate.cs](../../src/GSS.Core/Entities/SurveyTemplate.cs), [SurveyTemplateRegularExpression.cs](../../src/GSS.Core/Entities/SurveyTemplateRegularExpression.cs), [ISurveyTemplateRepository.cs](../../src/GSS.Core/Interfaces/ISurveyTemplateRepository.cs), [SurveyTemplateRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTemplateRepository.cs), [SurveyTemplateRegularExpressionRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTemplateRegularExpressionRepository.cs), [layout migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-120000-GSS-006-SurveyTemplate-LayoutRow.sql) |
| Field rules | [SurveyFieldRuleController.cs](../../src/GSS.Api/Controllers/SurveyFieldRuleController.cs), [SurveyFieldRuleService.cs](../../src/GSS.Business/Services/SurveyFieldRuleService.cs), [SurveyFieldRuleCheck.cs](../../src/GSS.Business/Helpers/SurveyFieldRuleCheck.cs), [SaveSurveyFieldRuleDtoValidator.cs](../../src/GSS.Business/Validators/SaveSurveyFieldRuleDtoValidator.cs), [SurveyRuleEndingValidator.cs](../../src/GSS.Business/Validators/SurveyRuleEndingValidator.cs), [SurveyFieldRuleRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyFieldRuleRepository.cs) and its condition, action, branch and effect repositories; [SurveySectionLayout.cs](../../src/GSS.Business/Helpers/SurveySectionLayout.cs), [SurveyRuleEndings.cs](../../src/GSS.Business/Helpers/SurveyRuleEndings.cs), [SurveyRuleEffectTypes.cs](../../src/GSS.Business/Helpers/SurveyRuleEffectTypes.cs), [rule switch migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261128-100000-GSS-009-SurveyFieldRule-IsActive.sql), [branch migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261207-120000-GSS-021-SurveyFieldRule-Branches.sql), [effect migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261207-140000-GSS-022-SurveyFieldRule-Effects.sql) |
| Languages | [SurveyLanguageController.cs](../../src/GSS.Api/Controllers/SurveyLanguageController.cs), [SurveyLanguageService.cs](../../src/GSS.Business/Services/SurveyLanguageService.cs), [SurveyTranslations.cs](../../src/GSS.Business/Helpers/SurveyTranslations.cs), [UpdateSurveyLanguagesDtoValidator.cs](../../src/GSS.Business/Validators/UpdateSurveyLanguagesDtoValidator.cs), [SurveyTranslationsValidator.cs](../../src/GSS.Business/Validators/SurveyTranslationsValidator.cs), [SurveyThankYouTranslationsValidator.cs](../../src/GSS.Business/Validators/SurveyThankYouTranslationsValidator.cs) |
| Progress and publishing | [SurveyPublishController.cs](../../src/GSS.Api/Controllers/SurveyPublishController.cs), [SurveyProgressService.cs](../../src/GSS.Business/Services/SurveyProgressService.cs) |
| Schedule and owners | [SurveyScheduleController.cs](../../src/GSS.Api/Controllers/SurveyScheduleController.cs), [SurveyScheduleService.cs](../../src/GSS.Business/Services/SurveyScheduleService.cs), [SurveyOwnerController.cs](../../src/GSS.Api/Controllers/SurveyOwnerController.cs), [SurveyOwnerService.cs](../../src/GSS.Business/Services/SurveyOwnerService.cs), [SurveyGeoLevels.cs](../../src/GSS.Business/Helpers/SurveyGeoLevels.cs), [SurveyReport.cs](../../src/GSS.Business/Helpers/SurveyReport.cs), [index migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-150000-GSS-007-Survey-Report-Step-Indexes.sql) |
| Coverage | [SurveyCoverageController.cs](../../src/GSS.Api/Controllers/SurveyCoverageController.cs), [SurveyCoverageService.cs](../../src/GSS.Business/Services/SurveyCoverageService.cs), [SurveyCoverageExpansion.cs](../../src/GSS.Business/Helpers/SurveyCoverageExpansion.cs), [SurveyEntityRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyEntityRepository.cs), [MisService.cs](../../src/GSS.Infrastructure/Services/External/MisService.cs) |
| Clone | [SurveyCloneService.cs](../../src/GSS.Business/Services/SurveyCloneService.cs), [CloneSurveyDtoValidator.cs](../../src/GSS.Business/Validators/CloneSurveyDtoValidator.cs) |
| Assignment | [SurveyAssignmentController.cs](../../src/GSS.Api/Controllers/SurveyAssignmentController.cs), [SurveyAssignmentService.cs](../../src/GSS.Business/Services/SurveyAssignmentService.cs), [SurveyAssignmentCalendar.cs](../../src/GSS.Business/Helpers/SurveyAssignmentCalendar.cs), [SurveyCoveredEntities.cs](../../src/GSS.Business/Helpers/SurveyCoveredEntities.cs), [SurveyOwnerMatching.cs](../../src/GSS.Business/Helpers/SurveyOwnerMatching.cs), [SurveyAssignmentPlan.cs](../../src/GSS.Business/Helpers/SurveyAssignmentPlan.cs), [SurveyAssignmentRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyAssignmentRepository.cs) and its owner and occurrence repositories, [index migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-180000-GSS-008-Survey-Assignment-Indexes.sql) |
| Schema | [GSS-002](../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql), [sections-as-steps migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261128-140000-GSS-010-Survey-ShowSectionsAsSteps.sql), [side-by-side migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261206-140000-GSS-015-Survey-ShowQuestionsSideBySide.sql) |

Service registration is in `Business/DependencyInjection.cs`; validators and mappings are discovered by assembly scanning.

## Testing

- Unit, services: `SurveyServiceTests` (references, department move, assignment type and anonymity locks, delete refusals), `SurveyQuestionServiceTests`, `SurveyFieldRuleServiceTests`, `SurveyLanguageServiceTests`, `SurveyScheduleServiceTests`, `SurveyOwnerServiceTests`, `SurveyCoverageServiceTests`, `SurveyCloneServiceTests`, `SurveyAssignmentServiceTests`, `SurveyProgressServiceTests`.
- Unit, helpers: `SurveyLayoutTests` (row rules), `SurveyFieldRuleCheckTests` (rule rows, branches and effects), `SurveyTranslationsTests` (stored JSON), `SurveyGeoLevelsTests`, `SurveyCoverageExpansionTests` (selection to rows), `SurveyAssignmentCalendarTests` (dates), `SurveyCoveredEntitiesTests` (rows to entities), `SurveyOwnerMatchingTests`, `SurveyAssignmentPlanTests`.
- Unit, validators: `SurveyQuestionValidatorTests`, `SaveSurveyFieldRuleValidatorTests` (with `SurveyRuleEndingValidator` cases), `UpdateSurveyLanguagesValidatorTests`, `TranslationsValidatorTests` (language keys), `SaveSurveyScheduleValidatorTests`, `SaveSurveyOwnersValidatorTests`, `SurveyCoverageSelectionValidatorTests`, `CloneSurveyDtoValidatorTests`, `SurveyAssignmentRequestValidatorTests`.
- Unit, controllers: `SurveyControllerTests`, `SurveyQuestionControllerTests`, `SurveyFieldRuleControllerTests`, `SurveyLanguageControllerTests`, `SurveyScheduleControllerTests`, `SurveyOwnerControllerTests`, `SurveyCoverageControllerTests`, `SurveyPublishControllerTests`, `SurveyAssignmentControllerTests` (scope, 403, 404 for another department).
- Architecture: `RouteConstraintTests` checks the `int:min(1)` routes; `MigrationScriptTests` the survey migrations' hashes.
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests` (the survey lock, delete guards counting only live surveys), `SurveyTemplateRepositoryIntegrationTests`, `SurveyLayoutMigrationIntegrationTests`, `SurveyFieldRuleRepositoryIntegrationTests`, `SurveyReportRepositoryIntegrationTests`, `SurveyAssignmentRepositoryIntegrationTests`. End to end, with ASM permission, department scope and MIS data faked: `SurveyQuestionApiIntegrationTests`, `SurveyPublishApiIntegrationTests`, `SurveyReportApiIntegrationTests` and `SurveyCloneAssignApiIntegrationTests`.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Survey-taking app**: it must read `LayoutRow`, or two-per-row shows only in the builder, and skip rules with `IsActive = 0`, or a rule switched off still shows and hides questions there. It never reads branches or effects, so it shows every section, never ends early, and never requires, disables or fills in a question by rule.
- **Branches are not enforced on save**: like hidden questions (D1), the API stores the answers it is sent; only the renderer leaves out the sections a rule hides or skips.
- **Effects are not enforced on save**: required answers are checked in the browser only (Q5), so a rule's `Require` is too, and the API stores an answer to a question a rule disables, or one changed from a set value.
- **Module codes**: `SUR` is unconfirmed; `SURCLON` and `SURASG` must exist in ASM for this application.
- **Deleted surveys keep their rows**: their `SurveyTemplate`, validation and rule rows stay active. The question, section and regular expression delete guards skip deleted surveys, so those can be deleted afterwards; restoring a survey directly in the database could bring back references to them.
- **MIS contracts**: geo level, entity type, entity, child entity and owner position requests follow the MIS client of the GSS web app and have not been run against MIS.
- **MIS response size**: `Entity?divId=` for the largest division, and the positions of 100 owner roles, must fit the 10 MB response limit; check before deploying.
- **Secondary owner matching**: it is plain text containment, so "Zone 1" also matches "Zone 10".
- **Nothing is unassigned**: assigning again never removes owners, assignments or dates that no longer apply.
- **Assignment size**: the 100,000 limit counts stored dates too, so a large survey is assigned a few periods at a time. A request near the limit has not been timed against a production-sized database.
- **Coverage is not re-checked**: rows at another level than the schedule's (legacy data) are listed as stored and count for the `coverage` step.
- **Division**: the division comes from the survey's department, not from the signed-in user.
- **Legacy rules**: a rule on a question no longer on the survey blocks publishing until it is edited, switched off or deleted.
- **Basic information on a published survey**: edits apply at once and are not re-checked.
- **Assigned or answered stays so**: no endpoint removes assignments or collected answers, so such a survey can never be deleted here; unpublish it instead.
- **No database uniqueness**: "a question once per survey" is enforced under the survey lock by this API only.
- **Department change**: owners and the schedule stay as they were; save both again after a move, because progress does not compare them with the new department. Coverage rows left by a change of assignment type block the move until the type is changed back and they are removed.
- **Question bank edits**: the type and department of a question a survey uses cannot change ([questions-feature.md](questions-feature.md)). Changing its text is not refused; the UI warns before a question change, and `progress` reports the choices that went missing. A question that surveys use keeps its responses ([question-responses-feature.md](question-responses-feature.md)). The text and department of a response that surveys use cannot change, nor can the response be deleted ([responses-feature.md](responses-feature.md)).
- **Writes from the GSS web app**: the GSS web app that shares this database does not take the survey lock, so assigning from both apps at once can duplicate assignment rows.
- **Legacy indexing**: `dbo.Survey` has no index on `DepartmentId`, so the list and the scope check scan the table; see [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md).

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
- [validation-filter.md](../architecture/validation-filter.md) for request validation and trimming
- [dbup-migrations.md](../guides/dbup-migrations.md) for the migration rules
- [survey-sub-types-feature.md](survey-sub-types-feature.md) for the classification a survey belongs to
- [questions-feature.md](questions-feature.md), [sections-feature.md](sections-feature.md), [regular-expressions-feature.md](regular-expressions-feature.md), [responses-feature.md](responses-feature.md) and [question-responses-feature.md](question-responses-feature.md) for the question bank
- [survey-design-feature.md](survey-design-feature.md) for the Design step
- [survey-render-feature.md](survey-render-feature.md) for drawing a survey in one request
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
