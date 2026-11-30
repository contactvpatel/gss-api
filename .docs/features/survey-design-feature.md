# Survey Design Feature

[← Back to README](../README.md)

## Table of Contents

- [Overview](#overview)
- [Data Model](#data-model)
- [Design Settings](#design-settings)
- [Endpoints](#endpoints)
- [Business Rules](#business-rules)
- [Request and Response Examples](#request-and-response-examples)
- [Code Map](#code-map)
- [Testing](#testing)
- [Known Limits](#known-limits)
- [References](#references)

---

## Overview

The Design step of the survey wizard (before Review) sets how a survey looks: the theme it is based on, the settings it changes from that theme, and the thank-you page shown after submitting. The API stores and checks the design; the UI turns it into CSS. The same design renders in the designer, on the Preview page and wherever a survey is embedded.

A theme is a GSS theme (offered to every department) or one department's. The built-in **GSS default** theme lives in code (`SurveyThemeTokens.Defaults`), not in a row, so a survey whose design was never saved, or whose theme was deleted, still has a complete look.

This covers Phases 1 and 4 of the Survey Designer plan (gss-ui `docs/superpowers/plans/2026-11-28-survey-designer-plan.md`): storage, checks and endpoints for designs, department themes and design images. The separate ASM codes for themes and the Advanced level are left for later (see [Known Limits](#known-limits)).

## Data Model

Migration `GSS-011` adds `dbo.SurveyTheme` and `dbo.SurveyDesign`; `GSS-012` adds `dbo.DesignAsset` and a unique theme name per department; `GSS-013` adds `dbo.SurveyDesignVersion`, the design history.

**`dbo.SurveyTheme`**

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyThemeId` | `int identity` | Clustered primary key. |
| `DepartmentId` | `int null` | Null for a GSS theme. |
| `Name` | `nvarchar(100)` | Shown on the theme's card. |
| `TokensJson` | `nvarchar(max)` | JSON object of setting name to value (`ISJSON` check). |
| `LockedPathsJson` | `nvarchar(max)` | JSON array of the settings a survey using the theme can't change. |
| `Version` | `int` | Raised on each change of the theme. |
| audit columns | `bit`, `datetime2(3)`, `int` | Soft delete and audit stamps. |

Index `IX_SurveyTheme_DepartmentId` (`DepartmentId`, `Name`), filtered on `[IsDeleted] = 0`. `UX_SurveyTheme_DepartmentId_Name` (`GSS-012`) makes a name unique among a department's active themes; GSS themes are left out of it. `GSS-011` adds two GSS themes, **Ocean** and **Garden**, once each by name.

**`dbo.SurveyDesign`**

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyDesignId` | `int identity` | Clustered primary key. |
| `SurveyId` | `int` | Foreign key to `dbo.Survey`. One active row per survey (`UX_SurveyDesign_SurveyId`, unique, filtered on `[IsDeleted] = 0`). |
| `SurveyThemeId` | `int null` | Foreign key to `dbo.SurveyTheme`; null for the GSS default theme. Indexed by `IX_SurveyDesign_SurveyThemeId`. |
| `OverridesJson` | `nvarchar(max)` | JSON object of the settings the survey changes (`ISJSON` check). |
| `ThankYouJson` | `nvarchar(max)` | JSON object of the thank-you page (`ISJSON` check). |
| audit columns | `bit`, `datetime2(3)`, `int` | Soft delete and audit stamps. |

The legacy `dbo.Survey` table is not changed.

**`dbo.DesignAsset`**

| Column | Type | Notes |
| --- | --- | --- |
| `DesignAssetId` | `int identity` | Clustered primary key. |
| `DepartmentId` | `int` | The department whose designs may show the image. |
| `ContentType` | `nvarchar(50)` | `image/png`, `image/jpeg` or `image/webp`, from the file's bytes. |
| `Sha256` | `nvarchar(64)` | SHA-256 of `Content` in lower-case hex. Unique per department among active rows (`UX_DesignAsset_DepartmentId_Sha256`). |
| `ByteLength`, `Width`, `Height` | `int` | Size in bytes and pixels (each checked above zero). |
| `Content` | `varbinary(max)` | The image file. Never changed after upload. |
| audit columns | `bit`, `datetime2(3)`, `int` | Soft delete and audit stamps. |

**`dbo.SurveyDesignVersion`**

| Column | Type | Notes |
| --- | --- | --- |
| `SurveyDesignVersionId` | `int identity` | Clustered primary key. |
| `SurveyId` | `int` | Foreign key to `dbo.Survey`. `IX_SurveyDesignVersion_SurveyId` (`SurveyId`, `SurveyDesignVersionId` descending), filtered on `[IsDeleted] = 0`, serves the newest-first reads. |
| `SurveyThemeId` | `int null` | Foreign key to `dbo.SurveyTheme`; null for the GSS default theme. Indexed by `IX_SurveyDesignVersion_SurveyThemeId`. |
| `OverridesJson` | `nvarchar(max)` | The overrides as saved (`ISJSON` check). |
| `ThankYouJson` | `nvarchar(max)` | The thank-you page without translations (`ISJSON` check). |
| audit columns | `bit`, `datetime2(3)`, `int` | `Created` and `CreatedBy` say when and by whom it was saved. |

Images are stored in the database because they are few and at most 2 MB and GSS has no blob storage; `IDesignAssetRepository` is the one class to change for blob storage later. Repository reads leave out `Content` except `GetWithContentAsync`, so checking a design's images never loads bytes.

## Design Settings

A theme and a survey's overrides are both flat JSON objects of setting name to value. A theme holds every setting; overrides hold only the ones the survey changes. `SurveyThemeTokens.Rules` lists them:

| Setting | Value |
| --- | --- |
| `color.primary` | `#RRGGBB`; white text on it needs a contrast of at least 4.5:1 |
| `color.background` | `theme`, `light`, `medium`, `dark` or `grey` (tints are worked out from `color.primary` by the UI) |
| `background.kind` | `solid`, `dots`, `grid`, `stripes` or `image` |
| `background.color`, `background.patternColor` | `#RRGGBB` |
| `background.imageAssetId`, `header.imageAssetId`, `header.logoAssetId` | An uploaded image's ID, or `null` for none |
| `header.layout` | `banner`, `cover` or `plain` |
| `header.align` | `left` or `center` |
| `font.family` | `Inter`, `Ovo`, `Noto Serif` or `Mukta` |
| `font.size.heading` | 20 to 40 |
| `font.size.question` | 14 to 22 |
| `font.size.text` | 13 to 20 |
| `card.style` (Advanced) | `flat`, `outlined` or `elevated` |
| `card.radius` (Advanced) | 0 to 32 |
| `density` (Advanced) | `compact`, `comfortable` or `spacious` |
| `choices` (Advanced) | `boxes` or `chips` |
| `progressBar` | `true` or `false` |

Stored JSON is never trusted: a theme's tokens are read onto the defaults, so a setting that is missing or invalid takes the default value, and an invalid override is ignored.

## Endpoints

| Method | Route | Permission | Result |
| --- | --- | --- | --- |
| `GET` | `/api/v1/surveys/{id}/design` | `SUR` View | 200 with the design (the GSS default design when never saved), 404 |
| `PUT` | `/api/v1/surveys/{id}/design` | `SUR` Update | 204, 400, 404, 409 |
| `GET` | `/api/v1/survey-themes` | `SUR` View | 200: the GSS default theme, the other GSS themes, then those of the caller's own and granted departments |
| `GET` | `/api/v1/survey-themes/{id}` | `SUR` View | 200, 404 |
| `POST` | `/api/v1/survey-themes` | `SUR` Create | 201, 400, 404 (department not the caller's), 409 (name taken). `[Idempotent]` |
| `PUT` | `/api/v1/survey-themes/{id}` | `SUR` Update | 204, 400, 404, 409 (name taken, or a GSS theme) |
| `DELETE` | `/api/v1/survey-themes/{id}` | `SUR` Delete | 204, 404, 409 (surveys use it, or a GSS theme) |
| `POST` | `/api/v1/design-assets` | `SUR` Update | 201 with the image, 400, 404 (department not the caller's). Multipart: `departmentId` and `file` |
| `GET` | `/api/v1/design-assets/{id}` | `SUR` View | 200 with the image bytes, 304, 404 |
| `GET` | `/api/v1/surveys/{id}/render` | `SUR` View | 200 with everything the renderer needs, 404 |
| `GET` | `/api/v1/surveys/{id}/design/versions` | `SUR` View | 200: the design history, newest first, at most 50 (`surveyDesignVersionId`, `saved`, `surveyThemeId`, `themeName`, `changes`), 404 |
| `GET` | `/api/v1/surveys/{id}/design/versions/{versionId}` | `SUR` View | 200 with the version's `theme` (as it is now), `overrides` and `thankYou` page, 404 (also for another survey's version) |

A survey, theme or image of a department the caller can't manage is answered like a missing one (404), as for the other survey steps. The JSON `GET` responses carry `[ClientCache]`.

**Render.** `GET /surveys/{id}/render` answers an embedded survey (and any page drawing one) in one request: `surveyId`, `name`, `description`, `showSectionsAsSteps`, the `questions` in layout order (as `GET /surveys/{id}/questions`), the `sections` those questions are in (`sectionId`, `name`, `description`, whatever department owns the section), the `fieldRules` that are switched on, the `ruleLookups` they use (`actions`, `logicalOperators`, `comparisonOperators`) and the `design`. `SurveyRenderService` composes the existing reads one after another, outside a transaction; a survey deleted between them is 404.

**Image download caching.** An image ID names fixed bytes, so the download sets `Cache-Control: private, max-age=31536000, immutable` itself and a strong `ETag` of the SHA-256; `FileContentResult` answers a matching `If-None-Match` with 304. It is never `public`, and a 404 keeps the pipeline's `no-store`. `[ResponseCache]` is not used (`StructureTests` allows it only as `NoStore`).

**Upload size.** The API's body limit is 1 MB (`ApiPipeline:RequestLimits:MaxRequestBodySize`); the upload alone raises it to 2 MB plus 64 KB of multipart framing with `[RequestSizeLimit]` and `[RequestFormLimits]`. The upload has no `[Idempotent]`: a retried multipart request has a new boundary, so its hash would differ and the retry would get 422. It is safe to repeat anyway, because the same bytes return the stored image.

## Business Rules

- **Whole design per save.** `PUT` replaces the theme, the overrides and the thank-you page together, except the page's translations: the Languages step sets those (`PUT /surveys/{id}/languages`, `thankYouTranslations`), and a design save keeps them. Both saves lock the survey first. Concurrent saves are last write wins.
- **The survey is locked first.** A save runs in a transaction that locks the survey (`SurveyLocking.LockAndGetAsync`), like the other survey steps, so two first saves never both insert a row.
- **Theme.** Null means the GSS default. Otherwise the theme must exist (400 `Theme {id} does not exist.`) and be a GSS theme or one of the survey's department (400 `Theme {id} belongs to another department.`).
- **Locks.** An override of a setting the theme locks is 409 `The theme locks these settings: ...`.
- **Overrides equal to the theme are not stored**, and colours are stored in upper case, so the stored overrides are exactly what the survey changes.
- **Thank-you page.** Heading required, at most 120 characters. Message at most 1000 characters (empty allowed, line breaks kept). Picture `none`, `check` or `header`. `showClose` true or false. Text is stored unescaped, as Gujarati. Translations (set by the Languages step) only for supported languages (`gu`), each with a heading.
- **History.** Each design `PUT` adds a version to `dbo.SurveyDesignVersion` in its transaction, unless the newest version already holds the same theme, overrides and page; a rejected save adds none. Versions are only added, never changed. `themeName` is null for the GSS default theme and for a theme deleted since; reading such a version gives the default theme, as a design does. There is no restore endpoint: the Design step opens a version in the designer and saves it with `PUT`, so every rule (theme available, locks, images) is checked again. The Languages step's thank-you translations are not versioned, and a clone starts with no history.
- **Progress.** The `design` step follows coverage. It applies to every survey, is `complete` once a design is saved and `optional` before, and never blocks publishing.
- **Images.** An upload must be PNG, JPEG or WebP, read from the file's own bytes (magic number and header), never its name or the content type sent; SVG is refused because it can carry script. At most 2 MB and 4000 × 4000 pixels. The same bytes in the same department return the stored image. Two uploads of a new file at the same moment can race; the unique index rejects the second (409) and its retry finds the first.
- **Images in a design.** Every image a survey's overrides reference must be an active image of the survey's department (400 `Image {id} does not exist in the department.`). A department theme's images must be its department's.
- **Department themes.** `POST` needs `departmentId`, one of the caller's. Settings left out take the GSS default's values, so a stored theme always has every setting. Names are trimmed and unique within the department (409). Locks must be known settings, each once, and are stored sorted. `PUT` replaces the name, settings and locks, raises `Version`, and can't move a theme to another department (400). `DELETE` is 409 while active surveys use the theme (`The theme is used by N surveys; give them another theme first.`). GSS themes can't be changed or deleted (409). Concurrent edits of one theme are last write wins.
- **Used by.** Department themes carry `usedBySurveys`, the number of active surveys using them; it is null for GSS themes, which no department can change.
- **Clone.** A copy gets the same theme, overrides and thank-you page. It stays in the source's department, so the theme is still available to it.

## Request and Response Examples

`PUT /api/v1/surveys/12/design`:

```json
{
  "surveyThemeId": 4,
  "overrides": { "density": "compact", "background.color": "#FBF1EE" },
  "thankYou": {
    "heading": "Thank you",
    "message": "Your report has been submitted.",
    "picture": "check",
    "showClose": true
  }
}
```

`GET /api/v1/surveys/12/design` returns `isSaved`, the `theme` (`surveyThemeId`, `name`, `departmentId`, `version`, every setting in `tokens`, `lockedPaths`), the `overrides` and the `thankYou` page with its `translations` (`{ "gu": { "heading": "આભાર", "message": "તમારો રિપોર્ટ સબમિટ થયો." } }`).

## Code Map

| Layer | Files |
| --- | --- |
| Core | `Entities/SurveyTheme.cs`, `Entities/SurveyDesign.cs`, `Entities/DesignAsset.cs`, `Interfaces/ISurveyThemeRepository.cs`, `Interfaces/ISurveyDesignRepository.cs`, `Interfaces/IDesignAssetRepository.cs`, `Entities/SurveyDesignVersion.cs`, `Interfaces/ISurveyDesignVersionRepository.cs` |
| Infrastructure | `Repositories/SurveyThemeRepository.cs`, `Repositories/SurveyDesignRepository.cs`, `Repositories/DesignAssetRepository.cs`, `DbUp/Migrations/20261128-180000-GSS-011-Survey-Design.sql`, `DbUp/Migrations/20261129-090000-GSS-012-Design-Assets.sql`, `Repositories/SurveyDesignVersionRepository.cs`, `DbUp/Migrations/20261130-090000-GSS-013-Survey-Design-Versions.sql` |
| Business | `Helpers/SurveyThemeTokens.cs` (settings, defaults, checks, contrast), `Helpers/SurveyThankYou.cs`, `Helpers/SurveyThemes.cs`, `Helpers/DesignImages.cs` (image type and size from the bytes), `Helpers/DesignAssets.cs`, `Helpers/SurveyDesignVersions.cs`, `Services/SurveyDesignService.cs`, `Services/SurveyThemeService.cs`, `Services/DesignAssetService.cs`, `Validators/SaveSurveyDesignDtoValidator.cs`, `Validators/SaveSurveyThemeDtoValidator.cs`, `Validators/SaveSurveyThankYouDtoValidator.cs`, `Validators/SurveyThankYouTranslationsValidator.cs` (used by the Languages step) |
| Api | `Controllers/SurveyDesignController.cs`, `Controllers/SurveyThemeController.cs`, `Controllers/DesignAssetController.cs`, `Controllers/SurveyRenderController.cs` (with `Services/SurveyRenderService.cs` and `DTOs/SurveyRenderDto.cs`) |

`SurveyProgressService` adds the `design` step; `SurveyCloneService` copies the design.

## Testing

- Unit: `SurveyThemeTokensTests`, `DesignImagesTests`, `SaveSurveyDesignValidatorTests`, `SaveSurveyThemeValidatorTests`, `SurveyDesignServiceTests`, `SurveyThemeServiceTests`, `DesignAssetServiceTests`, `SurveyDesignControllerTests`, `SurveyThemeControllerTests`, `DesignAssetControllerTests`, `SurveyRenderServiceTests`, `SurveyRenderControllerTests`, plus the design cases in `SurveyProgressServiceTests` and `SurveyCloneServiceTests`.
- Integration: `SurveyDesignApiIntegrationTests` (themes listed per department, save twice, read back, Gujarati thank-you text from the Languages step kept by a later design save, progress, clone, history newest first with each change once and none for a clone, and each rejection writing nothing). `SurveyThemeApiIntegrationTests` (an upload over 1 MB stored once, download with its entity tag and 304, rejected files and departments, a department theme created, used, changed and deleted, and design images limited to the department). `SchemaDesignIntegrationTests` covers the new tables.

## Known Limits

- **No separate ASM codes.** Theme writes use `SUR` Create, Update and Delete, and uploads `SUR` Update. The Advanced settings (`card.style`, `card.radius`, `density`, `choices`, marked Advanced in `SurveyThemeTokens.Rules`) are not permission-gated. Dedicated codes (`SURTHM` for themes, `SURDSN` for the Advanced level) are a nice-to-have, not planned yet.
- **History starts with GSS-013.** A design saved before that migration has no versions until it is saved again.
- **Only the department's managers can draw a survey.** The render and image endpoints need `SUR` View and the survey's department in scope, like Preview. Respondents need a permission of their own once GSS takes answers (plan Decision 4).
- **Unused images are kept.** Nothing deletes an image no design references.
- **Theme changes apply at once.** A survey references its theme, so changing a theme changes every survey that uses it. A theme deleted while a survey was being saved with it leaves that survey on the GSS default theme, keeping its overrides.

## References

- [surveys-feature.md](surveys-feature.md) for the other survey steps, locking and clone
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and department scope
- [dbup-migrations.md](../guides/dbup-migrations.md) for migration rules
- [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md) for the indexes
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
