using System.Text.Json;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// How a survey looks. A save runs in a transaction that first locks the survey, like the other survey steps, so two
/// saves of one survey never both insert a design row. An override equal to the theme's value is not stored, so the
/// stored overrides are exactly what the survey changes. Each save that changes the design adds a version to its history
/// (<c>dbo.SurveyDesignVersion</c>) in the same transaction.
/// </summary>
public class SurveyDesignService(
    ISurveyRepository surveyRepository,
    ISurveyThemeRepository themeRepository,
    ISurveyDesignRepository designRepository,
    ISurveyDesignVersionRepository versionRepository,
    IDesignAssetRepository assetRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyDesignService> logger)
    : ISurveyDesignService
{
    /// <inheritdoc />
    public async Task<Result<SurveyDesignDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        if (await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<SurveyDesignDto>.NotFound();
        }

        var design = await designRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (design is null)
        {
            return Result<SurveyDesignDto>.Success(new SurveyDesignDto
            {
                Theme = SurveyThemes.Default,
                ThankYou = SurveyThankYou.Default
            });
        }

        // A theme deleted since leaves the survey on the default theme, with its own overrides kept.
        var theme = design.SurveyThemeId is { } themeId
            ? await themeRepository.GetByIdAsync(themeId, cancellationToken).ConfigureAwait(false)
            : null;
        return Result<SurveyDesignDto>.Success(new SurveyDesignDto
        {
            IsSaved = true,
            Theme = SurveyThemes.ToDto(theme),
            Overrides = SurveyThemeTokens.ParseOverrides(design.OverridesJson),
            ThankYou = SurveyThankYou.Parse(design.ThankYouJson)
        });
    }

    /// <inheritdoc />
    public async Task<Result<int>> SaveAsync(int surveyId, SaveSurveyDesignDto dto, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        return await unitOfWork.ExecuteInTransactionAsync(
            async ct =>
            {
                var survey = await surveyRepository.LockAndGetAsync(surveyId, ct).ConfigureAwait(false);
                if (survey is null)
                {
                    return Result<int>.NotFound();
                }

                SurveyTheme? theme = null;
                if (dto.SurveyThemeId is { } themeId)
                {
                    theme = await themeRepository.GetByIdAsync(themeId, ct).ConfigureAwait(false);
                    if (theme is null)
                    {
                        return Result<int>.Failure($"Theme {themeId} does not exist.");
                    }

                    if (!SurveyThemes.IsAvailableTo(theme, survey.DepartmentId))
                    {
                        return Result<int>.Failure($"Theme {themeId} belongs to another department.");
                    }
                }

                var themeDto = SurveyThemes.ToDto(theme);
                string[] locked = [.. dto.Overrides!.Keys.Where(themeDto.LockedPaths.Contains).Order(StringComparer.Ordinal)];
                if (locked.Length > 0)
                {
                    return Result<int>.Conflict($"The theme locks these settings: {string.Join(", ", locked)}.");
                }

                if (await DesignAssets.FindMissingAsync(assetRepository, dto.Overrides!, survey.DepartmentId, ct)
                    .ConfigureAwait(false) is { } missing)
                {
                    return Result<int>.Failure(missing);
                }

                Dictionary<string, JsonElement> overrides = new(StringComparer.Ordinal);
                foreach (var (path, value) in dto.Overrides!)
                {
                    var stored = SurveyThemeTokens.Normalize(path, value);
                    if (!JsonElement.DeepEquals(stored, themeDto.Tokens[path]))
                    {
                        overrides[path] = stored;
                    }
                }

                await WriteAsync(surveyId, theme?.SurveyThemeId, overrides, dto.ThankYou!, ct).ConfigureAwait(false);
                logger.LogInformation("Survey {SurveyId} design saved", surveyId);
                return Result<int>.Success(surveyId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteAsync(
        int surveyId,
        int? themeId,
        IReadOnlyDictionary<string, JsonElement> overrides,
        SaveSurveyThankYouDto thankYou,
        CancellationToken cancellationToken)
    {
        string overridesJson = SurveyThemeTokens.Serialize(overrides);
        var current = await designRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);

        // The translations belong to the Languages step, so they are kept as stored.
        string thankYouJson = SurveyThankYou.Serialize(new SurveyThankYouDto
        {
            Heading = thankYou.Heading,
            Message = thankYou.Message,
            Picture = thankYou.Picture,
            ShowClose = thankYou.ShowClose,
            Translations = current is null
                ? new Dictionary<string, SurveyThankYouTranslationDto>()
                : SurveyThankYou.Parse(current.ThankYouJson).Translations
        });
        await AddVersionAsync(surveyId, themeId, overridesJson, thankYou, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            await designRepository.AddAsync(
                new SurveyDesign
                {
                    SurveyId = surveyId,
                    SurveyThemeId = themeId,
                    OverridesJson = overridesJson,
                    ThankYouJson = thankYouJson
                },
                cancellationToken).ConfigureAwait(false);
            return;
        }

        current.SurveyThemeId = themeId;
        current.OverridesJson = overridesJson;
        current.ThankYouJson = thankYouJson;

        // The survey is locked, so its design row can't have been deleted meanwhile.
        await designRepository.UpdateAsync(current, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyDesignVersionSummaryDto>>> ListVersionsAsync(
        int surveyId, CancellationToken cancellationToken = default)
    {
        if (await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<IReadOnlyList<SurveyDesignVersionSummaryDto>>.NotFound();
        }

        var versions = await versionRepository
            .GetLatestAsync(surveyId, SurveyDesignVersions.ListLimit, cancellationToken)
            .ConfigureAwait(false);
        int[] themeIds = [.. versions.Select(v => v.SurveyThemeId).OfType<int>().Distinct()];
        var names = themeIds.Length == 0
            ? new Dictionary<int, string>()
            : (await themeRepository.FindByIdsAsync(themeIds, cancellationToken).ConfigureAwait(false))
                .ToDictionary(t => t.SurveyThemeId, t => t.Name);

        return Result<IReadOnlyList<SurveyDesignVersionSummaryDto>>.Success(
        [
            .. versions.Select(v => new SurveyDesignVersionSummaryDto
            {
                SurveyDesignVersionId = v.SurveyDesignVersionId,
                Saved = v.Created,
                SurveyThemeId = v.SurveyThemeId,
                ThemeName = v.SurveyThemeId is { } id ? names.GetValueOrDefault(id) : null,
                Changes = SurveyThemeTokens.ParseOverrides(v.OverridesJson).Count
            })
        ]);
    }

    /// <inheritdoc />
    public async Task<Result<SurveyDesignVersionDto>> GetVersionAsync(
        int surveyId, int surveyDesignVersionId, CancellationToken cancellationToken = default)
    {
        if (await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false) is null)
        {
            return Result<SurveyDesignVersionDto>.NotFound();
        }

        var version = await versionRepository.GetByIdAsync(surveyDesignVersionId, cancellationToken).ConfigureAwait(false);
        if (version is null || version.SurveyId != surveyId)
        {
            return Result<SurveyDesignVersionDto>.NotFound();
        }

        // A theme deleted since gives the default theme, with the version's own overrides kept, as a design does.
        var theme = version.SurveyThemeId is { } themeId
            ? await themeRepository.GetByIdAsync(themeId, cancellationToken).ConfigureAwait(false)
            : null;
        return Result<SurveyDesignVersionDto>.Success(new SurveyDesignVersionDto
        {
            SurveyDesignVersionId = version.SurveyDesignVersionId,
            Saved = version.Created,
            Theme = SurveyThemes.ToDto(theme),
            Overrides = SurveyThemeTokens.ParseOverrides(version.OverridesJson),
            ThankYou = SurveyDesignVersions.ParseThankYou(version.ThankYouJson)
        });
    }

    /// <summary>Adds the design to the survey's history, unless it is what the newest version already holds.</summary>
    private async Task AddVersionAsync(
        int surveyId,
        int? themeId,
        string overridesJson,
        SaveSurveyThankYouDto thankYou,
        CancellationToken cancellationToken)
    {
        string thankYouJson = SurveyDesignVersions.SerializeThankYou(thankYou);
        var latest = await versionRepository.GetLatestAsync(surveyId, 1, cancellationToken).ConfigureAwait(false);
        if (latest.Count > 0 && SurveyDesignVersions.Matches(latest[0], themeId, overridesJson, thankYouJson))
        {
            return;
        }

        await versionRepository.AddAsync(
            new SurveyDesignVersion
            {
                SurveyId = surveyId,
                SurveyThemeId = themeId,
                OverridesJson = overridesJson,
                ThankYouJson = thankYouJson
            },
            cancellationToken).ConfigureAwait(false);
    }
}
