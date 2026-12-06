using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces;

namespace GSS.Business.Services;

/// <summary>
/// Puts together what the renderer needs from the survey's own reads, so an embedded survey makes one request. The
/// reads run one after another, outside a transaction: each is consistent on its own, and a survey edited between them
/// is drawn as it is next time.
/// </summary>
public class SurveyRenderService(
    ISurveyService surveyService,
    ISurveyQuestionService questionService,
    ISurveyFieldRuleService fieldRuleService,
    ISurveyDesignService designService,
    ISurveyLanguageService languageService,
    ISectionRepository sectionRepository) : ISurveyRenderService
{
    private static readonly IReadOnlyDictionary<string, SurveyTranslationDto> NoTranslations =
        new Dictionary<string, SurveyTranslationDto>();

    /// <inheritdoc />
    public async Task<Result<SurveyRenderDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!survey.IsSuccess)
        {
            return Result<SurveyRenderDto>.NotFound();
        }

        var questions = await questionService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var rules = await fieldRuleService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var design = await designService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        var languages = await languageService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!questions.IsSuccess || !rules.IsSuccess || !design.IsSuccess || !languages.IsSuccess)
        {
            // Deleted between the reads.
            return Result<SurveyRenderDto>.NotFound();
        }

        int[] sectionIds = [.. questions.Value.Select(q => q.SectionId).OfType<int>().Distinct().Order()];
        var sections = sectionIds.Length == 0
            ? []
            : await sectionRepository.FindByIdsAsync(sectionIds, cancellationToken).ConfigureAwait(false);
        var lookups = await surveyService.GetLookupsAsync(cancellationToken).ConfigureAwait(false);

        return Result<SurveyRenderDto>.Success(new SurveyRenderDto
        {
            SurveyId = survey.Value.SurveyId,
            Name = survey.Value.Name,
            Description = survey.Value.Description,
            ShowSectionsAsSteps = survey.Value.ShowSectionsAsSteps,
            ShowQuestionsSideBySide = survey.Value.ShowQuestionsSideBySide,
            Questions = questions.Value,
            Sections = [.. sections
                .OrderBy(s => s.SectionId)
                .Select(s => new SurveyRenderSectionDto
                {
                    SectionId = s.SectionId,
                    Name = s.Name,
                    Description = s.Description,
                    Translations = SectionTranslations.Parse(s.LanguageMetadata)
                })],
            FieldRules = [.. rules.Value.Where(r => r.IsActive)],
            RuleLookups = new SurveyRuleLookupsDto
            {
                Actions = lookups.Actions,
                LogicalOperators = lookups.LogicalOperators,
                ComparisonOperators = lookups.ComparisonOperators
            },
            Design = design.Value,
            Languages = new SurveyRenderLanguagesDto
            {
                EnableMultiLanguage = languages.Value.EnableMultiLanguage,
                PrimaryLanguage = languages.Value.EnableMultiLanguage ? languages.Value.PrimaryLanguage : SurveyLanguageCodes.English,
                Translations = languages.Value.EnableMultiLanguage ? languages.Value.Translations : NoTranslations
            }
        });
    }
}
