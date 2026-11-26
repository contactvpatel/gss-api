using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using Microsoft.Extensions.Logging;

namespace GSS.Business.Services;

/// <summary>
/// A survey's language settings. A save runs in a transaction that first locks the survey, because the stored JSON is
/// read, changed and written back. Switching multi-language off clears the primary language and the translations.
/// </summary>
public class SurveyLanguageService(
    ISurveyRepository surveyRepository,
    IUnitOfWork unitOfWork,
    ILogger<SurveyLanguageService> logger)
    : ISurveyLanguageService
{
    private const string LanguageGroup = "PrimaryLanguageId";
    private const string NoTranslations = "{}";

    /// <inheritdoc />
    public async Task<Result<SurveyLanguagesDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return survey is null
            ? Result<SurveyLanguagesDto>.NotFound()
            : Result<SurveyLanguagesDto>.Success(new SurveyLanguagesDto
            {
                EnableMultiLanguage = survey.EnableMultiLanguage,
                PrimaryLanguageId = survey.PrimaryLanguageId,
                Translations = SurveyTranslations.Parse(survey.LanguageMetadata)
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
                if (enabled == survey.EnableMultiLanguage && language == survey.PrimaryLanguageId
                    && metadata == (survey.LanguageMetadata ?? NoTranslations))
                {
                    return Result<int>.Success(surveyId);
                }

                survey.EnableMultiLanguage = enabled;
                survey.PrimaryLanguageId = language;
                survey.LanguageMetadata = metadata;
                if (!await surveyRepository.UpdateLanguagesAsync(survey, ct).ConfigureAwait(false))
                {
                    return Result<int>.NotFound();
                }

                logger.LogInformation("Survey {SurveyId} languages changed", surveyId);
                return Result<int>.Success(surveyId);
            },
            logger,
            cancellationToken).ConfigureAwait(false);
    }
}
