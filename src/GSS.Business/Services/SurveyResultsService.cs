using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces;

namespace GSS.Business.Services;

/// <summary>
/// Adds up a survey's answers for its current questions. The reads run one after another, outside a transaction: a
/// survey edited or answered between them is summarised as it is on the next request.
/// </summary>
public class SurveyResultsService(
    ISurveyService surveyService,
    ISurveyQuestionService questionService,
    ISectionRepository sectionRepository,
    ISurveyResultsRepository resultsRepository) : ISurveyResultsService
{
    /// <inheritdoc />
    public async Task<Result<SurveyResultsSummaryDto>> GetSummaryAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyService.GetDetailAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!survey.IsSuccess)
        {
            return Result<SurveyResultsSummaryDto>.NotFound();
        }

        var questions = await questionService.GetAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (!questions.IsSuccess)
        {
            // Deleted between the reads.
            return Result<SurveyResultsSummaryDto>.NotFound();
        }

        int[] sectionIds = [.. questions.Value.Select(q => q.SectionId).OfType<int>().Distinct().Order()];
        var sections = sectionIds.Length == 0
            ? []
            : await sectionRepository.FindByIdsAsync(sectionIds, cancellationToken).ConfigureAwait(false);

        var aggregate = await resultsRepository.GetAsync(SurveyResultKinds.Query(surveyId, questions.Value), cancellationToken)
            .ConfigureAwait(false);
        return Result<SurveyResultsSummaryDto>.Success(SurveyResultsMapper.Map(
            surveyId, questions.Value, sections.ToDictionary(s => s.SectionId, s => s.Name), aggregate));
    }
}
