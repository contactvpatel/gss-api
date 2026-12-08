# Surveys Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Basic Information](#basic-information)
  - [Survey Questions](#survey-questions)
  - [Writes and Locking](#writes-and-locking)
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
- [Differences from the Legacy MVC Controller](#differences-from-the-legacy-mvc-controller)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

This feature replaces the survey list and the seven steps (basic information, template, field rules, languages, schedule, owners and coverage) of the legacy MVC survey wizard, and adds wizard progress and publishing. Routes are under `api/v1/surveys`; the Design step is [survey-design-feature.md](survey-design-feature.md).

A client creates an inactive survey, picks existing questions from the question bank, sets each question's options, arranges them one to three per row, adds rules that show or hide questions and sections, require, enable, disable or fill in questions, skip to a later section or end the survey, translates the survey and publishes it. A Karyakar Report survey also gets a schedule, owner roles and coverage first. Every step is saved to the database, so a survey can be left and resumed. From the list, a survey can be cloned, and a published Karyakar Report survey can be assigned to the people holding its owner roles.

## Data Model

The feature uses the legacy `dbo` tables (migration `GSS-002`), the columns added by migrations `GSS-006`, `GSS-009` and `GSS-010`, the indexes added by migrations `GSS-007` and `GSS-008`, the branch table added by migration `GSS-021` and the effect table added by migration `GSS-022`.

| Table | Use |
| --- | --- |
| `Survey` | Basic information. `IsActive = 0` for a new survey. `ShowSectionsAsSteps bit NOT NULL DEFAULT 0` (new): 1 shows one section at a time with Back (from the second section) and Next, 0 every section on one page. `ShowQuestionsSideBySide bit NOT NULL DEFAULT 0` (GSS-015): 1 shows every question's text beside its answer, 0 above it; one survey-wide setting, never per question. |
| `SurveyTemplate` | A question on a survey: `IsMandatory`, `Remarks` (`varchar(250)`), `SectionId`, `QuestionOrder`, and `LayoutRow int NULL` (new). |
| `SurveyTemplateRegularExpression` | A validation of a survey question: expression and message. |
| `Code`, `CodeGroup` | Picker values, matched by group name. |
| `Question`, `QuestionResponse`, `Response` | Read only: the question bank. |
| `SurveyFieldRule`, `SurveyFieldRuleCondition`, `SurveyFieldRuleAction` | Field rules. `Name` and `ResponseValue` are `varchar`. `SurveyFieldRule.IsActive bit NOT NULL DEFAULT 1` (new) switches a rule off. |
| `SurveyFieldRuleBranch` | New (GSS-021): a rule's branch. `BranchType varchar(20)` (`ShowSection`, `HideSection`, `GoToSection`, `EndSurvey`, check constraint), `SectionId int NULL` (foreign key; null only for `EndSurvey`), `EndingJson nvarchar(max) NULL` (`ISJSON`; only for `EndSurvey`). The legacy app never reads it. |
| `SurveyFieldRuleEffect` | New (GSS-022): a rule's effect on a question. `EffectType varchar(20)` (`Require`, `Enable`, `Disable`, `SetValue`, check constraint), `QuestionId int` (foreign key), `ResponseId int NULL` (foreign key) and `Value nvarchar(500) NULL`: a `SetValue` has exactly one of the two, the others neither (check constraint). The legacy app never reads it. |
| `SurveySchedule` | A Karyakar Report's geo level, dates (`date`), frequency and on-demand switch. |
| `SurveyOwner` | An owner role (MIS role ID) of type `Primary` or `Secondary`. |
| `SurveyEntity` | A coverage row: geo level, entity type and entity (MIS IDs; null means every one). |
| `SurveyAssignment` | One per survey, entity, primary owner position and person. |
| `SurveyAssignmentOwner` | A secondary owner of an assignment: position and person. |
| `SurveyOccurrence` | A date an assignment reports on: end date and due date (`date`). `SurveySubmittedDate` belongs to the survey-taking app. |

All deletes are soft (`IsDeleted = 1`). Audit columns are written by the repository base.

## Endpoints

All routes are under `api/v{version}/surveys` and return the `Response<T>` envelope. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown (module `SUR` unless another code is named).

| Method and route | Permission | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys` | View | 200, ordered by name (`[]` if none); `[ClientCache]` | 403 |
| `GET /surveys/lookups` | View | 200, picker values; `[ClientCache]` | 403 |
| `GET /surveys/{id}` | View | 200 with `surveyTypeId` and names; `[ClientCache]` | 403, 404 |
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

The lists are not paged.

## Business Rules

### Basic Information

Enforced in `SurveyService`:

- The sub-type is active and belongs to an active survey type of the survey's department, else 400.
- Assignment type and anonymity are active codes of `SurveyAssignmentTypeId` and `SurveyAnonymousTypeId`, else 400.
- A referenced value is checked only when it is new or changed, so a legacy survey with retired values stays editable.
- Names are not unique.
- A survey with questions or coverage rows cannot change department (409): questions belong to a department and coverage names places of its division. `PUT` locks the survey before these checks.
- A new survey is inactive and single-language. Basic-information requests never change `IsActive` or the language columns.
- A survey that is assigned (a non-deleted `dbo.SurveyAssignment` row) or answered (a non-deleted `dbo.SurveyResponse` row) cannot change assignment type (409): assignments, schedule and owners follow it.
- An answered survey cannot change anonymity (409): each collected answer was given named or anonymously under the setting of the time.
- Sending the stored assignment type or anonymity is not a change.
- Delete soft-deletes the survey row only. It is refused (409) for a survey with collected answers, an assigned one and a published one (unpublish it first): the data exports refuse a deleted survey, and deleting would free the questions and responses the survey keeps. `DELETE` locks the survey before these checks.
- `GET /surveys/{id}/activity` tells a client whether the survey is assigned or answered, so it can lock what cannot change.

### Survey Questions

Enforced in `SurveyQuestionService`:

- Added questions must be active questions of the survey's department (400) and not already on it (409). They are placed in the given order, optional, one per row, after the last question of the chosen section (at the end when it has none), and the questions below move down. A section must be an active section of the department (400).
- `remarks` accepts only characters of code page 1252 (English and Western European), because the column is `varchar` (400 otherwise).
- A survey takes at most 1000 questions.
- A settings update replaces `isMandatory`, `remarks` and the validations. `isMandatory` and `validations` must be sent (an empty list removes all validations). A newly used regular expression must be active, and only a `Text Box` or `Text Area (Multiline Text Box)` question takes a new one; an existing link to a deleted expression, or on another type, can stay.
- A question used by a field rule of the survey cannot be removed (409 naming the rules).

### Writes and Locking

Each write changes only its own columns (plus the audit columns), so it never puts back an older value of the rest, including a change the legacy app made meanwhile:

| Write | Columns |
| --- | --- |
| Basic information | `Survey`: name, description, sub-type, department, assignment type, anonymity, data-dump flag, `ShowSectionsAsSteps`, `ShowQuestionsSideBySide` (never `IsActive` or the language columns) |
| Question settings | `SurveyTemplate`: `IsMandatory`, `Remarks` |
| Adding questions (rows moved down) | `SurveyTemplate`: `QuestionOrder` |
| Layout | `SurveyTemplate`: `QuestionOrder`, `SectionId`, `LayoutRow` |
| Languages | `Survey`: `EnableMultiLanguage`, `PrimaryLanguageId`, `LanguageMetadata`; `SurveyDesign`: the `translations` of `ThankYouJson` |
| Publish, unpublish | `Survey`: `IsActive` |
| Schedule | `SurveySchedule`: every column of the survey's one schedule |
| Owners, coverage | Rows are added and soft-deleted, never rewritten |
| Clone, assignment | Rows are only added |

Each write to a survey's questions, rules, languages, schedule, owners, coverage, assignments or active state runs in one transaction that first takes an update lock on the `Survey` row, so two writers of one survey run one after the other. A clone locks its source.

### Question Layout

`PUT /surveys/{id}/layout` sends every row of the survey, first to last. A row has one to three `surveyTemplateIds` and an optional `sectionId`.

- The layout names each current question exactly once, else 409: the survey changed since it was loaded.
- The rows of a section, including "no section", follow each other (400). A section the stored order already splits (the legacy app orders without regard to sections) may stay split, but not into more parts.
- A section is an active section of the department, or the one the question already has (400).

Saved as `QuestionOrder` (1, 2, 3... across the survey, left before right), `SectionId`, and `LayoutRow`: the row number for every question of a row of two or three, null otherwise. Only changed rows are written.

Read rule: rows are ordered by `QuestionOrder`, then `SurveyTemplateId`. Consecutive questions share a row, up to three, when they have the same non-null `LayoutRow` and the same section; anything else is its own row. Legacy data (no `LayoutRow`) therefore reads as one question per row, and an order change or insert made by the legacy app cannot produce a row wider than three.

Sections have no stored order: a section appears where its first question is. Showing one question per row on phones is the client's job. So is `ShowQuestionsSideBySide` (every question's text beside its answer, one layout for the whole survey; the client stacks them on narrow screens). So is `ShowSectionsAsSteps`: each section (the questions without one form their own) is a step, in the order the sections appear, and the client shows one at a time with Back and Next (GSS UI shows no Back on the first step).

### Field Rules

A rule has a name (50), a logical operator (match any or all), conditions (`questionId`, `comparisonOperatorId`, and `responseId` or `responseValue` up to 500) actions (`questionId`, `actionId`), branches ([below](#branches-logic-and-branching)) and effects ([below](#effects-require-enable-disable-set-value)): 1 to 1000 conditions, up to 1000 each of actions, branches and effects, with at least one action, branch or effect. `name` and `responseValue` accept only code page 1252 characters (400 otherwise). `POST` and `PUT` send the whole rule.

A requested row equal in every value to a stored row of the rule (a blank and a missing `responseValue` are equal) is **unchanged**: the stored row keeps its ID and is not checked, so legacy rules stay editable. Each stored row matches one requested row. Unmatched stored rows are soft-deleted and unmatched requested rows are new (400 when broken):

- The question is on the survey.
- The comparison operator or action is an active code of its group. The logical operator is checked when new or changed.
- A `Multiple CheckBox` question allows `Contains` and `Not Contains`; other types allow `Equal` and `Not Equal`.
- A question with responses needs one of its `responseId`s and no value; other questions need only a `responseValue`.
- A question has one action in a rule, and is not both a condition and an action of it.

Deleting a rule soft-deletes its conditions, actions, branches and effects. A save that changes nothing writes nothing.

#### Branches (logic and branching)

Besides question actions, a rule can have `branches` (0 to 1000): `{ type, sectionId, ending }`. A rule needs at least one action or branch.

| `type` | `sectionId` | What the renderer does while the rule matches |
| --- | --- | --- |
| `ShowSection` | Required | Shows the section, which is hidden until one of the rules showing it matches |
| `HideSection` | Required | Hides the section; a hide wins over a show |
| `GoToSection` | Required | After the rule is decided, goes on at the section, skipping the sections between |
| `EndSurvey` | None | After the rule is decided, ends the survey: the sections after are skipped and Save submits. `ending` (optional) is the page shown instead of the thank-you page: `heading` (required, 120), `message` (1000, may be empty) and `translations` (only `gu`, heading required), the thank-you page's limits; its picture and Close button are the thank-you page's |

A go-to or end is decided at the last stretch of the layout holding one of the rule's condition questions (a stretch is a run of consecutive questions of one section, in question order), from the answers in the sections reached so far. The first matching rule there, by name, wins; a go-to continues at the section's first stretch after that one. Sections left out (hidden, skipped or after an end) are neither shown nor checked; their answers stay, like those of a hidden question.

`branches` follows the row rules above: a branch equal to a stored one (type, section and ending) is unchanged and not checked; the others are replaced. New branches are checked (400 when broken):

- The section has a question on the survey.
- A section has one branch in a rule, and a rule has at most one `GoToSection` or `EndSurvey`.
- A shown or hidden section holds none of the rule's condition questions (an answer could hide the question that decides it).
- A go-to section has a stretch after the rule's condition questions, so a survey only moves forward. This is checked again for stored go-tos whenever a condition changes.

`branches` left out (`null`) keeps the stored ones, so a client that knows no branches does not delete them; `[]` removes them. Moving questions can leave a go-to pointing backwards or a branch on a section no longer used; `progress` then names the rule and blocks publishing.

Branches are invisible to the legacy app: its rule rows are unchanged, so it keeps showing and hiding questions, and a survey answered there shows every section and ends normally. A rule with branches and no question action is listed there with no action.

#### Effects (require, enable, disable, set value)

Besides showing and hiding, a rule can have `effects` (0 to 1000): `{ type, questionId, responseId, value }`. Like branches they are not `ActionId` codes, so the legacy rule form never offers them.

| `type` | `responseId` / `value` | What the renderer does |
| --- | --- | --- |
| `Require` | Neither | While the rule matches, the question needs an answer, whatever its own setting |
| `Enable` | Neither | The question cannot be answered until the rule matches |
| `Disable` | Neither | The question cannot be answered while the rule matches |
| `SetValue` | One of the two | When the rule comes to match, fills in the answer (and takes it back when the rule stops matching): `responseId`, one of the question's options (Drop Down, Multiple Radio Button, Rating Options, Multiple CheckBox, Single Checkbox), or `value` (up to 500, any characters), typed into a Text Box, Text Area, Number, Decimal, Currency, Email or Phone question in its type's format |

Of the rules enabling or disabling one question, the last in list order decides, as for show and hide. A disabled question keeps its answer, which is saved, and is not checked (required or format). A set value is filled in once, when an answer makes the rule match; the person can change it afterwards unless a rule disables the question, and the rules asking about it are applied in turn. When an answer makes the rule stop matching, the question gets back the answer it held before the rule filled it in (blank, or what the person had given), unless the person changed the filled-in answer since. Saved answers drawn into a reopened survey are never overwritten, and an answer filled in before the survey was saved is not taken back after it is reopened (the renderer cannot tell it from one the person chose).

`effects` follows the row rules above: an effect equal to a stored one (type, question, option and value) is unchanged and not checked. New effects are checked (400 when broken):

- The question is on the survey and is not one of the rule's condition questions.
- A question has each type once in a rule, and not both `Enable` and `Disable`.
- A `SetValue` names an option of its question, or a value its type accepts (other types, such as dates, ratings and signatures, cannot be set).

`effects` left out (`null`) keeps the stored ones; `[]` removes them. `progress` blocks publishing when an effect's question has left the survey or a set option is no longer one of the question's options. The legacy app never reads effects: a survey answered there shows and hides questions only.

A rule can be switched off instead of deleted: `.../disable` sets `IsActive = 0` and `.../enable` sets it back, writing only that column, so the rule keeps its rows and can be switched on again unchanged. A new rule is on, and `POST`/`PUT` never change the switch (it is not in the body). `GET` returns every rule with `isActive`. A rule that is off shows or hides nothing, blocks no publishing, and stays off in a clone. It still uses its questions, so they cannot be removed from the survey while it exists. `SurveyTemplate.IsConditional` is never written (production data holds 0 everywhere).

### Languages

`PUT` sends `enableMultiLanguage` and, when true, `primaryLanguageId` (an active `PrimaryLanguageId` code, checked when changed) and `translations` (required, may be empty): only `gu`, with `name` (250) and `description` (512), both required. A translation is allowed whatever the primary language is.

`thankYouTranslations` (optional) is the thank-you page's text: only `gu`, with `heading` (required, 120) and `message` (1000, may be empty). Left out or null, the stored ones are kept; `{}` removes them. They are stored in the survey's design (`SurveyDesign.ThankYouJson`, [survey-design-feature.md](survey-design-feature.md)), whose `PUT` keeps them. A survey without a design gets the default one with them, so its `design` step reads `complete`. `GET` returns them, `{}` when there are none.

`Survey.LanguageMetadata` holds the legacy JSON `{"gu":{"Name":"...","Description":"..."}}`, with Gujarati and markup unescaped. Languages and properties the API does not know are kept. Text that cannot be read (not JSON, not an object, a repeated property, or half of a Unicode character pair anywhere in it) reads as no translations and is replaced by the next save. Switching multi-language off clears the primary language, stores `{}` and removes the thank-you translations.

`GET` also returns `primaryLanguage`, read only: `gu` when the primary language's code is named Gujarati, else `en`, the language a drawn survey opens in. `GET .../questions` and `.../available-questions` give each question's and option's own `translations` (from `Question` and `Response.LanguageMetadata`), so a renderer can switch language without other calls ([survey-render-feature.md](survey-render-feature.md)).

### Schedule

Schedule, owners and coverage apply to a `Karyakar Report` survey only: a write on another survey is 409, a read works for any. Their writes read MIS before the transaction; if the survey's department changes in between, the answer is 409. A department MIS does not know is 400 on a schedule, owner or coverage save and on coverage options, and gives empty lists and null names on other reads (deleting a coverage row needs no MIS).

`PUT` sends `geoLevelId`, `startDate`, `endDate`, `surveyFrequencyTypeId` and `allowOnDemandSurveyCreation`.

- `startDate` is before `endDate`, and not before 1900-01-01, which catches a year typed short.
- The frequency (an active `SurveyFrequencyTypeId` code) and geo level are checked only when new or changed, so a legacy schedule stays editable.
- A selectable geo level is one the department's division names `Region`, `Center`, `Center/Hari Mandir`, `Zone` or `Parasabha`.
- The geo level cannot change while the survey has coverage rows (409), because they were built for that level.
- A survey has one schedule. Where legacy data has two, the lowest ID is read and saved, and a save deletes the others.

### Owners

`PUT` sends `primaryRoleId` and 1 to 999 distinct `secondaryRoleIds` that do not include the primary. A role that is not already an owner of that type must be a role of the survey's department (400). Stored owners sent again are kept as they are. `GET` returns role IDs only; role names and geo levels come from the department roles endpoint.

### Coverage

What can be picked depends on the geo level of the schedule (409 without a selectable one). A center schedule takes regions, center types and centers; a zone schedule also takes zones; a region schedule takes regions only.

`POST .../coverage/options` takes `regionIds`, `centerTypeIds` and `centerIds` in the body (`{}` for nothing picked) and returns `regions`, `centerTypes`, `centers` and `zones`. It only reads; it is a `POST` because hundreds of picked IDs do not fit a URL. Centers narrow to the picked regions and types. Zones narrow to the picked centers, else to the centers of the picked types, else to the picked regions.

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

### Clone

`POST /surveys/{id}/clone` takes `name` (required, 250) and, in one transaction, copies the survey into a new one in the same department:

- The survey row with every column except the name. The copy is inactive.
- Active questions (order, required and conditional flags, remarks, section, `LayoutRow`) and their validations.
- Field rules with their conditions, actions, branches (endings included), effects and on/off state.
- The schedule (the lowest ID where there are two), owners and coverage.

Assignments, occurrences and responses are not copied. Stored values are copied without new validation, so any legacy survey can be cloned. A translated name in `LanguageMetadata` is copied unchanged.

### Assignment

Only a published `Karyakar Report` survey with a schedule (known frequency), a primary owner and coverage can be assigned; otherwise all three routes answer 409 naming what is missing (400 when the owner type codes are missing). The steps are checked directly, because surveys published by the legacy app may lack them.

A period is a month, `yyyy-MM`. `GET .../assignment/periods` lists each with its `dates` and `assignedDates`, without calling MIS. At most 600 months from the schedule's start month are listed. As in the legacy app, a term schedule's whole terms are counted in calendar months, so the last term listed may end after the schedule's end date.

| Frequency (code name) | Months offered | Dates in a month |
| --- | --- | --- |
| `Monthly` | Start month through end month | Last day |
| `Quarterly` | Last month of each calendar quarter from the start date's to the end date's | Last day |
| `Term` | Last month of each whole 4-month term counted from the start date | Last day |
| `One Time Only` | The end date's month | Last day |
| `Weekly` | Months with a date | Every Sunday from start to end date |
| `Bi Weekly` | Months with a date | The month's first and third Sunday, from start to end date |

`preview` and the assignment take `periods` (1 to 1000, distinct, each listed; else 400). Both also need a division MIS knows (400) and a Region, center or zone schedule level (409). One request holds at most 100,000 report dates (matched assignments times chosen dates) and 100,000 secondary owners (400 otherwise).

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
- Secondary: each position of a secondary role one of whose assigned hierarchy names is contained in one of the primary's (plain, case-sensitive text, as in the legacy app).

The assignment reads MIS, then locks the survey. If the department, schedule, owners or coverage changed in between, nothing is written (409). It adds the missing `SurveyAssignment`, `SurveyAssignmentOwner` and `SurveyOccurrence` rows (due date 5 days after the end date) and never updates or removes one, so repeating it is harmless; it calls MIS and so is not `[Idempotent]`. When no covered entity has a primary position the answer is 409; `preview` answers 200 with zero counts.

Both return the dates, totals (`coveredEntityCount`, `assignableEntityCount`, `primaryPositionCount`, `vacantPositionCount`, `newAssignmentCount`, `newOwnerCount`, `newOccurrenceCount`, `existingOccurrenceCount`, `ignoredCoverageRowCount`) and one entry per covered entity.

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

Publish answers 409 naming the blocking issues. A published survey stays published when a later edit breaks a check; `progress` shows it.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) is a placeholder: confirm the ASM code before deploying. Clone and assignment use the legacy codes `SURCLON` (`ModuleCode.CloneSurvey`) and `SURASG` (`ModuleCode.SurveyAssignment`). `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md).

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
| Infrastructure | [SurveyRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyRepository.cs), [SurveyTemplateRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTemplateRepository.cs), [SurveyTemplateRegularExpressionRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyTemplateRegularExpressionRepository.cs), [migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-120000-GSS-006-SurveyTemplate-LayoutRow.sql), [rule switch migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261128-100000-GSS-009-SurveyFieldRule-IsActive.sql) |
| Api | [SurveyController.cs](../../src/GSS.Api/Controllers/SurveyController.cs), [SurveyQuestionController.cs](../../src/GSS.Api/Controllers/SurveyQuestionController.cs), `ModuleCode.Surveys` in [AsmPermission.cs](../../src/GSS.Api/Authorization/AsmPermission.cs) |
| Field rules | [SurveyFieldRuleController.cs](../../src/GSS.Api/Controllers/SurveyFieldRuleController.cs), [SurveyFieldRuleService.cs](../../src/GSS.Business/Services/SurveyFieldRuleService.cs), [SurveyFieldRuleCheck.cs](../../src/GSS.Business/Helpers/SurveyFieldRuleCheck.cs), [SurveyFieldRuleRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyFieldRuleRepository.cs) and its condition, action, branch and effect repositories; [SurveySectionLayout.cs](../../src/GSS.Business/Helpers/SurveySectionLayout.cs), [SurveyRuleEndings.cs](../../src/GSS.Business/Helpers/SurveyRuleEndings.cs), [SurveyRuleEffectTypes.cs](../../src/GSS.Business/Helpers/SurveyRuleEffectTypes.cs), [branch migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261207-120000-GSS-021-SurveyFieldRule-Branches.sql), [effect migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261207-140000-GSS-022-SurveyFieldRule-Effects.sql) |
| Languages | [SurveyLanguageController.cs](../../src/GSS.Api/Controllers/SurveyLanguageController.cs), [SurveyLanguageService.cs](../../src/GSS.Business/Services/SurveyLanguageService.cs), [SurveyTranslations.cs](../../src/GSS.Business/Helpers/SurveyTranslations.cs) |
| Progress and publishing | [SurveyPublishController.cs](../../src/GSS.Api/Controllers/SurveyPublishController.cs), [SurveyProgressService.cs](../../src/GSS.Business/Services/SurveyProgressService.cs) |
| Schedule and owners | [SurveyScheduleController.cs](../../src/GSS.Api/Controllers/SurveyScheduleController.cs), [SurveyScheduleService.cs](../../src/GSS.Business/Services/SurveyScheduleService.cs), [SurveyOwnerController.cs](../../src/GSS.Api/Controllers/SurveyOwnerController.cs), [SurveyOwnerService.cs](../../src/GSS.Business/Services/SurveyOwnerService.cs), [SurveyGeoLevels.cs](../../src/GSS.Business/Helpers/SurveyGeoLevels.cs), [SurveyReport.cs](../../src/GSS.Business/Helpers/SurveyReport.cs) |
| Clone | [SurveyCloneService.cs](../../src/GSS.Business/Services/SurveyCloneService.cs) |
| Assignment | [SurveyAssignmentController.cs](../../src/GSS.Api/Controllers/SurveyAssignmentController.cs), [SurveyAssignmentService.cs](../../src/GSS.Business/Services/SurveyAssignmentService.cs), [SurveyAssignmentCalendar.cs](../../src/GSS.Business/Helpers/SurveyAssignmentCalendar.cs), [SurveyCoveredEntities.cs](../../src/GSS.Business/Helpers/SurveyCoveredEntities.cs), [SurveyOwnerMatching.cs](../../src/GSS.Business/Helpers/SurveyOwnerMatching.cs), [SurveyAssignmentPlan.cs](../../src/GSS.Business/Helpers/SurveyAssignmentPlan.cs), [SurveyAssignmentRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyAssignmentRepository.cs) and its owner and occurrence repositories, [index migration](../../src/GSS.Infrastructure/DbUp/Migrations/20261126-180000-GSS-008-Survey-Assignment-Indexes.sql) |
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
| A clone dropped the anonymity, language and data dump settings and kept the Active status | Every setting is copied; the clone is inactive and the caller names it |
| Cloning a missing survey reported success | 404 |
| Any Karyakar Report survey could be assigned, and success was reported when nobody was | Published and complete surveys only; a preview; 409 when nobody can be assigned |
| Weekly and bi-weekly dates could fall outside the schedule | Only dates from the start to the end date |
| Assignment saved row by row | One transaction under the survey lock |
| The same secondary owner could be added twice | Once per assignment, position and person |
| "Every" entity came from a child entity call without parents | The division's entity list |

## Testing

- Unit: `SurveyLayoutTests` (row rules), `SurveyFieldRuleCheckTests` (rule rows, branches and effects), `SurveyRuleEndingValidator` cases in `SaveSurveyFieldRuleValidatorTests`, `SurveyTranslationsTests` (stored JSON), `SurveyGeoLevelsTests`, `SurveyCoverageExpansionTests` (selection to rows), `SurveyAssignmentCalendarTests` (dates), `SurveyCoveredEntitiesTests` (rows to entities), `SurveyOwnerMatchingTests`, `SurveyAssignmentPlanTests`, and a service, validator and controller test class for each part (`Survey*ServiceTests`, `*ValidatorTests`, `Survey*ControllerTests`).
- Integration (needs SQL Server): `SurveyRepositoryIntegrationTests` (including the survey lock), `SurveyTemplateRepositoryIntegrationTests`, `SurveyLayoutMigrationIntegrationTests`, `SurveyFieldRuleRepositoryIntegrationTests`, `SurveyReportRepositoryIntegrationTests`, `SurveyAssignmentRepositoryIntegrationTests`, `SurveyQuestionApiIntegrationTests`, `SurveyPublishApiIntegrationTests`, `SurveyReportApiIntegrationTests` and `SurveyCloneAssignApiIntegrationTests` (end to end, with ASM permission, department scope and MIS data faked).

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **Survey-taking app**: it must read `LayoutRow`, or two-per-row shows only in the builder, and skip rules with `IsActive = 0`, or a rule switched off still shows and hides questions there. It never reads branches or effects, so it shows every section, never ends early, and never requires, disables or fills in a question by rule.
- **Branches are not enforced on save**: like hidden questions (D1), the API stores the answers it is sent; only the renderer leaves out the sections a rule hides or skips.
- **Effects are not enforced on save**: required answers are checked in the browser only (Q5), so a rule's `Require` is too, and the API stores an answer to a question a rule disables, or one changed from a set value.
- **Module codes**: `SUR` is unconfirmed; `SURCLON` and `SURASG` must exist in ASM for this application.
- **Deleted surveys keep their questions and rules**: their `SurveyTemplate` and rule rows stay active, so those questions and sections still cannot be deleted.
- **MIS contracts**: geo level, entity type, entity, child entity and owner position requests follow the legacy client and have not been run against MIS.
- **MIS response size**: `Entity?divId=` for the largest division, and the positions of 100 owner roles, must fit the 10 MB response limit; check before deploying.
- **Secondary owner matching**: it is plain text containment, so "Zone 1" also matches "Zone 10".
- **Nothing is unassigned**: assigning again never removes owners, assignments or dates that no longer apply.
- **Assignment size**: the 100,000 limit counts stored dates too, so a large survey is assigned a few periods at a time. A request near the limit has not been timed against a production-sized database.
- **Coverage is not re-checked**: rows at another level than the schedule's (legacy data) are listed as stored and count for the `coverage` step.
- **Legacy division**: the legacy app took the division from the signed-in user; the API takes it from the survey's department.
- **Legacy rules**: a rule on a question no longer on the survey blocks publishing until it is edited, switched off or deleted.
- **Basic information on a published survey**: edits apply at once and are not re-checked.
- **Assigned or answered stays so**: no endpoint removes assignments or collected answers, so such a survey can never be deleted here; unpublish it instead.
- **No database uniqueness**: "a question once per survey" is enforced under the survey lock by this API only.
- **Department change**: owners and the schedule stay as they were; save both again after a move, because progress does not compare them with the new department. Coverage rows left by a change of assignment type block the move until the type is changed back and they are removed.
- **Question bank edits**: the type and department of a question a survey uses cannot change ([questions-feature.md](questions-feature.md)). Changing its text is not refused; the UI warns before a question change, and `progress` reports the choices that went missing. A question that surveys use keeps its responses ([question-responses-feature.md](question-responses-feature.md)). The text and department of a response that surveys use cannot change, nor can the response be deleted ([responses-feature.md](responses-feature.md)).
- **Legacy writes**: the legacy app does not take the survey lock, so assigning from both apps at once can duplicate assignment rows.

## References

- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and the caller headers
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]`
- [dbup-migrations.md](../guides/dbup-migrations.md) for the migration rules
- [survey-sub-types-feature.md](survey-sub-types-feature.md) for the classification a survey belongs to
- [survey-design-feature.md](survey-design-feature.md) for the Design step
- [survey-render-feature.md](survey-render-feature.md) for drawing a survey in one request
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
