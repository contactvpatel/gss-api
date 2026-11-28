# Survey Wizard API Design

Status: phases 1 and 2 are built. Phase 3, written from the legacy source and a production database script (see
[Phase 3 Evidence](#phase-3-evidence)), is approved.
[Phase 4](#phase-4) (Clone and Assign) is approved and built. The UI design (B + C) and API approach 1 are approved.

## Intent

Replace the survey list and multi-step survey wizard of the legacy MVC app (`SurveyController`) with a REST API in
GSS API, shaped for the approved UI: a step checklist for the whole survey, with a builder canvas on the Questions step
where existing questions are picked from the question bank and arranged one or two per row.

Wireframes (private): <https://claude.ai/artifact/Bow6YNpAoRT32Kg4v42qxs#page-combined>

## Goals

- Create and edit a survey step by step, in any order, with every step saved to the database.
- Stop and resume at any time, from any device.
- Arrange questions in rows of one or two, per section.
- Tell the UI which steps apply, which are complete, and why a survey cannot be published yet.
- Keep the legacy app working against the same database while both run.

## Non-goals

- No Angular UI in this work.
- No creating or editing questions, responses, sections or regular expressions from the survey APIs.
- No change to the survey-taking (respondent) application.
- No clone or assign before [Phase 4](#phase-4).
- No draft copy or versioning of a published survey. No `ETag` or `If-Match` (the project's last-write-wins rule).

## Anti-goals

The work has failed if any of these happen, even with all endpoints in place:

- An existing survey opens with a different question order or section grouping than the legacy app shows.
- Existing field rules or coverage can no longer be edited because new validation rejects old data.
- Wizard progress depends on server session state.

## Constraints

- All conventions in `CLAUDE.md` apply: Clean Architecture slices, `Response<T>`, `Result<T>`, `EntityServiceBase`
  hooks, `[AsmAuthorize]`, `[ClientCache]` on GETs, `[Idempotent]` on create routes, route constraints, soft delete,
  injected `TimeProvider`, set-based batch writes capped at `BatchLimits.MaxBatchSize` (1000).
- Tables already exist (migration `GSS-002`) and are shared with the legacy app. Schema changes follow expand/contract.
- Access is scoped to the caller's manageable departments. A survey outside them answers 404, the same as a missing one.
- External (MIS) calls happen before a transaction. An `[Idempotent]` action cannot call MIS.

## Approaches

| Approach | Trade-off |
| --- | --- |
| **1. Resource per step (chosen)** | Matches the tables and repository conventions, resumable, independent of UI layout. More endpoints. |
| 2. One survey document (`PUT` the whole survey) | Few endpoints, but the client holds the draft, payloads are large and nested rows are hard to diff. |
| 3. JSON draft table copied on publish | Published surveys stay untouched while edited, but needs a new table and a second mapping. |

## Delivery Phases

Each phase ships on its own and gets its own implementation plan.

| Phase | Scope | Blocked by |
| --- | --- | --- |
| 1 | List, basic info, lookups, question bank, questions, layout, regex validations | Nothing (module code to confirm) |
| 2 | Field rules, languages, progress, publish and unpublish | Nothing |
| 3 | Schedule, owners, coverage (Karyakar Report) | Nothing (MIS contracts read from the legacy source) |
| 4 | Clone, assign (Karyakar Report) | Nothing |

## Shared Behavior

- Base route: `api/v{version}/surveys`.
- ASM module: new `ModuleCode.Surveys` (code to confirm, see [Open Items](#open-items)). Reads need View, `POST /surveys`
  needs Create, `DELETE /surveys/{id}` needs Delete, every other write needs Update.
- Child routes answer 404 when the child does not belong to the survey in the route.
- Writes that touch several rows run in one transaction. Writes to a survey's questions, layout or rules first take an
  update lock on the `dbo.Survey` row, so two writers on one survey run one after the other.
- Survey edits apply immediately, including to a published (active) survey, as in the legacy app.
- Lookup codes are matched by `CodeGroup.Name` and `Code.Name`, as seeded.

## Phase 1

### Phase 1 Endpoints

| Method and route | Success | Errors |
| --- | --- | --- |
| `GET /surveys` | 200, surveys of manageable departments ordered by name, `[]` if none | 403 |
| `GET /surveys/lookups` | 200, code lists | 403 |
| `GET /surveys/{id}` | 200 | 403, 404 |
| `POST /surveys` `[Idempotent]` | 201, inactive survey | 400, 403, 404 |
| `PUT /surveys/{id}` | 204, null fields unchanged | 400, 403, 404, 409 |
| `DELETE /surveys/{id}` | 204, also when already deleted | 403, 404 |
| `GET /surveys/{id}/available-questions` | 200 | 403, 404 |
| `GET /surveys/{id}/questions` | 200, in layout order | 403, 404 |
| `POST /surveys/{id}/questions` `[Idempotent]` | 201, the added questions | 400, 403, 404, 409 |
| `PUT /surveys/{id}/questions/{surveyTemplateId}` | 204 | 400, 403, 404 |
| `DELETE /surveys/{id}/questions/{surveyTemplateId}` | 204 | 403, 404, 409 |
| `PUT /surveys/{id}/layout` | 204 | 400, 403, 404, 409 |

No paging on the list, matching the other features.

### Basic Info

Fields: `name` (required, 250), `description` (required, 512), `departmentId`, `surveySubTypeId`,
`surveyAssignmentTypeId`, `surveyAnonymousTypeId`, `allowDeletedQuestionResponseInDataDump`.

Read-only in these requests: `isActive` (changed by publish and unpublish), language fields (languages step).

The list item adds `surveySubTypeName`, `assignmentTypeName`, `isActive` and `lastUpdated`. `GET /surveys/{id}` also
returns the derived `surveyTypeId`, so the UI can fill its type picker. Department names come from the existing MIS
endpoints.

Rules:

- The department is manageable by the caller (else 404).
- The sub-type is active and its survey type belongs to the survey's department (400).
- Assignment and anonymity codes are active codes of `SurveyAssignmentTypeId` and `SurveyAnonymousTypeId` (400).
- Survey names are not unique (the legacy data has duplicates).
- Changing the department while the survey has questions is a 409, because questions and sections belong to a department.
- A new survey has `IsActive = 0` and `EnableMultiLanguage = 0`.
- Delete soft-deletes the survey row only.

### Lookups

One response holding the active codes (`codeId`, `name`, display order) of: `SurveyAssignmentTypeId`,
`SurveyAnonymousTypeId`, `PrimaryLanguageId`, `SurveyFrequencyTypeId`, `SurveyOwnerTypeId`, `ActionId`,
`LogicalOperatorId`, `ComparisonOperatorId`.

### Question Bank

`available-questions` returns the active questions of the survey's department that are not on the survey, each with
`questionId`, `name`, `questionTypeId`, `questionTypeName` and its responses (`responseId`, `name`, `displayOrder`).
Search and type filtering happen in the client. Read the data with a fixed number of queries.

### Survey Questions

Each item: `surveyTemplateId`, `questionId`, `name`, `questionTypeId`, `isMandatory`, `sectionId`, `remarks`,
`row` (1-based, computed), `responses`, `validations` (`surveyTemplateRegularExpressionId`, `regularExpressionId`,
`name`, `validationMessage`).

- **Add** takes `questionIds` (1 to the batch cap, distinct) and an optional `sectionId`. Questions are placed after
  the section's last question (at the end when it has none) in the given order, one per row, optional (`IsMandatory = 0`), `IsConditional = 0`. Each question is in
  the survey's department (400) and not already on the survey (409). The section is an active section of that department
  (400). To drop a question at a position, the client adds it and then saves the layout.
- **Update** replaces the settings: `isMandatory`, `remarks` (250) and `validations`. Each validation names an active
  regular expression, listed once, with a message (required, 500). Validations left out are soft-deleted. Section and
  position are changed only through the layout.
- **Delete** soft-deletes the template row and its validations. A question used by an active field rule of the survey is
  a 409 naming the rules.

### Layout

Request: the whole layout, in order.

```json
{
  "rows": [
    { "sectionId": 12, "surveyTemplateIds": [101, 102] },
    { "sectionId": 12, "surveyTemplateIds": [103] },
    { "sectionId": null, "surveyTemplateIds": [104] }
  ]
}
```

Rules:

- Each row holds one or two questions (400).
- The rows of one section, including "no section", are contiguous (400). A section already split in the stored order
  may stay split, but not into more parts.
- Every active template ID of the survey appears exactly once. Otherwise the survey changed meanwhile: 409.
- A section is an active section of the survey's department, or the one the question already has (400).

Storage, in one set-based update:

- `QuestionOrder`: 1, 2, 3... across the whole survey, left before right.
- `SectionId`: the row's section.
- New column `SurveyTemplate.LayoutRow int NULL`: the row number for both questions of a two-question row, null for a
  single question.

Reading rows: sort by `QuestionOrder`, then `SurveyTemplateId`. Two **consecutive** questions share a row when they have
the same non-null `LayoutRow` and the same section. Anything else is a row of its own. This keeps legacy data correct
(all null) and stays sensible after the legacy app reorders, adds or deletes questions, which it does without knowing
about `LayoutRow`.

Sections have no order of their own. A section appears where its first question is.

Client behavior from the approved design, not stored: phones show one question per row (left first), and an empty second
slot exists only while editing. A saved row with one question is full width.

### Migration

`yyyyMMdd-HHmmss-GSS-006-SurveyTemplate-LayoutRow.sql` adds the nullable column, guarded so it can run again. Add it to
`KnownScripts` in `MigrationScriptTests`. No stored procedure or view needs to change for a nullable column.

Check first: `SchemaDesignIntegrationTests` forbids `datetime` columns and unindexed foreign keys, and the legacy-shaped
tables appear to have both. Run it before changing anything so existing failures are not mistaken for new ones.

## Phase 2

### Phase 2 Endpoints

| Method and route | Success | Errors |
| --- | --- | --- |
| `GET /surveys/{id}/rules` | 200, rules with conditions and actions | 403, 404 |
| `POST /surveys/{id}/rules` `[Idempotent]` | 201 | 400, 403, 404 |
| `PUT /surveys/{id}/rules/{ruleId}` | 204, whole rule replaced | 400, 403, 404 |
| `DELETE /surveys/{id}/rules/{ruleId}` | 204 | 403, 404 |
| `GET /surveys/{id}/languages` | 200 | 403, 404 |
| `PUT /surveys/{id}/languages` | 204 | 400, 403, 404 |
| `GET /surveys/{id}/progress` | 200 | 403, 404 |
| `POST /surveys/{id}/publish` | 204, `IsActive = 1` | 403, 404, 409 |
| `POST /surveys/{id}/unpublish` | 204, `IsActive = 0` | 403, 404 |

### Field Rules

Body: `name` (required, 50), `logicalOperatorId`, `conditions` (`questionId`, `comparisonOperatorId`, `responseId` or
`responseValue` up to 500), `actions` (`questionId`, `actionId`). `name` and `responseValue` accept only code page 1252
characters, because the columns are `varchar`.

A rule always needs at least one condition and one action (at most 1000 of each). The logical operator is an active code
when new or changed.

A requested row equal in every value to a stored row of the rule is **unchanged**: the stored row is kept, and none of
the checks below apply to it, so old data stays editable. Each stored row matches one requested row. A blank and a
missing `responseValue` are equal. Unmatched stored rows are soft-deleted; unmatched requested rows are new:

- The question is on the survey.
- The operator or action is an active code of its group.
- `Multiple CheckBox` questions allow `Contains` and `Not Contains`. Others allow `Equal` and `Not Equal`.
- A question with responses needs a `responseId` that belongs to it, and no value. Others need only a `responseValue`.
- A question has one action in a rule, and is not both a condition and an action of it.

Delete soft-deletes the rule with its conditions and actions. The API never writes `SurveyTemplate.IsConditional`.

`GET` returns each rule's rows with their IDs, question text and response name, ordered by rule name.

### Languages

`enableMultiLanguage` (required), `primaryLanguageId` (an active `PrimaryLanguageId` code, required when enabled) and
`translations` (required when enabled, may be empty), keyed by language code (`gu` only), each with `name` (required,
250) and `description` (required, 512). A translation is allowed whatever the primary language is.

Stored in `Survey.LanguageMetadata` as `{"gu":{"Name":"...","Description":"..."}}`, unescaped as the legacy app writes
it. Unreadable stored text reads as no translations. Properties and languages the API does not know are preserved.

Switching multi-language off clears the primary language and stores `{}`.

Question and section translations stay on their own pages.

### Progress and Publish

`progress` returns `canPublish`, `isActive` and one entry per step: `key`, `applicable`, `blocksPublishing`, `status`
(`complete`, `incomplete`, `optional`) and `issues`.

| Step | Applies | Issue when | Blocks publishing |
| --- | --- | --- | --- |
| `basicInfo` | Always | The sub-type is no longer active in the department | Yes |
| `questions` | Always | No questions | Yes |
| `rules` | Always (optional) | A rule lacks a condition or action, or uses a question not on the survey | Yes |
| `languages` | Always (optional) | Enabled without a primary language | Yes |
| `schedule` | Karyakar Report | No schedule | No, until phase 3 |
| `owners` | Karyakar Report | Not exactly one primary owner | No, until phase 3 |
| `coverage` | Karyakar Report | No coverage rows | No, until phase 3 |

Phase 2 reads the last three from the tables, which the legacy app fills until phase 3.

Publish returns 409 with the blocking issues when `canPublish` is false. Publishing a published survey, or unpublishing
an unpublished one, succeeds and writes nothing. Editing a published survey so that a check fails is allowed. It stays
published and `progress` shows the issue.

### Phase 2 Evidence

Counted on a production database script, 2026-11-26.

| Finding | Effect on the design |
| --- | --- |
| Translations are `{"gu":{"Name","Description"}}`; longest 32 and 201 characters | Shape and limits confirmed |
| No survey with multi-language off keeps a translation | Switching off clears them |
| Surveys with primary language Gujarati have `gu` translations | Not rejected |
| `IsConditional` is 0 on all 5,688 survey questions, rule targets included | Never written |
| Live rules include actions on questions not on the survey, repeated actions, `Equal` on `Multiple CheckBox`, and removed responses | Unchanged rows are accepted |
| 10 of 31 active Karyakar Report surveys have no primary owner | Karyakar steps do not block publishing yet |
| 13 of 159 active surveys have a rule using a question not on the survey | They stay published; republishing needs the rule fixed |

## Phase 3

Covers the three Karyakar Report steps. It follows approach 1: one resource per step. For coverage the server expands
the user's selection into rows, as the legacy app does; letting the client send rows would mean validating every
combination of level, type and entity.

### Phase 3 Endpoints

| Method and route | Success | Errors |
| --- | --- | --- |
| `GET /surveys/{id}/schedule` | 200, `schedule` (null when none) and the selectable `geoLevels` | 403, 404 |
| `PUT /surveys/{id}/schedule` | 204, created or replaced | 400, 403, 404, 409 |
| `GET /surveys/{id}/owners` | 200, `primaryRoleId` (null when none) and `secondaryRoleIds` | 403, 404 |
| `PUT /surveys/{id}/owners` | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/coverage` | 200, `scheduleGeoLevelId` and rows with MIS names | 403, 404 |
| `POST /surveys/{id}/coverage/options` | 200, picker lists for the schedule's level; reads only | 400, 403, 404, 409 |
| `POST /surveys/{id}/coverage` | 200, `added` and `skipped` counts | 400, 403, 404, 409 |
| `DELETE /surveys/{id}/coverage/{surveyEntityId}` | 204, also when already deleted | 403, 404 |

Reads need View, writes need Update. Every write locks the survey first. A write on a survey whose assignment type is
not `Karyakar Report` is a 409; reads work for any survey. MIS failures answer 502, 503 or 504 as elsewhere.

### MIS Data

The division is that of the survey's department, taken from the MIS department list (if MIS does not know the
department: 400 on writes and options, empty lists and null names on other reads). All calls happen before the transaction.

| Data | Request | Cached |
| --- | --- | --- |
| Geo levels (`divId`, `geoLevelId`, `geoLevel`) | `Division/GeoLevel` | 24 h |
| Entity types (`divId`, `geoLevelId`, `entityTypeId`, `entityType`) | `Division/EntityType` | 24 h |
| Entities (`entityId`, `divId`, `name`, `geoLevelId`, `typeId`) | `Entity?divId=` | 24 h per division |
| Child entities | `Entity/Children?entityId=&childGeoLevelId=&childTypeId=` (IDs repeated; 404 means none) | No |
| Department roles | Already built | As today |

`EntityType` and `EntityChildren` are new `MisService:Endpoint` settings. Roles gain `geoLevelId` and `geoLevel`, so
the UI can group the owner picker as the legacy app does.

Levels are matched by name within the division: `Region`; the center level (`Center` or `Center/Hari Mandir`); the zone
level (`Zone` or `Parasabha`).

### Schedule

Body: `geoLevelId`, `startDate`, `endDate` (dates), `surveyFrequencyTypeId`, `allowOnDemandSurveyCreation`.

- `startDate` is before `endDate`, as the legacy app requires.
- A new or changed frequency is an active `SurveyFrequencyTypeId` code.
- A new or changed geo level is a Region, center or zone level of the division. An unchanged stored level is kept.
- Changing the geo level while the survey has coverage rows is a 409. The user removes coverage first.
- One schedule per survey. Where the legacy data has two, the lowest ID is read and saved, and a save soft-deletes
  the others.

`geoLevels` in the `GET` lists only the selectable levels.

### Owners

Body: `primaryRoleId` and `secondaryRoleIds` (at least one, distinct, not containing the primary), as the legacy app
requires.

- A role not already stored with that owner type is a role of the survey's department (400). Stored ones are accepted.
- A stored owner with the same type and role is kept. Others are soft-deleted, new ones added.
- `GET` returns IDs only; the UI takes names from the department roles endpoint.

### Coverage

`GET` returns `surveyEntityId`, `geoLevelId`, `entityTypeId`, `entityId` and the three names (null where MIS no longer
knows the ID). A null `entityId` means all.

`options` (a `POST` since the Phase 4 follow-up, because hundreds of picks do not fit a URL) takes optional
`regionIds`, `centerTypeIds` and `centerIds` in the body and returns `regions`, `centerTypes`, `centers`
and `zones`; lists that do not apply to the level are empty. Centers narrow to the picked regions and types. Zones
narrow to the picked centers, else to the picked regions and types.

`POST` takes `regionIds`, `centerTypeIds`, `centerIds`, `zoneIds`. A missing or empty list means "all".

- The survey has a schedule with a Region, center or zone level (409).
- A list that does not apply to the level is empty: Region schedules take only regions, center schedules no zones (400).
- Every picked ID exists in MIS at the matching level of the division (400). Lists are distinct. As in the legacy app,
  a picked center or zone need not lie inside a picked region.
- At most 1000 resulting rows (400).
- Rows already present are skipped, so a retry is harmless. The action calls MIS, so it cannot be `[Idempotent]`.

Expansion is a pure function with a table-driven test. It reproduces the legacy nested conditions; the first matching
line wins:

| Schedule level | Selection | Rows (geo level, entity type, entity) |
| --- | --- | --- |
| Zone | Zones picked | (zone, -, each zone) |
| Center or zone | Centers picked | (center, -, each center) |
| Center | Center types picked, no regions | (center, each type, -) |
| Zone | Center types picked, no regions | Rejected, 400 |
| Center or zone | Center types and regions picked | (region, each type, each region) |
| Any | Regions picked | (region, -, each region) |
| Any | Nothing picked | (schedule level, -, -) |

The rejected line is a legacy fault: on a zone schedule the legacy assignment ignores (center, type, -) rows, so nobody
would be assigned. The message asks for regions, centers or zones as well.

### Publishing

`schedule`, `owners` and `coverage` now block publishing for Karyakar Report surveys, with the same issues as phase 2.
Published surveys that fail a check stay published; publishing them again needs the fix.

### Phase 3 Migration

One guarded script adds an index on `SurveyId` to `SurveySchedule`, `SurveyOwner` and `SurveyEntity`, and removes the
three foreign keys from the schema test's exemption list.

### Phase 3 Evidence

Counted on a production database script, 2026-11-26.

| Finding | Effect on the design |
| --- | --- |
| All 29 live schedules start before they end | The legacy date rule is safe |
| 1 of 28 surveys has two live schedules | Lowest ID wins, others removed on save |
| Schedules use five geo level IDs; names are only in MIS | An unchanged stored level is always accepted |
| All 21 surveys with owners have one primary and at least one secondary, never the same role | Legacy owner rules kept |
| 25 of 30 live coverage rows mean "all" | Coverage rows are shown and kept, never re-expanded |
| 1 survey has an "all" row at a level other than its schedule's | Not rejected; shown as stored |
| 10 of 31 active Karyakar Report surveys have no primary owner | They stay published until republished |

## Phase 4

Status: built. Covers the two list actions, Clone and Assign, written from the legacy
`SurveyRepository.Clone` and `SurveyAssignmentService`.

Wireframes (private): <https://claude.ai/artifact/Bow6YNpAoRT32Kg4v42qxs#page-clone-assign>

### Phase 4 Approaches

| Approach to Assign | Trade-off |
| --- | --- |
| **Preview, then assign (chosen)** | The user sees skipped centers and counts before anything is written. Two endpoints, MIS read twice. |
| Save with a summary | One endpoint and the legacy dialog, but problems show only after the rows exist. |
| Background job | Suits very large surveys, but needs a job table, a worker and status polling. |

Clone has one sensible way (builder's choice of queries): copy the rows in one transaction. A stored procedure would
add a database object for no gain.

Also chosen: the clone is an inactive draft with an editable name; Weekly and Bi Weekly dates stay inside the schedule;
only published surveys can be assigned.

### Phase 4 Endpoints

| Method and route | Success | Errors | Permission (Access) |
| --- | --- | --- | --- |
| `POST /surveys/{id}/clone` | 201, the new survey, with `Location` | 400, 403, 404 | `SURCLON` |
| `GET /surveys/{id}/assignment/periods` | 200, months that can be assigned | 400, 403, 404, 409 | `SURASG` |
| `POST /surveys/{id}/assignment/preview` | 200, what an assignment would add | 400, 403, 404, 409 | `SURASG` |
| `POST /surveys/{id}/assignment` | 200, what was added | 400, 403, 404, 409 | `SURASG` |

A survey outside the manageable departments is a 404. MIS failures answer 502, 503 or 504. The two module codes are the
legacy ones.

### Clone

Body: `name`, with the rules of survey create. The UI pre-fills `Clone - {source name}`, cut to 250 characters.

- The source is locked, and everything is written in one transaction. The route is `[Idempotent]`.
- The new survey takes every column of the source except the name. It is inactive, and the caller is its creator.
- Copied (active rows only): questions with order, required flag, conditional flag, remarks, section and `LayoutRow`;
  their validations; field rules with conditions and actions; the schedule (lowest ID when there are two); owners;
  coverage.
- Not copied: assignments, assignment owners, occurrences, responses.
- Stored values are copied as they are, without new validation, so any legacy survey can be cloned.

Legacy faults not carried over: anonymity, language and data dump settings were dropped; the clone kept the Active
status; a missing survey reported success.

### Assignment Eligibility

The three assignment routes answer 409, naming the reason, unless the survey is a Karyakar Report, is published, and
has a schedule with a known frequency, a primary owner and coverage. The three steps are checked directly because older
published surveys lack them. Preview and assign also need a Region, center or zone schedule level of the division (409).
As on the phase 3 steps, a department MIS does not know and missing owner type codes are a 400.

### Periods

A period is a month, `yyyy-MM`. The `GET` returns, oldest first, `period`, its `dates` and `assignedDates` (those any
assignment of the survey already has). Frequencies are matched by code name. It does not call MIS. Months are
offered for at most 600 months from the start month, so a mistyped end date cannot produce an endless list.

| Frequency | Months offered | Dates in a month |
| --- | --- | --- |
| Monthly | Start month through end month | Last day |
| Quarterly | Last month of each calendar quarter from the start date's to the end date's | Last day |
| Term | Last month of each whole 4-month term counted from the start date | Last day |
| One Time Only | The end date's month | Last day |
| Weekly | Months with a date | Every Sunday from start to end date |
| Bi Weekly | Months with a date | The month's first and third Sunday, from start to end date |

Term terms are counted in calendar months as the legacy app does, so the last offered term may end after the schedule's
end date (confirmed: keep).

Preview and assign take `periods` (at least one, distinct, each offered; else 400).

### Covered Entities

Coverage rows turn into entities at the schedule's level, as in the legacy app. Levels are matched by name as in phase 3.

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

Any other row covers nothing and is counted as ignored. "Every ... of the division" comes from the cached entity list;
children come from `Entity/Children`. An entity covered twice counts once.

### Owners and People

- New MIS read, not cached: `Position?roleId=` (repeated, at most 100 per request; 404 means none), returning
  `positionId`, `roleId`, `entityId`, `personId` (null when vacant) and `assignedEntity[].hierarchyName`.
- Primary: the positions of the primary owner role whose `entityId` is a covered entity.
- Secondary: a position of a secondary role is added to a primary position when one of the primary's hierarchy names
  contains one of its own, as in the legacy app. Blank names never match.
- A position and person pair counts once.

### Assigning

MIS is read before the transaction. Inside it the survey is locked and the survey, schedule, owners and coverage are
read again; a difference is a 409 and nothing is written.

- One `SurveyAssignment` per covered entity and primary position and person. An active one is reused; a new one takes
  the schedule's geo level and the primary owner type.
- Each gets its missing `SurveyAssignmentOwner` rows and its missing `SurveyOccurrence` rows (end date as above, due
  date 5 days later).
- Nothing is updated or removed, so running it again is harmless. The route calls MIS, so it is not `[Idempotent]`.
- When no covered entity has a primary position, assign answers 409. Preview answers 200 with zero counts.
- One request holds at most 100,000 report dates (matched assignments times chosen dates) and 100,000 secondary owners,
  else preview and assign answer 400. Added after the final review, so one request cannot hold the survey lock for a
  very long transaction.

Preview and assign return the same shape: `dates`, `coveredEntityCount`, `assignableEntityCount`,
`primaryPositionCount`, `vacantPositionCount`, `newAssignmentCount`, `newOwnerCount`, `newOccurrenceCount`,
`existingOccurrenceCount`, `ignoredCoverageRowCount`, and `entities` ordered by name, each with `entityId`, `name`,
`primaryPositionCount`, `vacantPositionCount`, `secondaryOwnerCount`, `newOccurrenceCount` and
`existingOccurrenceCount`. `dates` are the chosen periods' dates. "New" counts are rows an assignment would add;
`existingOccurrenceCount` counts planned dates already stored. `secondaryOwnerCount` counts the matched secondary
positions and persons, stored or not. A covered entity is assignable when it has a primary position.

### Phase 4 Migration

One guarded script indexes `SurveyAssignment.SurveyId`, `SurveyAssignmentOwner.SurveyAssignmentId` and
`SurveyOccurrence.SurveyAssignmentId`, and removes those foreign keys from the schema test's exemption list.

### Phase 4 Tests

Period dates, covered entities and owner matching are pure functions with table-driven tests. Clone and assignment
writes have integration tests.

## Testing

- Unit tests for each service rule and controller outcome, written first.
- Unit tests for row grouping, including legacy data and legacy reorder, add and delete.
- Integration tests for repositories, the layout update, department scoping and the migration.
- Add `.docs/features/surveys-feature.md`, list it in `.docs/README.md`, and run the required checks in `CLAUDE.md`.

## Left to the Builder

Class and DTO names, query shapes, how services are split between survey, questions and layout, and test structure,
following the existing features.

## Calls for You to Check

These were not discussed. Change any before approving.

1. A saved row with one question is full width. Keeping it half width needs a second new column.
2. Delete soft-deletes only the survey row. Its template rows stay active, so their questions and sections still
   cannot be deleted. The legacy behavior is unknown.
3. Changing a survey's department is blocked once it has questions.
4. Step writes need only Update. The legacy app required both Create and Update.
5. Added questions start optional, as in the legacy app. The wireframe shows them as required.
6. The question bank rule (same department, not already used) is inferred. The legacy service was not available.
7. `IsConditional` is left as the legacy data has it (always 0).
8. Changing the assignment type away from Karyakar Report keeps schedule, owner and coverage rows, unused.
9. Phase 3 writes are refused for surveys that are not Karyakar Report.
10. Owners are returned as IDs only; the owners read does not depend on MIS.
11. Where a survey has two schedules, saving keeps the lowest ID and removes the rest.
12. Secondary owners are matched as the legacy app does, so "Zone 1" also matches "Zone 10".
13. Assigning again never removes owners or dates that no longer apply.
14. A Term schedule shorter than four months offers no month, as in the legacy app.
15. An "all" coverage row means all of the survey's division. The legacy app may reach other divisions.
16. A clone keeps the source's translated name.
17. Assigning needs a primary owner but no secondary owner.
18. A vacant primary position is assigned without a person, as in the legacy app.
19. Clone needs only the clone permission, not Surveys Create.

## Open Items

| Item | Needed for |
| --- | --- |
| ASM module code for Surveys | Phase 1 deployment |
| Which application renders surveys to respondents. It must read `LayoutRow` or rows show only in the builder | Two-per-row reaching respondents |
| `Entity?divId=` for the largest division fits the 10 MB MIS response limit | Phase 3 deployment |
| A sample MIS `Position?roleId=` response with real `hierarchyName` and `hierarchyId` values, to tighten secondary matching (field names confirmed from the legacy `PositionModel`) | Phase 4 |
| Positions of all owner roles fit the 10 MB MIS response limit | Phase 4 deployment |
| ASM module codes `SURCLON` and `SURASG` exist for this application | Phase 4 deployment |
| The legacy app takes no lock, so assigning from both apps at once can duplicate rows | Phase 4 deployment |

## References

- [`SurveyTemplate` and related tables](../../../src/GSS.Infrastructure/DbUp/Migrations/20261121-100000-GSS-002-Survey-Tables.sql)
- [Survey Sub-Types feature](../../../.docs/features/survey-sub-types-feature.md)
- [ASM authorization](../../../.docs/architecture/asm-authorization.md)
- [DbUp migrations](../../../.docs/guides/dbup-migrations.md)
