using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;

namespace GSS.Business.Services;

/// <summary>
/// A survey's questions. Reads use a fixed number of queries, whatever the number of questions.
/// </summary>
public class SurveyQuestionService(
    ISurveyRepository surveyRepository,
    ISurveyTemplateRepository surveyTemplateRepository,
    ISurveyTemplateRegularExpressionRepository validationRepository,
    IRegularExpressionRepository regularExpressionRepository)
    : ISurveyQuestionService
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<AvailableQuestionDto>>> GetAvailableAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<IReadOnlyList<AvailableQuestionDto>>.NotFound();
        }

        var questions = await surveyTemplateRepository
            .GetAvailableQuestionsAsync(surveyId, survey.DepartmentId, cancellationToken)
            .ConfigureAwait(false);
        var options = await GetOptionsAsync([.. questions.Select(q => q.QuestionId)], cancellationToken).ConfigureAwait(false);

        return Result<IReadOnlyList<AvailableQuestionDto>>.Success([.. questions.Select(q => new AvailableQuestionDto
        {
            QuestionId = q.QuestionId,
            Name = q.Name,
            QuestionTypeId = q.QuestionTypeId,
            QuestionTypeName = q.QuestionTypeName,
            Responses = [.. options[q.QuestionId]]
        })]);
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<SurveyQuestionDto>>> GetAsync(int surveyId, CancellationToken cancellationToken = default)
    {
        var survey = await surveyRepository.GetByIdAsync(surveyId, cancellationToken).ConfigureAwait(false);
        if (survey is null)
        {
            return Result<IReadOnlyList<SurveyQuestionDto>>.NotFound();
        }

        var templates = await surveyTemplateRepository.GetBySurveyAsync(surveyId, cancellationToken).ConfigureAwait(false);
        return Result<IReadOnlyList<SurveyQuestionDto>>.Success(await BuildAsync(templates, cancellationToken).ConfigureAwait(false));
    }

    /// <summary>The survey questions as DTOs, in layout order with their row numbers.</summary>
    private async Task<IReadOnlyList<SurveyQuestionDto>> BuildAsync(
        IReadOnlyList<SurveyTemplate> templates, CancellationToken cancellationToken)
    {
        if (templates.Count == 0)
        {
            return [];
        }

        int[] questionIds = [.. templates.Select(t => t.QuestionId).Distinct()];
        var questions = (await surveyTemplateRepository.GetQuestionInfosAsync(questionIds, cancellationToken).ConfigureAwait(false))
            .ToDictionary(q => q.QuestionId);
        var options = await GetOptionsAsync(questionIds, cancellationToken).ConfigureAwait(false);
        var validations = await validationRepository
            .GetByTemplatesAsync([.. templates.Select(t => t.Id)], cancellationToken)
            .ConfigureAwait(false);
        var expressionNames = (await regularExpressionRepository
                .FindByIdsAsync([.. validations.Select(v => v.RegularExpressionId).Distinct()], cancellationToken)
                .ConfigureAwait(false))
            .ToDictionary(e => e.Id, e => e.Name);
        var validationsByTemplate = validations.ToLookup(v => v.SurveyTemplateId);

        return [.. SurveyLayout.ToRows(templates).SelectMany((row, index) => row.Select(t =>
        {
            questions.TryGetValue(t.QuestionId, out SurveyQuestionInfo? question);
            return new SurveyQuestionDto
            {
                SurveyTemplateId = t.Id,
                QuestionId = t.QuestionId,
                Name = question?.Name ?? string.Empty,
                QuestionTypeId = question?.QuestionTypeId ?? 0,
                QuestionTypeName = question?.QuestionTypeName ?? string.Empty,
                IsMandatory = t.IsMandatory,
                SectionId = t.SectionId,
                Remarks = t.Remarks,
                Row = index + 1,
                Responses = [.. options[t.QuestionId]],
                Validations = [.. validationsByTemplate[t.Id].Select(v => new SurveyQuestionValidationDto
                {
                    SurveyTemplateRegularExpressionId = v.Id,
                    RegularExpressionId = v.RegularExpressionId,
                    Name = expressionNames.GetValueOrDefault(v.RegularExpressionId, string.Empty),
                    ValidationMessage = v.ValidationMessage
                })]
            };
        }))];
    }

    private async Task<ILookup<int, SurveyResponseOptionDto>> GetOptionsAsync(
        IReadOnlyList<int> questionIds, CancellationToken cancellationToken)
    {
        var options = await surveyTemplateRepository.GetQuestionOptionsAsync(questionIds, cancellationToken).ConfigureAwait(false);
        return options.ToLookup(
            o => o.QuestionId,
            o => new SurveyResponseOptionDto { ResponseId = o.ResponseId, Name = o.Name, DisplayOrder = o.DisplayOrder });
    }
}
