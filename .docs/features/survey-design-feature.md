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

This is Phase 1 of the Survey Designer plan (gss-ui `docs/superpowers/plans/2026-11-28-survey-designer-plan.md`): storage, checks and endpoints. Department theme editing, image upload and the Advanced-level permission come in later phases (see [Known Limits](#known-limits)).

## Data Model

Migration `GSS-011` adds two tables.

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

Index `IX_SurveyTheme_DepartmentId` (`DepartmentId`, `Name`), filtered on `[IsDeleted] = 0`. The migration adds two GSS themes, **Ocean** and **Garden**, once each by name.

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

## Design Settings

A theme and a survey's overrides are both flat JSON objects of setting name to value. A theme holds every setting; overrides hold only the ones the survey changes. `SurveyThemeTokens.Rules` lists them:

| Setting | Value |
| --- | --- |
| `color.primary` | `#RRGGBB`; white text on it needs a contrast of at least 4.5:1 |
| `color.background` | `theme`, `light`, `medium`, `dark` or `grey` (tints are worked out from `color.primary` by the UI) |
| `background.kind` | `solid`, `dots`, `grid`, `stripes` or `image` |
| `background.color`, `background.patternColor` | `#RRGGBB` |
| `background.imageAssetId`, `header.imageAssetId`, `header.logoAssetId` | `null` (image upload comes later) |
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

A survey of a department the caller can't manage is answered like a missing one (404), as for the other survey steps. `GET` responses carry `[ClientCache]`.

## Business Rules

- **Whole design per save.** `PUT` replaces the theme, the overrides and the thank-you page together. Concurrent saves are last write wins.
- **The survey is locked first.** A save runs in a transaction that locks the survey (`SurveyLocking.LockAndGetAsync`), like the other survey steps, so two first saves never both insert a row.
- **Theme.** Null means the GSS default. Otherwise the theme must exist (400 `Theme {id} does not exist.`) and be a GSS theme or one of the survey's department (400 `Theme {id} belongs to another department.`).
- **Locks.** An override of a setting the theme locks is 409 `The theme locks these settings: ...`.
- **Overrides equal to the theme are not stored**, and colours are stored in upper case, so the stored overrides are exactly what the survey changes.
- **Thank-you page.** Heading required, at most 120 characters. Message at most 1000 characters (empty allowed, line breaks kept). Picture `none`, `check` or `header`. `showClose` true or false. Translations only for supported languages (`gu`), each with a heading. Text is stored unescaped, as Gujarati.
- **Progress.** The `design` step follows coverage. It applies to every survey, is `complete` once a design is saved and `optional` before, and never blocks publishing.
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
    "showClose": true,
    "translations": { "gu": { "heading": "આભાર", "message": "તમારો રિપોર્ટ સબમિટ થયો." } }
  }
}
```

`GET /api/v1/surveys/12/design` returns `isSaved`, the `theme` (`surveyThemeId`, `name`, `departmentId`, `version`, every setting in `tokens`, `lockedPaths`), the `overrides` and the `thankYou` page.

## Code Map

| Layer | Files |
| --- | --- |
| Core | `Entities/SurveyTheme.cs`, `Entities/SurveyDesign.cs`, `Interfaces/ISurveyThemeRepository.cs`, `Interfaces/ISurveyDesignRepository.cs` |
| Infrastructure | `Repositories/SurveyThemeRepository.cs`, `Repositories/SurveyDesignRepository.cs`, `DbUp/Migrations/20261128-180000-GSS-011-Survey-Design.sql` |
| Business | `Helpers/SurveyThemeTokens.cs` (settings, defaults, checks, contrast), `Helpers/SurveyThankYou.cs`, `Helpers/SurveyThemes.cs`, `Services/SurveyDesignService.cs`, `Services/SurveyThemeService.cs`, `Validators/SaveSurveyDesignDtoValidator.cs`, `Validators/SurveyThankYouDtoValidator.cs` |
| Api | `Controllers/SurveyDesignController.cs`, `Controllers/SurveyThemeController.cs` |

`SurveyProgressService` adds the `design` step; `SurveyCloneService` copies the design.

## Testing

- Unit: `SurveyThemeTokensTests`, `SaveSurveyDesignValidatorTests`, `SurveyDesignServiceTests`, `SurveyThemeServiceTests`, `SurveyDesignControllerTests`, plus the design cases in `SurveyProgressServiceTests` and `SurveyCloneServiceTests`.
- Integration: `SurveyDesignApiIntegrationTests` (themes listed per department, save twice, read back, Gujarati round trip, progress, clone, and each rejection writing nothing). `SchemaDesignIntegrationTests` covers the new tables.

## Known Limits

- **No image upload yet.** Every image setting must be null until `dbo.DesignAsset` and the upload endpoints arrive (plan Phase 4).
- **Department themes are read-only.** They can be listed and used, but created, changed and locked only through the database until the theme endpoints arrive (plan Phase 4).
- **Advanced settings are not permission-gated yet.** `card.style`, `card.radius`, `density` and `choices` are marked Advanced in `SurveyThemeTokens.Rules`; the `SURDSN` check comes with the ASM codes (plan Phase 4).
- **Theme changes apply at once.** A survey references its theme, so changing a theme changes every survey that uses it.

## References

- [surveys-feature.md](surveys-feature.md) for the other survey steps, locking and clone
- [asm-authorization.md](../architecture/asm-authorization.md) for `[AsmAuthorize]` and department scope
- [dbup-migrations.md](../guides/dbup-migrations.md) for migration rules
- [database-indexing-guidelines.md](../standards/database-indexing-guidelines.md) for the indexes
- [api-response-formats.md](../standards/api-response-formats.md) for the response envelope
