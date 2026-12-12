# Survey Design Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
  - [Tables in Use](#tables-in-use)
  - [Relationships](#relationships)
  - [dbo.SurveyDesign Columns](#dbosurveydesign-columns)
  - [dbo.SurveyDesignVersion Columns](#dbosurveydesignversion-columns)
  - [dbo.SurveyTheme Columns](#dbosurveytheme-columns)
  - [dbo.DesignAsset Columns](#dbodesignasset-columns)
  - [Design Settings](#design-settings)
  - [Other Features That Read the Design Tables](#other-features-that-read-the-design-tables)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
  - [Request Validation](#request-validation)
  - [Order of Checks on a Write](#order-of-checks-on-a-write)
  - [Design Save](#design-save)
  - [Theme Create](#theme-create)
  - [Theme Update](#theme-update)
  - [Theme Delete](#theme-delete)
  - [Image Upload](#image-upload)
  - [Reads](#reads)
- [Authorization and Department Scoping](#authorization-and-department-scoping)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

The Design step of the survey wizard (before Review) sets how a survey looks: the theme it is based on, the settings it changes from that theme, and the thank-you page shown after submitting. The API stores and checks the design; the UI turns it into CSS. Three resources make it up:

- `api/v1/surveys/{id}/design`: one survey's design and its history;
- `api/v1/survey-themes`: the themes a survey can be designed from;
- `api/v1/design-assets`: the images (header images, background images and logos) a design shows.

A theme is a GSS theme, offered to every department, or one department's own. The built-in **GSS default** theme lives in code (`SurveyThemeTokens.Defaults`), not in a row, so a survey whose design was never saved, or whose theme was deleted, still has a complete look.

The slice writes `dbo.SurveyDesign`, `dbo.SurveyDesignVersion`, `dbo.SurveyTheme` and `dbo.DesignAsset`. It reads and locks `dbo.Survey`, never changing it: the survey's department decides which themes and images its design may use.

## Data Model

The feature adds its own tables through three migrations: `GSS-011` (`20261128-180000-GSS-011-Survey-Design.sql`: `SurveyTheme`, `SurveyDesign` and the GSS themes Ocean and Garden), `GSS-012` (`20261129-090000-GSS-012-Design-Assets.sql`: `DesignAsset` and a unique theme name per department) and `GSS-013` (`20261130-090000-GSS-013-Survey-Design-Versions.sql`: `SurveyDesignVersion`, the design history). Each script only creates new objects, so old pods never read them.

### Tables in Use

| Table | Access | Why |
| --- | --- | --- |
| `dbo.SurveyDesign` | Read and write | One active row per survey: its theme, its overrides and its thank-you page. Also written by the Languages step (thank-you translations) and by clone. |
| `dbo.SurveyDesignVersion` | Read and add | The design history: one row per Design step save that changed the design. Never updated or deleted. |
| `dbo.SurveyTheme` | Read and write | GSS themes (no department, added by migrations, read only through the API) and department themes (created, replaced and soft deleted here). |
| `dbo.DesignAsset` | Read and add | Uploaded images with their bytes. Never updated or deleted. |
| `dbo.Survey` | Read and lock | The survey's department decides which themes and images its design may use; the design save locks the row like every other survey step. |

MIS owns departments, so `SurveyTheme.DepartmentId`, `DesignAsset.DepartmentId` and `Survey.DepartmentId` are MIS department IDs with no table or foreign key here. ASM decides which departments a caller may manage (see [Authorization and Department Scoping](#authorization-and-department-scoping)).

### Relationships

```mermaid
erDiagram
    MIS_DEPARTMENT ||--o{ Survey : "owns (DepartmentId, no FK)"
    MIS_DEPARTMENT |o--o{ SurveyTheme : "owns (DepartmentId, no FK; null = GSS theme)"
    MIS_DEPARTMENT ||--o{ DesignAsset : "owns (DepartmentId, no FK)"
    Survey ||--o| SurveyDesign : "FK_SurveyDesign_Survey"
    Survey ||--o{ SurveyDesignVersion : "FK_SurveyDesignVersion_Survey"
    SurveyTheme |o--o{ SurveyDesign : "FK_SurveyDesign_SurveyTheme (null = GSS default)"
    SurveyTheme |o--o{ SurveyDesignVersion : "FK_SurveyDesignVersion_SurveyTheme (null = GSS default)"
    DesignAsset |o--o{ SurveyDesign : "image IDs in OverridesJson (no FK)"
    DesignAsset |o--o{ SurveyTheme : "image IDs in TokensJson (no FK)"

    Survey {
        int SurveyId PK
        nvarchar_250 Name
        int DepartmentId "MIS department"
        bit IsDeleted
    }
    SurveyDesign {
        int SurveyDesignId PK
        int SurveyId FK "UX_SurveyDesign_SurveyId (unique, IsDeleted = 0)"
        int SurveyThemeId FK "nullable, IX_SurveyDesign_SurveyThemeId"
        nvarchar_max OverridesJson "CK_SurveyDesign_OverridesJson (ISJSON)"
        nvarchar_max ThankYouJson "CK_SurveyDesign_ThankYouJson (ISJSON)"
        bit IsDeleted
        datetime2_3 Created
        int CreatedBy
        datetime2_3 LastUpdated
        int LastUpdatedBy
    }
    SurveyDesignVersion {
        int SurveyDesignVersionId PK
        int SurveyId FK "IX_SurveyDesignVersion_SurveyId (SurveyId, Id DESC; IsDeleted = 0)"
        int SurveyThemeId FK "nullable, IX_SurveyDesignVersion_SurveyThemeId"
        nvarchar_max OverridesJson "CK_SurveyDesignVersion_OverridesJson (ISJSON)"
        nvarchar_max ThankYouJson "without translations; CK_SurveyDesignVersion_ThankYouJson"
        bit IsDeleted
        datetime2_3 Created "when it was saved"
        int CreatedBy "who saved it"
    }
    SurveyTheme {
        int SurveyThemeId PK
        int DepartmentId "nullable; IX_SurveyTheme_DepartmentId, UX_SurveyTheme_DepartmentId_Name"
        nvarchar_100 Name
        nvarchar_max TokensJson "CK_SurveyTheme_TokensJson (ISJSON)"
        nvarchar_max LockedPathsJson "CK_SurveyTheme_LockedPathsJson (ISJSON)"
        int Version "DF_SurveyTheme_Version = 1"
        bit IsDeleted
        datetime2_3 Created
        int CreatedBy
        datetime2_3 LastUpdated
        int LastUpdatedBy
    }
    DesignAsset {
        int DesignAssetId PK
        int DepartmentId "UX_DesignAsset_DepartmentId_Sha256 (unique, IsDeleted = 0)"
        nvarchar_50 ContentType
        nvarchar_64 Sha256
        int ByteLength "CK_DesignAsset_ByteLength > 0"
        int Width "CK_DesignAsset_Width > 0"
        int Height "CK_DesignAsset_Height > 0"
        varbinary_max Content
        bit IsDeleted
        datetime2_3 Created
        int CreatedBy
        datetime2_3 LastUpdated
        int LastUpdatedBy
    }
```

`MIS_DEPARTMENT` is not a table: it stands for the external MIS department. Only the `dbo.Survey` columns that matter to the design are shown.

- A survey has at most one active design row (`UX_SurveyDesign_SurveyId`); a survey without one reads as the GSS default design. Every design write runs under the survey lock, so two first saves never both insert.
- A null `SurveyThemeId` means the built-in GSS default theme, both in a design and in a version.
- Images are referenced by ID inside the JSON (`background.imageAssetId`, `header.imageAssetId`, `header.logoAssetId`), so there is no foreign key: the service checks them on every design save and theme write: a survey's images must be its department's, a department theme's images the theme's department's ([Design Save](#design-save), [Theme Create](#theme-create)).
- The foreign keys are real constraints, but themes are soft deleted, so they never fire. `IX_SurveyDesign_SurveyThemeId` and `IX_SurveyDesignVersion_SurveyThemeId` are unfiltered on purpose: deleted designs and every version still reference their theme, and the index keeps the foreign key check from scanning.

### dbo.SurveyDesign Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyDesignId` | `int identity` | Clustered primary key (`PK_SurveyDesign`). |
| `SurveyId` | `int` | The survey (`FK_SurveyDesign_Survey`). |
| `SurveyThemeId` | `int null` | The theme (`FK_SurveyDesign_SurveyTheme`); null for the GSS default theme. |
| `OverridesJson` | `nvarchar(max)` | JSON object of the settings the survey changes, keys in ordinal order, colors in upper case. `{}` for none. |
| `ThankYouJson` | `nvarchar(max)` | JSON object of the thank-you page: `heading`, `message`, `picture`, `showClose` and `translations` (set by the Languages step). Gujarati is written unescaped. |
| `IsDeleted`, `Created`, `CreatedBy`, `LastUpdated`, `LastUpdatedBy` | `bit`, `datetime2(3)`, `int` | Soft delete and audit stamps. No path deletes a design row today. |

### dbo.SurveyDesignVersion Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyDesignVersionId` | `int identity` | Clustered primary key (`PK_SurveyDesignVersion`). |
| `SurveyId` | `int` | The survey (`FK_SurveyDesignVersion_Survey`). `IX_SurveyDesignVersion_SurveyId` (`SurveyId`, `SurveyDesignVersionId` descending, filtered on `[IsDeleted] = 0`) serves the newest-first reads. |
| `SurveyThemeId` | `int null` | The theme as saved (`FK_SurveyDesignVersion_SurveyTheme`); null for the GSS default theme. |
| `OverridesJson` | `nvarchar(max)` | The overrides exactly as stored in the design. |
| `ThankYouJson` | `nvarchar(max)` | The thank-you page **without** translations: the Languages step owns those, and they are not versioned. |
| audit columns | `bit`, `datetime2(3)`, `int` | `Created` and `CreatedBy` say when and by whom the version was saved. |

### dbo.SurveyTheme Columns

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyThemeId` | `int identity` | Clustered primary key (`PK_SurveyTheme`). |
| `DepartmentId` | `int null` | The owning MIS department; null for a GSS theme. |
| `Name` | `nvarchar(100)` | Shown on the theme's card. Unique among a department's active themes (`UX_SurveyTheme_DepartmentId_Name`, filtered on `[IsDeleted] = 0 AND [DepartmentId] IS NOT NULL`); GSS themes are left out of it. |
| `TokensJson` | `nvarchar(max)` | JSON object holding **every** setting, keys in ordinal order. |
| `LockedPathsJson` | `nvarchar(max)` | JSON array of the settings a survey using the theme can't change, sorted ordinally. |
| `Version` | `int` | 1 on create, raised by each replace. |
| audit columns | `bit`, `datetime2(3)`, `int` | Soft delete and audit stamps. |

`IX_SurveyTheme_DepartmentId` (`DepartmentId`, `Name`, filtered on `[IsDeleted] = 0`) serves the theme list. `GSS-011` adds two GSS themes, **Ocean** and **Garden**, once each by name (case-insensitive), with no locks.

### dbo.DesignAsset Columns

| Column | Type | Notes |
| --- | --- | --- |
| `DesignAssetId` | `int identity` | Clustered primary key (`PK_DesignAsset`). |
| `DepartmentId` | `int` | The department whose designs may show the image. |
| `ContentType` | `nvarchar(50)` | `image/png`, `image/jpeg` or `image/webp`, read from the file's bytes. |
| `Sha256` | `nvarchar(64)` | SHA-256 of `Content` in lower-case hex; the download's entity tag. Unique per department among active rows (`UX_DesignAsset_DepartmentId_Sha256`), so the same file is stored once. |
| `ByteLength`, `Width`, `Height` | `int` | Size in bytes and pixels, each checked above zero (`CK_DesignAsset_ByteLength`, `CK_DesignAsset_Width`, `CK_DesignAsset_Height`). |
| `Content` | `varbinary(max)` | The image file. Written once by the insert, never changed. |
| audit columns | `bit`, `datetime2(3)`, `int` | Soft delete and audit stamps. No path deletes an image today. |

Images are stored in the database because they are few and at most 2 MB, and GSS has no blob storage; `IDesignAssetRepository` is the one class to change for blob storage later. Repository reads leave out `Content` except `GetWithContentAsync` (the download), so checking a design's images never loads bytes.

### Design Settings

A theme and a survey's overrides are both flat JSON objects of setting name to value. A theme holds every setting; overrides hold only the ones the survey changes. `SurveyThemeTokens.Rules` lists them, and `SurveyThemeTokens.Defaults` holds the GSS default theme:

| Setting | Value | GSS default |
| --- | --- | --- |
| `color.primary` | `#RRGGBB`; white text on it needs a contrast of at least 4.5:1 (WCAG AA) | `#322D2D` |
| `color.background` | `theme`, `light`, `medium`, `dark` or `grey` (tints are worked out from `color.primary` by the UI) | `theme` |
| `background.kind` | `solid`, `dots`, `grid`, `stripes` or `image` | `solid` |
| `background.color` | `#RRGGBB` (no contrast check) | `#FAF8F5` |
| `background.patternColor` | `#RRGGBB` (no contrast check) | `#E7E1DA` |
| `background.imageAssetId`, `header.imageAssetId`, `header.logoAssetId` | An uploaded image's ID (a whole number above 0), or `null` for none | `null` |
| `header.layout` | `banner`, `cover` or `plain` | `plain` |
| `header.align` | `left` or `center` | `left` |
| `header.logoPosition` | `above` (over the survey's name), `beside` (before the name) or `right` (at the far side of the name) | `above` |
| `font.family` | `Inter`, `Ovo`, `Noto Serif` or `Mukta` | `Inter` |
| `font.size.heading` | 20 to 40 | 28 |
| `font.size.question` | 14 to 22 | 16 |
| `font.size.text` | 13 to 20 | 15 |
| `card.style` (Advanced) | `flat`, `outlined` or `elevated` | `flat` |
| `card.radius` (Advanced) | 0 to 32 | 8 |
| `density` (Advanced) | `compact`, `comfortable` or `spacious` | `comfortable` |
| `choices` (Advanced) | `boxes` or `chips` | `boxes` |
| `buttons.align` (Advanced) | `left`, `right`, `split` (Cancel and Back at the left, Save and Next at the right), `center` or `stretch` (the buttons share the width) | `split` |
| `buttons.shape` (Advanced) | `rounded` (follows the corner setting), `pill` or `square` | `rounded` |
| `progressBar` | `true` or `false` | `false` |

Choices are compared exactly (case-sensitive); colors may be sent in either case and are stored in upper case. Stored JSON is never trusted: a theme's tokens are read onto the defaults, so a setting that is missing or invalid takes the default value; an invalid stored override is dropped; an unreadable lock list reads as no locks; and an unreadable or invalid thank-you page reads as the default page (`Thank you`, `Your response has been recorded.`, picture `check`, close button shown).

### Other Features That Read the Design Tables

| Reader | What it reads or writes |
| --- | --- |
| Languages step (`SurveyLanguageService`) | Reads and writes the thank-you page's `translations` in `SurveyDesign.ThankYouJson`, keeping the rest of the row, under the same survey lock. A survey with no design row that gets thank-you translations gets a row with the GSS default theme, `{}` overrides and the default page. Adds no version. See [surveys-feature.md](surveys-feature.md#languages). |
| Render (`SurveyRenderService`) | The design, through `ISurveyDesignService.GetAsync`, exactly as `GET /surveys/{id}/design` returns it ([survey-render-feature.md](survey-render-feature.md)). |
| Clone (`SurveyCloneService`) | Copies the active design row (theme, overrides, thank-you page with its translations) to the copy, which stays in the source's department; copies no versions. |
| Progress (`SurveyProgressService`) | The `design` step, after coverage: applies to every survey, `complete` when an active design row exists, otherwise `optional`; it never blocks publishing. |
| Legacy survey entry (`LegacySurveyEntryController`, `SurveyLaunchService.GetAssetAsync`) | Downloads an image of the launched survey's design without signing in: `GET /survey-launches/legacy/{launchId}/assets/{assetId}`, limited to the survey's own department, with the same caching headers as the image download ([survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md)). |

## Endpoints

All routes are versioned (`api/v{version}/...`) and return the `Response<T>` envelope, except the image download, which returns the file. Each action needs an authenticated user, the four `x-app-*` caller headers and the ASM permission shown. `{id}` and `{versionId}` have the route constraint `int:min(1)`, so a zero, negative or non-numeric ID is a 404 from routing.

| Method and route | ASM permission (module `SUR`) | Success | Errors |
| --- | --- | --- | --- |
| `GET /surveys/{id}/design` | View | 200, the GSS default design (`isSaved: false`) when never saved; `[ClientCache]` | 403, 404 |
| `PUT /surveys/{id}/design` | Update | 204 | 400, 403, 404, 409 |
| `GET /surveys/{id}/design/versions` | View | 200, newest first, at most 50 (`surveyDesignVersionId`, `saved`, `surveyThemeId`, `themeName`, `changes`); `[ClientCache]` | 403, 404 |
| `GET /surveys/{id}/design/versions/{versionId}` | View | 200, the version's `theme` (as it is now), `overrides` and `thankYou`; `[ClientCache]` | 403, 404 (also another survey's version) |
| `GET /survey-themes` | View | 200: the GSS default, the other GSS themes, then the caller's own and granted departments' themes; `[ClientCache]` | 403 |
| `GET /survey-themes/{id}` | View | 200; `[ClientCache]` | 403, 404 |
| `POST /survey-themes` | Create | 201 with `Location`; `[Idempotent]` | 400, 403, 404 (department not the caller's), 409, 422 |
| `PUT /survey-themes/{id}` | Update | 204 | 400, 403, 404, 409 |
| `DELETE /survey-themes/{id}` | Delete | 204 | 403, 404, 409 |
| `POST /design-assets` | Update | 201 with `Location` and the image's details; multipart `departmentId` and `file` | 400, 403, 404 (department not the caller's), 409, 413 |
| `GET /design-assets/{id}` | View | 200 with the image bytes, or 304 | 403, 404 |

Every endpoint can also answer 401 (missing or rejected token), 429 (rate limit) and 5xx (database or SSO/MIS/ASM outage), as described in [error-contract.md](../architecture/error-contract.md).

**Image download caching.** An image ID names fixed bytes, so the download sets `Cache-Control: private, max-age=31536000, immutable` itself and a strong `ETag` of the SHA-256; `FileContentResult` answers a matching `If-None-Match` with 304. It is never `public`, and a 404 keeps the pipeline's `no-store`. `[ResponseCache]` is not used (`StructureTests` allows it only as `NoStore`).

**Upload size.** The API's body limit is 1 MB (`ApiPipeline:RequestLimits:MaxRequestBodySize`); the upload alone raises it to 2 MB plus 64 KB of multipart framing with `[RequestSizeLimit]` and `[RequestFormLimits]`, so a larger request is a 413 from Kestrel. The upload has no `[Idempotent]`: a retried multipart request has a new boundary, so its hash would differ and the retry would get 422. It is safe to repeat anyway, because the same bytes return the stored image.

Not exposed: deleting a design, restoring a version (open it and save it with `PUT`), deleting or listing images, and changing GSS themes; GSS themes come only with migrations.

## Business Rules

### Request Validation

FluentValidation runs in `ValidationFilter` before the action; a failure is 400 with one error per field, written `"{Field}: {message}"`. Every string of the request arrives trimmed ([validation-filter.md](../architecture/validation-filter.md)).

| Field | Rule and message |
| --- | --- |
| **Design save** (`SaveSurveyDesignDtoValidator`) | |
| `surveyThemeId` | Optional (null = GSS default); when sent, greater than 0 ("Theme must be a valid ID.") |
| `overrides` | Required ("Overrides is required; send an empty object for none."); each entry passes the setting check below, keyed `Overrides.{setting}` |
| `thankYou` | Required ("Thank-you page is required.") |
| `thankYou.heading` | Not blank ("Thank-you heading is required."), at most 120 characters ("Thank-you heading must be at most 120 characters.") |
| `thankYou.message` | Not null, empty allowed ("Thank-you message is required; send an empty text for none."), at most 1000 characters ("Thank-you message must be at most 1000 characters."); line breaks are kept |
| `thankYou.picture` | `none`, `check` or `header` ("Thank-you picture must be one of: none, check, header.") |
| `thankYou.showClose` | `true` or `false`; omitted is `false` |
| **Theme create and replace** (`SaveSurveyThemeDtoValidator`) | |
| `departmentId` | When sent, greater than 0 ("Department must be a valid ID."); create also needs it (checked by the controller, see [Theme Create](#theme-create)) |
| `name` | Not blank ("Name is required."), at most 100 characters ("Name must be at most 100 characters.") |
| `tokens` | Required ("Tokens is required."); any subset of the settings; each entry passes the setting check below, keyed `Tokens.{setting}` |
| `lockedPaths` | Required ("Locked settings is required; send an empty list for none."); each a known setting ("'{path}' is not a design setting."), each once ("Each setting can be locked once."), keyed `LockedPaths` |

The setting check (`SurveyThemeTokens.Check`) holds each value to [Design Settings](#design-settings):

| Value | Message |
| --- | --- |
| Unknown setting | "'{path}' is not a design setting." |
| Color not `#RRGGBB` | "'{path}' must be a color like #A33A3A." |
| `color.primary` below 4.5:1 against white | "'{path}' is too light: white text on it must have a contrast of at least 4.5:1." |
| Choice not in the list | "'{path}' must be one of: {options}." |
| Number out of range or not whole | "'{path}' must be a whole number from {min} to {max}." |
| Not a boolean | "'{path}' must be true or false." |
| Image not an ID above 0 or `null` | "'{path}' must be an uploaded image's ID, or null for none." |

The image upload is multipart, so no validator runs; the controller and `DesignImages` check it ([Image Upload](#image-upload)). The thank-you page's translations belong to the Languages step's `thankYouTranslations` (`SurveyThankYouTranslationsValidator`): supported languages only ("Only these translation languages are supported: gu."), each with a non-blank heading ("Translated thank-you heading is required.") of at most 120 characters and a non-null message ("Translated thank-you message is required.") of at most 1000, keyed by language (`ThankYouTranslations[gu].Heading`).

### Order of Checks on a Write

Every write runs the same layers in order; the first failing check answers.

```mermaid
flowchart TD
    A[Request] --> B{SSO token valid?}
    B -- no --> R401[401]
    B -- yes --> C{"AsmAuthorize: x-app-* position valid<br/>and has SUR Create / Update / Delete?"}
    C -- no --> R403[403 Access denied]
    C -- yes --> D{"Idempotency-Key (theme POST only)<br/>well-formed, not in progress, same body?"}
    D -- bad key --> R400a[400]
    D -- in progress --> R409a[409]
    D -- other body --> R422[422]
    D -- stored response --> REPLAY[Replay stored 201]
    D -- new key or none --> E{"Body passes validator?<br/>(JSON bodies only)"}
    E -- no --> R400b[400 field errors]
    E -- yes --> F{"Department scope resolved<br/>(own + ASM granted)?"}
    F -- no --> R403b[403 Access denied]
    F -- yes --> G{"Survey (design PUT), theme (theme PUT, DELETE)<br/>or target department (theme POST, upload)<br/>in manageable departments?"}
    G -- no --> R404[404, same as a missing ID]
    G -- yes --> H{"Service rules<br/>(theme, locks, images, name, use)"}
    H -- invalid --> R400c[400]
    H -- conflict --> R409b[409 Conflict]
    H -- ok --> I[("Write with audit stamps<br/>(design save: under the survey lock)")]
    I --> OK[201 / 204]
```

Every rule failure leaves the tables unchanged: the design save checks and writes in one transaction, and a theme or image write is a single statement after its checks.

### Design Save

`PUT /surveys/{id}/design` replaces the theme, the overrides and the thank-you page together, except the page's translations: the Languages step sets those, and a design save keeps them as stored.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `SaveSurveyDesignDtoValidator` | none | 400 |
| The survey is in a manageable department | Controller → `ISurveyService.IsInDepartmentsAsync` | `Survey` by ID, `DepartmentId IN (...)` | 404 |
| The survey is active; lock it until the transaction ends | `SurveyDesignService.SaveAsync` → `LockAndGetAsync` | `Survey` by ID, `IsDeleted = 0`, `WITH (UPDLOCK, ROWLOCK)`, then the row | 404 |
| The theme, when sent, exists and is active | `ISurveyThemeRepository.GetByIdAsync` | `SurveyTheme` by ID, `IsDeleted = 0` | 400 "Theme {id} does not exist." |
| The theme is a GSS theme or one of the **survey's** department (not just any manageable one) | `SurveyThemes.IsAvailableTo` | none | 400 "Theme {id} belongs to another department." |
| No override names a setting the theme locks | Service, against the theme's `lockedPaths` | none | 409 "The theme locks these settings: {settings}." (sorted, comma-separated) |
| Every image the overrides name is an active image of the survey's department | `DesignAssets.FindMissingAsync` → `FindInDepartmentAsync` | `DesignAsset` by IDs, `DepartmentId`, `IsDeleted = 0`; none when no image is named | 400 "Image {id} does not exist in the department." or "Images {ids} do not exist in the department." |

On success, in the same transaction:

- **Only real changes are stored.** An override equal to the theme's value is dropped, and colors are stored in upper case, so the stored overrides are exactly what the survey changes. An override that equals the theme today stays dropped if the theme changes later.
- **A version is added** to `dbo.SurveyDesignVersion` (theme, overrides, page without translations), unless the newest version already holds the same values, compared as stored text. A rejected save adds none.
- **The design row** is inserted by the first save (with no translations) and updated by later ones, writing `SurveyThemeId`, `OverridesJson`, `ThankYouJson`, `LastUpdated` and `LastUpdatedBy`. The survey lock makes two first saves queue, so they never both insert.

A design can be changed while the survey is published; there is no published-survey lock on the look. Concurrent saves of one survey are last write wins.

### Theme Create

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `SaveSurveyThemeDtoValidator` | none | 400 |
| `departmentId` sent | Controller | none | 400 "Department is required." |
| `departmentId` is a manageable department | Controller | none (scope from ASM, cached per request) | 404 "Department not found" |
| No active theme of the department has the trimmed name | `SurveyThemeService.CreateAsync` → `NameExistsAsync` | `SurveyTheme` by `DepartmentId`, `Name`, `IsDeleted = 0` | 409 "The department already has a theme named '{name}'." |
| Every image the tokens name is an active image of the department | `DesignAssets.FindMissingAsync` → `FindInDepartmentAsync` | `DesignAsset` by IDs, `DepartmentId`, `IsDeleted = 0` | 400 "Image {id} does not exist in the department." |
| No concurrent create took the name | `UX_SurveyTheme_DepartmentId_Name` | the insert itself | 409 (unique violation) |

On success the repository inserts the theme with **every** setting (those left out take the GSS default's values; colors in upper case), the locks sorted, `Version` 1 and audit stamps, and returns 201 with the theme and `usedBySurveys: 0`. With an `Idempotency-Key`, the insert and the stored response commit together.

### Theme Update

`PUT /survey-themes/{id}` replaces the whole theme: name, settings and locks. Settings left out take the GSS default's values again.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Body valid | `SaveSurveyThemeDtoValidator` | none | 400 |
| The theme is active and a GSS theme or one of a manageable department | `SurveyThemeService.UpdateAsync` → `FindWritableAsync` | `SurveyTheme` by ID, `IsDeleted = 0` | 404 |
| The theme is not a GSS theme | `FindWritableAsync` | none | 409 "GSS themes can't be changed." |
| A sent `departmentId` is the theme's own | Service | none | 400 "A theme can't move to another department." |
| No other active theme of the department has the trimmed name | `NameExistsAsync` | `SurveyTheme` by `DepartmentId`, `Name`, `IsDeleted = 0`, `SurveyThemeId <> @id` | 409 "The department already has a theme named '{name}'." |
| Every image the tokens name is an active image of the theme's department | `DesignAssets.FindMissingAsync` | `DesignAsset` by IDs, `DepartmentId`, `IsDeleted = 0` | 400 "Image {id} does not exist in the department." |
| The theme was not deleted between the read and the write | `UPDATE ... WHERE [IsDeleted] = 0` | the update itself | 404 |

The update raises `Version` and writes `Name`, `TokensJson`, `LockedPathsJson`, `Version`, `LastUpdated` and `LastUpdatedBy`. A survey references its theme, so the change reaches every survey using it at once, keeping their own overrides. A new lock does not remove overrides surveys already store (see [Known Limits](#known-limits)). Concurrent edits of one theme are last write wins.

### Theme Delete

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| The theme is active and a GSS theme or one of a manageable department | `SurveyThemeService.DeleteAsync` → `FindWritableAsync` | `SurveyTheme` by ID, `IsDeleted = 0` | 404 (also for an already-deleted theme) |
| The theme is not a GSS theme | `FindWritableAsync` | none | 409 "GSS themes can't be changed." |
| No active survey's active design uses the theme | `CountSurveysByThemeAsync` | `SurveyDesign` ⋈ `Survey`, both `IsDeleted = 0`, by `SurveyThemeId` | 409 "The theme is used by {n} survey(s); give them another theme first." |

Delete is soft: `IsDeleted = 1`, `LastUpdated`, `LastUpdatedBy`. Deleted surveys' designs and every version keep the theme's ID; their reads fall back to the GSS default theme, as does a design whose theme was deleted while it was being saved. A theme deleted by a concurrent request between the check and the delete answers 204.

### Image Upload

`POST /design-assets` takes multipart `departmentId` and `file`.

| Check | Where | Query | Result |
| --- | --- | --- | --- |
| Request at most 2 MB plus 64 KB | `[RequestSizeLimit]`, `[RequestFormLimits]` | none | 413 |
| `departmentId` is a manageable department (a missing field binds as 0) | Controller | none | 404 "Department not found" |
| A non-empty `file` part | Controller | none | 400 "An image file is required." |
| File at most 2 MB | Controller, then `DesignImages.Check` | none | 400 "The image is larger than 2 MB." |
| PNG, JPEG or WebP, read from the file's own bytes (signature and header), never its name or the content type sent | `DesignImages.Check` | none | 400 "The file is not a PNG, JPEG or WebP image." |
| 1 to 4000 pixels each way | `DesignImages.Check` | none | 400 "The image is {w} × {h} pixels; the largest is 4000 × 4000." |
| The same bytes are not already stored in the department | `DesignAssetService.UploadAsync` → `GetByHashAsync` | `DesignAsset` by `DepartmentId`, `Sha256`, `IsDeleted = 0` (no bytes read) | 201 with the stored image, nothing added |
| No concurrent upload stored the same bytes | `UX_DesignAsset_DepartmentId_Sha256` | the insert itself | 409 (unique violation); the retry finds the first |

SVG is refused because it can carry script. On success the repository inserts the image with its type, SHA-256, size and bytes and returns 201 with `Location` and the image's details (never the bytes). Images are never changed or deleted.

### Reads

| Endpoint | Rule |
| --- | --- |
| `GET /surveys/{id}/design` | 404 unless the survey is active and in a manageable department. A survey without a design row gets the GSS default design (`isSaved: false`, default theme, no overrides, default page). The theme is read as it is now; a theme deleted since gives the GSS default theme, with the survey's overrides kept. |
| `GET /surveys/{id}/design/versions` | 404 as above. The newest 50 versions, newest first. `changes` is the number of overrides; `themeName` is null for the GSS default theme and for a theme deleted since. |
| `GET /surveys/{id}/design/versions/{versionId}` | 404 as above, and for a missing version or another survey's version. `theme` is the theme **as it is now** (the GSS default when deleted since); `overrides` and `thankYou` are as saved, `thankYou` without translations. |
| `GET /survey-themes` | The GSS default first, then the active GSS themes by name, then the active themes of the manageable departments by name. Department themes carry `usedBySurveys` (active surveys whose design uses them); GSS themes have it null. |
| `GET /survey-themes/{id}` | 404 unless the theme is active and a GSS theme or one of a manageable department. The built-in GSS default has no ID, so it is only in the list. |
| `GET /design-assets/{id}` | 404 unless the image is active and of a manageable department. Returns the bytes with the stored content type. |

The design, version and theme reads carry `[ClientCache]`: a 200 gets `Cache-Control: private, no-cache` and a weak ETag, and a matching `If-None-Match` gets 304, so a browser revalidates after every write. The image download sets its own headers instead (see [Endpoints](#endpoints)).

There is no restore endpoint: the Design step opens a version and saves it with `PUT`, so every rule (theme available, locks, images) is checked again. The Languages step's thank-you translations are not versioned, and a clone starts with no history.

## Authorization and Department Scoping

The module code `SUR` (`ModuleCode.Surveys`) must match the module configured in ASM; confirm it before deploying. `[AsmAuthorize]` validates the caller's position through the headers, as described in [asm-authorization.md](../architecture/asm-authorization.md), and the controllers reuse that cached result through `IDepartmentAccessScopeProvider` (once per request).

| Action | ASM access type |
| --- | --- |
| Get design, list and get versions, list and get themes, download an image | View |
| Save a design, replace a theme, upload an image | Update |
| Create a theme | Create |
| Delete a theme | Delete |

Callers work only inside their **manageable departments**: the department of their `x-app-department-id` header plus the ones ASM shares with their position ([asm-authorization.md](../architecture/asm-authorization.md#department-access-granted-departments)).

- A survey, department theme or image of another department answers 404, the same as a missing ID, so IDs cannot be probed.
- The theme list holds the GSS default, the GSS themes and the manageable departments' themes. GSS themes are visible to every department and changeable by none.
- A design may use only a theme of the **survey's** department, not of any manageable department; the same holds for its images.
- A scope that cannot be resolved answers 403 "Access denied" (the reason is logged by the authorization handler, never returned). An ASM failure while reading department access is an outage (503), never a silent fallback to the own department.

## Request and Response Examples

Illustrative values; headers other than `x-app-*` and the bearer token are omitted.

Save a design on a department theme:

```http
PUT /api/v1/surveys/12/design

{
  "surveyThemeId": 4,
  "overrides": { "density": "compact", "background.color": "#fbf1ee" },
  "thankYou": {
    "heading": "Thank you",
    "message": "Your report has been submitted.",
    "picture": "check",
    "showClose": true
  }
}
```

```http
HTTP/1.1 204 No Content
```

`OverridesJson` now holds `{"background.color":"#FBF1EE","density":"compact"}` (minus any value equal to theme 4's), and a version is added.

Read it back:

```http
GET /api/v1/surveys/12/design
```

```json
{
  "succeeded": true,
  "message": "Survey design retrieved successfully",
  "data": {
    "isSaved": true,
    "theme": {
      "surveyThemeId": 4,
      "name": "Blue report",
      "departmentId": 30,
      "version": 3,
      "tokens": { "color.primary": "#1F5FBF", "density": "comfortable", "...": "every setting" },
      "lockedPaths": ["font.family"],
      "usedBySurveys": null
    },
    "overrides": { "background.color": "#FBF1EE", "density": "compact" },
    "thankYou": {
      "heading": "Thank you",
      "message": "Your report has been submitted.",
      "picture": "check",
      "showClose": true,
      "translations": { "gu": { "heading": "આભાર", "message": "તમારો રિપોર્ટ સબમિટ થયો." } }
    }
  }
}
```

Changing a setting the theme locks:

```http
PUT /api/v1/surveys/12/design

{ "surveyThemeId": 4, "overrides": { "font.family": "Ovo" }, "thankYou": { "heading": "Thank you", "message": "", "picture": "none", "showClose": false } }
```

```http
HTTP/1.1 409 Conflict

{
  "succeeded": false,
  "message": "The theme locks these settings: font.family.",
  "errors": [{ "errorId": "same-as-the-X-Correlation-Id-header", "statusCode": 409, "message": "The theme locks these settings: font.family." }]
}
```

Upload a logo:

```http
POST /api/v1/design-assets
Content-Type: multipart/form-data; boundary=...

departmentId=30, file=logo.png
```

```http
HTTP/1.1 201 Created
Location: /api/v1/design-assets/7

{
  "succeeded": true,
  "message": "Design asset uploaded successfully",
  "data": { "designAssetId": 7, "departmentId": 30, "contentType": "image/png", "byteLength": 48211, "width": 600, "height": 200 }
}
```

The design then sets `"header.logoAssetId": 7`.

## Code Map

| Layer | File |
| --- | --- |
| Core | Entities ([SurveyDesign.cs](../../src/GSS.Core/Entities/SurveyDesign.cs), [SurveyDesignVersion.cs](../../src/GSS.Core/Entities/SurveyDesignVersion.cs), [SurveyTheme.cs](../../src/GSS.Core/Entities/SurveyTheme.cs), [DesignAsset.cs](../../src/GSS.Core/Entities/DesignAsset.cs)), repository interfaces ([ISurveyDesignRepository.cs](../../src/GSS.Core/Interfaces/ISurveyDesignRepository.cs), [ISurveyDesignVersionRepository.cs](../../src/GSS.Core/Interfaces/ISurveyDesignVersionRepository.cs), [ISurveyThemeRepository.cs](../../src/GSS.Core/Interfaces/ISurveyThemeRepository.cs), [IDesignAssetRepository.cs](../../src/GSS.Core/Interfaces/IDesignAssetRepository.cs)) |
| Business | Services ([SurveyDesignService.cs](../../src/GSS.Business/Services/SurveyDesignService.cs), [SurveyThemeService.cs](../../src/GSS.Business/Services/SurveyThemeService.cs), [DesignAssetService.cs](../../src/GSS.Business/Services/DesignAssetService.cs)), helpers ([SurveyThemeTokens.cs](../../src/GSS.Business/Helpers/SurveyThemeTokens.cs) for settings, defaults, checks and contrast, [SurveyThemes.cs](../../src/GSS.Business/Helpers/SurveyThemes.cs), [SurveyThankYou.cs](../../src/GSS.Business/Helpers/SurveyThankYou.cs), [SurveyDesignVersions.cs](../../src/GSS.Business/Helpers/SurveyDesignVersions.cs), [DesignImages.cs](../../src/GSS.Business/Helpers/DesignImages.cs) for image type and size from the bytes, [DesignAssets.cs](../../src/GSS.Business/Helpers/DesignAssets.cs)), validators ([SaveSurveyDesignDtoValidator.cs](../../src/GSS.Business/Validators/SaveSurveyDesignDtoValidator.cs), [SaveSurveyThankYouDtoValidator.cs](../../src/GSS.Business/Validators/SaveSurveyThankYouDtoValidator.cs), [SaveSurveyThemeDtoValidator.cs](../../src/GSS.Business/Validators/SaveSurveyThemeDtoValidator.cs), [SurveyThankYouTranslationsValidator.cs](../../src/GSS.Business/Validators/SurveyThankYouTranslationsValidator.cs) for the Languages step) |
| Infrastructure | Repositories ([SurveyDesignRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyDesignRepository.cs), [SurveyDesignVersionRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyDesignVersionRepository.cs), [SurveyThemeRepository.cs](../../src/GSS.Infrastructure/Repositories/SurveyThemeRepository.cs), [DesignAssetRepository.cs](../../src/GSS.Infrastructure/Repositories/DesignAssetRepository.cs)), registered in `DataAccessExtensions`; migrations [GSS-011](../../src/GSS.Infrastructure/DbUp/Migrations/20261128-180000-GSS-011-Survey-Design.sql), [GSS-012](../../src/GSS.Infrastructure/DbUp/Migrations/20261129-090000-GSS-012-Design-Assets.sql), [GSS-013](../../src/GSS.Infrastructure/DbUp/Migrations/20261130-090000-GSS-013-Survey-Design-Versions.sql) |
| Api | [SurveyDesignController.cs](../../src/GSS.Api/Controllers/SurveyDesignController.cs) (on `SurveyScopedControllerBase`), [SurveyThemeController.cs](../../src/GSS.Api/Controllers/SurveyThemeController.cs), [DesignAssetController.cs](../../src/GSS.Api/Controllers/DesignAssetController.cs) |

`SurveyLanguageService` writes the thank-you translations, `SurveyRenderService` returns the design, `SurveyProgressService` adds the `design` step and `SurveyCloneService` copies the design. Service registration is in `Business/DependencyInjection.cs`; validators are discovered by assembly scanning.

## Testing

- Unit, `SurveyDesignServiceTests`: missing survey 404; a never-saved survey reads as the default design; a saved one has the theme with every setting, its overrides and page; a theme deleted since falls back to the default theme keeping the overrides; the first save locks the survey and adds the row, a second updates the same row; the Languages step's translations kept, none on a first save; overrides equal to the theme dropped and colors upper-cased; a locked setting 409 writing nothing, a setting locked by another theme fine; a theme of another department 400; images of the department stored, others 400 writing nothing; versions added without translations, none for an unchanged or rejected save; history newest first with theme names; versions of a missing or another survey 404; a version on a theme deleted since reads the default theme.
- Unit, `SurveyThemeServiceTests`: the list starts with the default, then stored themes in order, counting use of department themes; get finds GSS and own themes, not another department's; create stores every setting, sorted locks and version 1, without a department fails, a taken name 409, another department's image 400; replace raises the version, another department's theme 404, a GSS theme 409, a move 400, deleted meanwhile 404; delete of an unused theme, of a used one 409, of a GSS or unseen one rejected.
- Unit, `DesignAssetServiceTests`: a new image stored with its hash and size; the same bytes return the stored image; a non-image fails; the download only in the caller's departments.
- Unit, helpers and validators: `SurveyThemeTokensTests` (defaults complete and valid, each setting kind, the primary color's contrast, image IDs, upper-cased colors, untrusted stored JSON, ordered serialization), `DesignImagesTests` (type and size from the bytes, other files refused, empty or too large files, pixel limits), `SaveSurveyDesignValidatorTests`, `SaveSurveyThemeValidatorTests`.
- Unit, controllers: `SurveyDesignControllerTests`, `SurveyThemeControllerTests` and `DesignAssetControllerTests` (403 without a scope, 404 outside it without calling the service, upload without a file 400, the download tagged by its hash and cached privately, a missing image 404 without caching).
- Unit, the design cases in `SurveyProgressServiceTests`, `SurveyCloneServiceTests`, `SurveyLanguageServiceTests` and `SurveyRenderServiceTests`.
- Integration (needs SQL Server), `SurveyDesignApiIntegrationTests`: `Design_IsListedSavedReadAndCloned` (themes per department, save twice, read back, Gujarati thank-you text from the Languages step kept by a later design save, progress, clone); `DesignHistory_HoldsEachChange_NewestFirst_AndStaysWithItsSurvey` (each change once, none for a clone); `Design_ThatBreaksARule_IsRejected_WritingNothing`.
- Integration, `SurveyThemeApiIntegrationTests`: `Image_IsUploadedOnce_AndDownloadedWithItsHashAsEntityTag` (an upload over 1 MB stored once, 304 on the entity tag); `Image_ThatIsNotAnAcceptedImage_OrOfAnotherDepartment_IsRejected`; `DepartmentTheme_IsCreatedUsedChangedAndDeleted`; `SurveyDesign_MayShowOnlyItsDepartmentsImages`.
- Integration, `RequestValidationIntegrationTests` (a blank theme name 400) and `SchemaDesignIntegrationTests` (indexes, foreign keys and column types of the new tables).
- Architecture: `RepositorySqlTests` checks the repositories build SQL from constants; `MigrationScriptTests` pins the three migrations' hashes; `RouteConstraintTests` the `int:min(1)` routes.

See [testing-comprehensive-guide.md](../testing/testing-comprehensive-guide.md) for commands.

## Known Limits

- **No separate ASM codes.** Themes and uploads use `SUR`. The Advanced settings (`card.style`, `card.radius`, `density`, `choices`) are not permission-gated. Dedicated codes (`SURTHM` for themes, `SURDSN` for the Advanced level) are a nice-to-have, not planned yet.
- **Theme changes apply at once.** A survey references its theme, so replacing a theme changes every survey that uses it, published ones included.
- **Locks apply at save time.** A lock added to a theme later does not remove overrides that surveys already store: their reads still return them, and their next design save is 409 until the override is dropped.
- **A survey that moves keeps its design.** A survey without questions can move to another department ([surveys-feature.md](surveys-feature.md)); its design keeps a theme and images of the old department. The next design save rejects the theme (400) until another is picked, and the legacy entry's image download, limited to the survey's department, answers 404 for the old images.
- **Thank-you translations count as a design.** A Languages save that adds thank-you translations to a survey with no design creates the row, so the design reads as saved (`isSaved: true`) and the `design` step as `complete` with the GSS default look.
- **History starts with GSS-013.** A design saved before that migration has no versions until it is saved again; the list shows only the newest 50.
- **Unused images are kept.** Nothing deletes an image, even when no design or theme references it.
- **GSS themes come only with migrations.** No endpoint adds or changes one.

## References

- [surveys-feature.md](surveys-feature.md) for the other survey steps, the survey lock, Languages and clone
- [survey-render-feature.md](survey-render-feature.md) for drawing a survey with its design
- [survey-legacy-url-compatibility.md](../architecture/survey-legacy-url-compatibility.md) for the legacy survey entry and its image route
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]`, the caller headers and department access
- [error-contract.md](../architecture/error-contract.md) for status codes and the error envelope
- [idempotency-analysis.md](../architecture/idempotency-analysis.md) for `[Idempotent]` on theme create
- [dbup-migrations.md](../guides/dbup-migrations.md) for migration rules
- [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md) for the indexes
