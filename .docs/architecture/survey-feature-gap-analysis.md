# Survey Feature Gap Analysis

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [How to Use This Document](#how-to-use-this-document)
- [Summary](#summary)
- [What GSS Does Better](#what-gss-does-better)
- [Gaps by Area](#gaps-by-area)
  - [A. Results and Analytics](#a-results-and-analytics)
  - [B. Distribution and Collection](#b-distribution-and-collection)
  - [C. Question Types](#c-question-types)
  - [D. Answer Validation](#d-answer-validation)
  - [E. Logic and Branching](#e-logic-and-branching)
  - [F. Quiz and Scoring](#f-quiz-and-scoring)
  - [G. Authoring Experience](#g-authoring-experience)
  - [H. Response Settings and Lifecycle](#h-response-settings-and-lifecycle)
  - [I. Respondent Experience](#i-respondent-experience)
  - [J. Notifications and Workflow](#j-notifications-and-workflow)
  - [K. Integrations and API](#k-integrations-and-api)
  - [L. Collaboration and Governance](#l-collaboration-and-governance)
  - [M. Languages](#m-languages)
  - [N. Design](#n-design)
  - [O. Scale](#o-scale)
- [Roadmap](#roadmap)
- [Tracking](#tracking)
- [References](#references)

---

## Overview

This document compares GSS (gss-api and gss-ui) with Microsoft Forms, Google Forms and Zoho Forms, with SurveyMonkey, Typeform, Jotform and Qualtrics as reference points where they set the bar, and lists every feature GSS lacks. Each gap has an ID, a priority and the current GSS state, so the team can plan, build and tick items off here. Analysed on 2026-12-06 against branch `vpatel/gssv2`. GSS statements are verified against the code; competitor capabilities reflect the products' publicly documented features at the time of writing and must be rechecked against vendor documentation before a gap is scoped.

## How to Use This Document

- **Gap IDs** (`A1`, `B3`, ...) are stable. Reference them in tickets, plans and commit messages; never renumber. Add new gaps at the end of their area.
- **Priority**:
  - **P0**: GSS cannot be called a complete survey product without it.
  - **P1**: users of the compared products expect it.
  - **P2**: differentiator or niche; build on demand.
- **Status** (in [Tracking](#tracking)): `Open`, `Planned`, `In progress`, `Built`, `Won't do` (state the reason). When a gap is built, update its row and the feature doc that now describes the behavior; keep the gap row as history.
- **Legend** for competitor columns: ✅ available, ◐ partial or plan-dependent, ❌ not available. MS = Microsoft Forms, Google = Google Forms, Zoho = Zoho Forms.
- A gap marked *Won't do* still stays in this document, so the decision is not re-argued.

## Summary

GSS is a strong survey **builder and assigner**: department-scoped authoring, an assignment engine driven by MIS coverage and owner roles, themes with locked settings and version history, Gujarati translation and embeddable rendering. It is not yet a complete **survey product**. The loop the compared products sell is *build → share → collect → see results → act*; GSS covers *build → publish → assign*, collects answers only through legacy EMS and ERS links (the [legacy survey entry](survey-legacy-url-compatibility.md)), and has no screen or endpoint that shows collected answers. The results gap (area A) outweighs every other gap in this document.

## What GSS Does Better

Keep these; none of the three main competitors offers them.

| Strength | Where |
| --- | --- |
| Department scoping and ASM module permissions on every route | [asm-authorization.md](asm-authorization.md) |
| Assignment engine: geographic coverage, primary and secondary owner roles, recurring occurrences with due dates | [surveys-feature.md](../features/surveys-feature.md) |
| Drop-downs filled from MIS (Region, Center, Zone, KathaSevak, Pujya Saint) | `SurveyExternalOptionsService` |
| Department themes with locked settings, design version history, contrast checks | [survey-design-feature.md](../features/survey-design-feature.md) |
| Gujarati translation of surveys, sections, questions, options and the thank-you page | [surveys-feature.md](../features/surveys-feature.md#languages) |
| Embedding as an iframe or a `<gss-survey>` web component; legacy URL compatibility with a retried completion callback | [survey-host-embedding.md](survey-host-embedding.md) |
| Question bank reuse across surveys of a department | [questions-feature.md](../features/questions-feature.md) |

## Gaps by Area

### A. Results and Analytics

A1 added the response summary: `GET /surveys/{id}/results/summary` and the gss-ui Results page ([survey-results-feature.md](../features/survey-results-feature.md)). A2 added browsing one response at a time: `GET /surveys/{id}/responses` and `/responses/{responseId}` and the Results page's Responses tab ([survey-responses-feature.md](../features/survey-responses-feature.md)). A3 added exporting every response as one Excel or CSV file, downloaded at once or prepared in the background (`GET /surveys/{id}/responses/export`, `/responses/exports`; [survey-response-export-feature.md](../features/survey-response-export-feature.md)).

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| A1 | Response summary with live charts per question | ✅ | ✅ | ✅ | Built: one summary of every response, a chart and count table per question by type, reloaded every 30 seconds and on Refresh; no filters ([survey-results-feature.md](../features/survey-results-feature.md)) | P0 |
| A2 | Browse individual responses | ✅ | ✅ | ✅ | Built: one response at a time in arrival order, read only in the survey's own form, with "‹ n of N ›", a respondent picker, a jump to a number, and who (from MIS, never for anonymous responses) and when (the day only for anonymous ones); no name search ([survey-responses-feature.md](../features/survey-responses-feature.md)) | P0 |
| A3 | Export responses to CSV or Excel | ✅ | ✅ | ✅ | Built: one row per response and one column per question, as Excel or CSV; downloaded at once up to 5,000 responses, or prepared in the background (up to 100,000) and downloaded from the caller's exports for 7 days; anonymity as A2; no filters ([survey-response-export-feature.md](../features/survey-response-export-feature.md)) | P0 |
| A4 | Completion status per assignee and occurrence ("who has not submitted") | ❌ | ❌ | ◐ | Assignments and due dates are stored (`dbo.SurveyOccurrence`); no read or screen | P0 |
| A5 | Delete one response or all responses | ✅ | ✅ | ✅ | None; an answered survey also can never be deleted | P1 |
| A6 | Filter and segment responses (by question, date, entity) | ◐ | ❌ | ✅ | None | P1 |
| A7 | Live sync to Excel, Sheets or a BI tool | ✅ | ✅ | ✅ | None | P1 |
| A8 | Dashboards and cross-tabulation | ❌ | ❌ | ✅ | None | P2 |
| A9 | AI summary of responses | ✅ | ✅ | ✅ | None | P2 |
| A10 | PDF of a single response | ❌ | ❌ | ✅ | None | P2 |

### B. Distribution and Collection

The render endpoint needs ASM `SUR` View and the survey's department in scope, so only managers can open a survey through `/embed/surveys`. Respondents reach GSS only through legacy EMS and ERS URLs; the host-launch endpoints are proposed, not built ([survey-host-embedding.md](survey-host-embedding.md#gaps-before-a-host-can-switch)).

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| B1 | Shareable respondent link per survey, signed in | ✅ | ✅ | ✅ | None | P0 |
| B2 | Anonymous public link | ✅ | ✅ | ✅ | Legacy entry only, behind `LegacySurveyEntry:Enabled` | P0 |
| B3 | Collect answers for a survey that is not opened by a host app | ✅ | ✅ | ✅ | Not possible | P0 |
| B4 | Host-launch endpoints (launch tickets) | n/a | n/a | n/a | Proposed; `Source = HostApi` reserved in `dbo.SurveyLaunch` | P0 |
| B5 | QR code for the link | ✅ | ❌ | ✅ | None | P1 |
| B6 | Email invitations to assignees or a list | ✅ | ✅ | ✅ | None | P1 |
| B7 | Prefilled links and hidden fields from the URL | ✅ | ✅ | ✅ | Legacy `familyinfo` prefill only | P1 |
| B8 | SMS, WhatsApp or short-link sharing | ❌ | ❌ | ✅ | None | P2 |
| B9 | Kiosk mode (repeat entries on one device) | ❌ | ❌ | ✅ | None | P2 |

### C. Question Types

GSS has 25 types, mapped in gss-ui `src/app/features/surveys/data/question-types.ts`: Text Box, Text Area, Date, Time, Drop Down, five MIS drop-downs, Multiple CheckBox, Single Checkbox, Multiple Radio Button, Rating Options, Rating Star, Rating Slider and Ranking (named Reorder Response Options until the seed `GSS-020` renamed the code; the GSS web app that shares this database, gss-api, gss-ui and the `SurveyDataAnalysis` procedure all match the new name), plus the eight formatted types of [questions-feature.md](../features/questions-feature.md#formatted-question-types) (Number, Decimal, Currency, Email, Phone, Date Time, Signature, Consent). New types are rows of the `QuestionTypeId` code group plus a renderer control.

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| C1 | File upload | ✅ | ✅ | ✅ | None; design images are the only uploads | P0 |
| C2 | Likert or matrix grid (radio and checkbox rows) | ✅ | ✅ | ✅ | None | P0 |
| C3 | Respondent can reorder a ranking question | ✅ | ❌ | ✅ | Ranking: the respondent drags the options into order, or moves them with up and down buttons (keyboard and single tap); the answer is the response IDs in that order | P1 |
| C4 | Net Promoter Score (0–10) | ✅ | ❌ | ✅ | None | P1 |
| C5 | Linear scale with labeled ends | ✅ | ✅ | ✅ | Rating Options (drawn in gss-ui as a scale: one row of equal places, its options in order) and Rating Slider; no end labels | P1 |
| C6 | Dedicated Number, Email, Phone and URL types (right keypad, built-in checks) | ✅ | ✅ | ✅ | Number, Email and Phone types with their keypad, checked in the browser and on save; no URL type | P1 |
| C7 | Text, image or video blocks that are not questions | ✅ | ✅ | ✅ | Section name and description only | P1 |
| C8 | Images in a question or as choice options | ✅ | ✅ | ✅ | None | P1 |
| C9 | Signature | ❌ | ❌ | ✅ | Signature type: a pad, stored as a PNG data URL (reports show "Signed") | P2 |
| C10 | Name, address, date-time, decimal and currency fields | ❌ | ❌ | ✅ | Date Time, Decimal and Currency types; decimal places and currency code are question settings; Name and Address types *Won't do* (a Text Box per part covers them) | P2 |
| C11 | Calculated (formula) field | ❌ | ❌ | ✅ | None | P2 |
| C12 | Consent or terms checkbox with linked text | ❌ | ❌ | ✅ | Consent type: a check box with plain-text terms and an https link (settings) | P2 |
| C13 | Geolocation and barcode scan (mobile) | ❌ | ❌ | ✅ | None: Geolocation and Barcode Scan *Won't do* (the browser's location permission, and the camera with the Barcode Detection API, missing in most browsers; a Text Box takes a typed place or code) | P2 |
| C14 | Payment field | ❌ | ❌ | ✅ | None; likely *Won't do* | P2 |

### D. Answer Validation

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| D1 | Server enforces required answers | ✅ | ✅ | ✅ | **Browser only.** `SurveyLaunchService.LogMissingRequired` logs the count (EventId 3214) and saves anyway, so a crafted request skips required questions | P0 |
| D2 | Number range and text length rules without writing a regex | ◐ | ✅ | ✅ | Regular expression only | P1 |
| D3 | Minimum, maximum or exact number of selected checkboxes | ❌ | ✅ | ✅ | None | P1 |
| D4 | Date before, after or between | ◐ | ❌ | ✅ | None | P1 |
| D5 | Validation on types other than Text Box and Text Area | ◐ | ✅ | ✅ | Regular expressions apply to those two types only | P1 |

### E. Logic and Branching

Field rules show or hide questions, with Equal, Not Equal, Contains and Not Contains, combined with match any or all ([surveys-feature.md](../features/surveys-feature.md#field-rules)). Since GSS-021 a rule can also show or hide a section, go to a later section or end the survey with its own ending ([Branches](../features/surveys-feature.md#branches-logic-and-branching)), and since GSS-022 require, enable, disable or fill in a question ([Effects](../features/surveys-feature.md#effects-require-enable-disable-set-value)).

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| E1 | Go to a section or page based on an answer | ✅ | ✅ | ✅ | Built: a rule goes to a later section (GSS-021) | P0 |
| E2 | End the survey early or route to a specific ending | ✅ | ✅ | ✅ | Built: a rule ends the survey, with its own ending or the thank-you page (GSS-021) | P1 |
| E3 | Show or hide a whole section | ◐ | ✅ | ✅ | Built: a rule shows or hides a section (GSS-021) | P1 |
| E4 | Numeric and date operators (greater, less, between, is empty) | ❌ | ❌ | ✅ | Four operators only | P1 |
| E5 | Shuffle question or option order | ✅ | ✅ | ✅ | None | P1 |
| E6 | Rule actions beyond show and hide (require, enable, disable, set value) | ❌ | ❌ | ✅ | Built: Require, Enable, Disable and Set value effects (GSS-022) | P2 |
| E7 | Answer piping ("Thanks, {name}") | ❌ | ❌ | ✅ | None | P2 |
| E8 | Conditional thank-you page or redirect | ❌ | ❌ | ✅ | An ending rule shows its own heading and message (E2); no redirect | P2 |

### F. Quiz and Scoring

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| F1 | Quiz mode: points, answer key, automatic grading | ✅ | ✅ | ◐ | None | P1 if assessments are in scope, else P2 |
| F2 | Feedback per answer and score release | ✅ | ✅ | ❌ | None | P2 |
| F3 | Weighted scoring of choices (non-quiz) | ❌ | ❌ | ✅ | None | P2 |

### G. Authoring Experience

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| G1 | Create a question directly on the builder canvas | ✅ | ✅ | ✅ | Questions must exist in the department's question bank first; the Questions step only adds them | P1 |
| G2 | Editing a shared question does not change published surveys | n/a | n/a | n/a | Changing a bank question's text changes every survey using it, published ones included; the UI only warns | P1 |
| G3 | Duplicate a question or section inside a survey | ✅ | ✅ | ✅ | None | P1 |
| G4 | Undo and redo | ✅ | ✅ | ◐ | None | P1 |
| G5 | Rich text (bold, links, lists) in question text and descriptions | ✅ | ◐ | ✅ | Plain text | P1 |
| G6 | Explicit section order | ✅ | ✅ | ✅ | Sections have no stored order; a section sits where its first question is | P1 |
| G7 | Template gallery | ✅ | ✅ | ✅ | Clone only | P2 |
| G8 | Import questions from Word, Excel or pasted text | ✅ | ◐ | ✅ | None | P2 |
| G9 | AI-generated survey draft from a prompt | ✅ | ✅ | ✅ | None | P2 |
| G10 | Unicode in remarks and rule names | n/a | n/a | n/a | `varchar` columns accept code page 1252 only, so Gujarati cannot be typed there | P2 |
| G11 | Version history of questions and rules | ◐ | ✅ | ❌ | Design versions only (`dbo.SurveyDesignVersion`) | P2 |

### H. Response Settings and Lifecycle

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| H1 | Open and close dates for any survey | ✅ | ◐ | ✅ | Schedules apply to Karyakar Report surveys only | P1 |
| H2 | "Accepting responses" switch with a closed message | ✅ | ✅ | ✅ | Unpublish only, no message | P1 |
| H3 | One response per person as a setting | ✅ | ✅ | ✅ | Implicit in launch context only | P1 |
| H4 | Respondent edits after submitting | ✅ | ✅ | ✅ | Legacy links only | P1 |
| H5 | Save and resume a draft | ◐ | ✅ | ✅ | None | P1 |
| H6 | Remove assignments that no longer apply | n/a | n/a | n/a | Assigning again never removes owners, assignments or dates | P1 |
| H7 | Response limit (stop after N) | ❌ | ❌ | ✅ | None | P2 |
| H8 | Password or IP restriction | ❌ | ❌ | ✅ | None | P2 |

### I. Respondent Experience

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| I1 | Email receipt of the respondent's answers | ✅ | ✅ | ✅ | None | P1 |
| I2 | Autosave while answering | ◐ | ✅ | ✅ | None | P1 |
| I3 | Offline answering and native mobile app | ❌ | ❌ | ✅ | None | P2 |
| I4 | Reading aids (Immersive Reader or similar) | ✅ | ❌ | ❌ | None | P2 |

### J. Notifications and Workflow

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| J1 | Notify owners of a new response (email or Teams) | ✅ | ✅ | ✅ | None | P1 |
| J2 | Reminders to assignees before or after the due date | ❌ | ❌ | ✅ | Due dates are stored; nothing sends reminders | P1 |
| J3 | Approval workflow on a submission | ❌ | ❌ | ✅ | None | P2 |
| J4 | Conditional notifications by answer | ❌ | ❌ | ✅ | None | P2 |

### K. Integrations and API

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| K1 | API to read responses | ✅ | ✅ | ✅ | None | P1 |
| K2 | Outbound webhooks on submission, configurable per survey | ◐ | ◐ | ✅ | The `EventSurveyCompletion` callback to EMS and ERS only (`SurveyCallbacks` settings) | P1 |
| K3 | Power Automate, Zapier or Logic Apps connector | ✅ | ◐ | ✅ | None | P2 |
| K4 | Power BI or Sheets connector | ✅ | ✅ | ✅ | None | P2 |

### L. Collaboration and Governance

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| L1 | Audit log screen (who changed what and when) | ◐ | ❌ | ✅ | Audit columns are stored; nothing shows them | P1 |
| L2 | Share a single survey with named co-authors | ✅ | ✅ | ✅ | Department scope and ASM roles only | P2 |
| L3 | Comments on a draft survey | ❌ | ❌ | ◐ | None | P2 |
| L4 | Retention policy and per-respondent export or erasure | ◐ | ◐ | ✅ | None | P2 |
| L5 | Mark fields as sensitive (masked, encrypted) | ❌ | ❌ | ✅ | None | P2 |

### M. Languages

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| M1 | Languages other than English and Gujarati | ✅ | ❌ | ✅ | Translations accept `gu` only | P1 |
| M2 | Machine translation as a starting point | ◐ | ❌ | ✅ | None | P2 |
| M3 | Export and import translations for translators | ❌ | ❌ | ◐ | None | P2 |

### N. Design

GSS is at or above Microsoft Forms and Google Forms here.

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| N1 | Custom CSS | ❌ | ❌ | ✅ | Settings from `SurveyThemeTokens` only | P2 |
| N2 | Custom domain or white-labeling | ❌ | ❌ | ✅ | None | P2 |
| N3 | Uploaded fonts | ❌ | ❌ | ◐ | Four fixed families | P2 |

### O. Scale

| ID | Gap | MS | Google | Zoho | GSS today | Priority |
| --- | --- | --- | --- | --- | --- | --- |
| O1 | Paged survey, rule and coverage lists | ✅ | ✅ | ✅ | Not paged ([surveys-feature.md](../features/surveys-feature.md#endpoints)) | P2 |
| O2 | Share templates across departments | ◐ | ✅ | ✅ | GSS-wide themes only | P2 |

## Roadmap

A suggested order. Each phase is shippable on its own; build every gap as a coherent slice (migration, API, UI, feature doc, tests) as the repository conventions require.

| Phase | Goal | Gaps |
| --- | --- | --- |
| 1. Trust the data | Answers saved by GSS are as valid as the form says | D1 |
| 2. See the answers | Owners can read and export what was collected | A1, A2, A3, A4 |
| 3. Collect directly | Any published survey can be answered without a host app | B1, B2, B3, B4, B5, H1, H2, H3 |
| 4. Author faster | Builder parity with the compared products | G1, G2, G3, G6, E1, E3, C1, C2, C3 |
| 5. Close the loop | Owners and assignees are told what needs doing | J1, J2, I1, K1, K2 |
| 6. Expected extras | Remaining P1 gaps | C4–C8, D2–D5, E2, E4, E5, G4, G5, H4–H6, I2, L1, M1, A5–A7 |
| 7. On demand | P2 gaps, each only with a stated need | Every remaining P2 |

Notes:

- **D1 first.** It is a data-integrity hole, not a missing feature. The [legacy URL compatibility](survey-legacy-url-compatibility.md#implementation-status) plan already tracks it as Q5.
- **A before B.** Collecting answers nobody can see adds no value; results also serve the answers the legacy entry already collects.
- **B builds on existing parts.** `dbo.SurveyLaunch`, `SurveyLaunchService` and the completion outbox already exist; see [survey-host-embedding.md](survey-host-embedding.md#proposed-flow).
- **G2 needs a decision** before G1: copy a bank question into the survey on edit, or version bank questions. Record it in the questions feature doc.

## Tracking

Update this table when a gap changes status. Link the plan, ticket or pull request in **Link**.

| ID | Status | Link |
| --- | --- | --- |
| D1 | Open | |
| A1 | Done | Response summary, `GET /surveys/{id}/results/summary` (no migration) |
| A2 | Done | Browse individual responses, `GET /surveys/{id}/responses` and `/responses/{responseId}` (no migration) |
| A3 | Done | Export responses, `GET /surveys/{id}/responses/export` and `/responses/exports` (migration GSS-023) |
| A4 | Open | |
| B1 | Open | |
| B2 | Open | |
| B3 | Open | |
| B4 | Open | |
| B5 | Open | |
| H1 | Open | |
| H2 | Open | |
| H3 | Open | |
| G1 | Open | |
| G2 | Open | |
| G3 | Open | |
| G6 | Open | |
| E1 | Done | Rule branches (GSS-021) |
| E2 | Done | Rule branches (GSS-021) |
| E3 | Done | Rule branches (GSS-021) |
| E6 | Done | Rule effects (GSS-022). Fixed 2026-12-08: Set value takes its answer back when the rule stops matching |
| C1 | Open | |
| C2 | Open | |
| C3 | Done | gss-ui `survey-reorder.component.ts` (no API change) |
| C6 | Partly done (no URL type) | Formatted question types (GSS-016 to GSS-018) |
| C9 | Done | Formatted question types (GSS-016 to GSS-018) |
| C10 | Partly done; Name and Address types Won't do (decided 2026-12-07) | Formatted question types (GSS-016 to GSS-018) |
| C12 | Done | Formatted question types (GSS-016 to GSS-018) |
| C13 | Won't do (decided 2026-12-07) | |
| J1 | Open | |
| J2 | Open | |
| I1 | Open | |
| K1 | Open | |
| K2 | Open | |

Gaps not listed are `Open` until added here.

## References

- [surveys-feature.md](../features/surveys-feature.md) for the current builder, rules, languages, schedule and assignment
- [survey-render-feature.md](../features/survey-render-feature.md) for drawing a survey and its manager-only access
- [survey-design-feature.md](../features/survey-design-feature.md) for themes and the thank-you page
- [survey-host-embedding.md](survey-host-embedding.md) for respondent launches and host gaps
- [survey-legacy-url-compatibility.md](survey-legacy-url-compatibility.md) for the legacy entry and its open items
- [Microsoft Forms help](https://support.microsoft.com/forms)
- [Google Forms help](https://support.google.com/docs/topic/9055404)
- [Zoho Forms help](https://www.zoho.com/forms/help/)
