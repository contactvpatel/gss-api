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
/// A survey's language settings, and the translations of its thank-you page, which are kept in the survey's design. A
/// save runs in a transaction that first locks the survey, because the stored JSON is read, changed and written back;
/// the Design step's save takes the same lock. Switching multi-language off clears the primary language and every
/// translation.
/// </summary>
public class SurveyLanguageService(
    ISurveyRepository surveyRepository,
    ISurveyDesignRepository designRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyLanguageService> logger)
    : ISurveyLanguageService
{
    private const string LanguageGroup = "PrimaryLanguageId";
    private const string NoTranslations = "{}";

    private static readonly IReadOnlyDictionary<string, SurveyThankYouTranslationDto> NoThankYouTranslations =
        new Dictionary<string, SurveyThankYouTranslationDto>();

    /// <inheritdoc />
    public async Task<Result<SurveyLanguagesDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<SurveyLanguagesDto>.NotFound();
        }

        var design = await designRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        string primary = SurveyLanguageCodes.English;
        if (survey.EnableMultiLanguage && survey.PrimaryLanguageId is { } primaryId)
        {
            var codes = await surveyRepository.GetCodesAsync(cancellationToken).ConfigureAwait(false);
            primary = SurveyLanguageCodes.FromName(
                codes.FirstOrDefault(c => c.GroupName == LanguageGroup && c.CodeId == primaryId)?.Name);
        }

        return Result<SurveyLanguagesDto>.Success(new SurveyLanguagesDto
        {
            EnableMultiLanguage = survey.EnableMultiLanguage,
            PrimaryLanguageId = survey.PrimaryLanguageId,
            PrimaryLanguage = primary,
            Translations = SurveyTranslations.Parse(survey.LanguageMetadata),
            ThankYouTranslations = design is null ? NoThankYouTranslations : SurveyThankYou.Parse(design.ThankYouJson).Translations
        });
    }

    /// <inheritdoc />
    public async Task<Result<int>> UpdateAsync(
        int surveyId, UpdateSurveyLanguagesDto dto, CancellationToken cancellationToken = default)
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

                bool enabled = dto.EnableMultiLanguage!.Value;
                int? language = enabled ? dto.PrimaryLanguageId : null;
                if (language is { } added && added != survey.PrimaryLanguageId)
                {
                    var codes = await surveyRepository.GetCodesAsync(ct).ConfigureAwait(false);
                    if (!codes.Any(c => c.GroupName == LanguageGroup && c.CodeId == added))
                    {
                        return Result<int>.Failure($"Language {added} does not exist.");
                    }
                }

                string metadata = enabled ? SurveyTranslations.Serialize(survey.LanguageMetadata, dto.Translations!) : NoTranslations;
                bool changed = false;
                if (enabled != survey.EnableMultiLanguage || language != survey.PrimaryLanguageId
                    || metadata != (survey.LanguageMetadata ?? NoTranslations))
                {
                    survey.EnableMultiLanguage = enabled;
                    survey.PrimaryLanguageId = language;
                    survey.LanguageMetadata = metadata;
                    if (!await surveyRepository.UpdateLanguagesAsync(survey, ct).ConfigureAwait(false))
                    {
                        return Result<int>.NotFound();
                    }

                    changed = true;
                }

                // Off clears the thank-you translations too; left out, they are kept.
                var thankYou = enabled ? dto.ThankYouTranslations : NoThankYouTranslations;
                if (thankYou is not null)
                {
                    changed |= await WriteThankYouAsync(surveyId, thankYou, ct).ConfigureAwait(false);
                }

                if (changed)
                {
                    logger.LogInformation("Survey {SurveyId} languages changed", surveyId);
                }

                return Result<int>.Success(surveyId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Stores the thank-you page's translations in the survey's design, keeping the rest of it. A survey without a design
    /// gets the default one, unless there is nothing to store. True when something was written.
    /// </summary>
    private async Task<bool> WriteThankYouAsync(
        int surveyId,
        IReadOnlyDictionary<string, SurveyThankYouTranslationDto> translations,
        CancellationToken cancellationToken)
    {
        var current = await designRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (current is null)
        {
            if (translations.Count == 0)
            {
                return false;
            }

            await designRepository.AddAsync(
                new SurveyDesign
                {
                    SurveyId = surveyId,
                    OverridesJson = NoTranslations,
                    ThankYouJson = SurveyThankYou.Serialize(SurveyThankYou.Default with { Translations = translations })
                },
                cancellationToken).ConfigureAwait(false);
            return true;
        }

        var page = SurveyThankYou.Parse(current.ThankYouJson);
        string json = SurveyThankYou.Serialize(page with { Translations = translations });
        if (json == SurveyThankYou.Serialize(page))
        {
            return false;
        }

        // The survey is locked, so its design row can't have been deleted meanwhile.
        current.ThankYouJson = json;
        await designRepository.UpdateAsync(current, cancellationToken).ConfigureAwait(false);
        return true;
    }
}
