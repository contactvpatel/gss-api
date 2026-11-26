using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyTemplate"/> data access, with the question reads a survey's question list needs.
/// </summary>
public interface ISurveyTemplateRepository : IRepository<SurveyTemplate>
{
    /// <summary>Active questions of the survey, by question order then ID.</summary>
    Task<IReadOnlyList<SurveyTemplate>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>True if the row (deleted or not) belongs to the survey.</summary>
    Task<bool> BelongsToSurveyAsync(int surveyTemplateId, int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Active questions of the department that are not on the survey, by text then ID.</summary>
    Task<IReadOnlyList<SurveyQuestionInfo>> GetAvailableQuestionsAsync(int surveyId, int departmentId, CancellationToken cancellationToken = default);

    /// <summary>The given questions, deleted ones included, in any order.</summary>
    Task<IReadOnlyList<SurveyQuestionInfo>> GetQuestionInfosAsync(IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default);

    /// <summary>Answer options of the questions, by question then display order.</summary>
    Task<IReadOnlyList<QuestionOption>> GetQuestionOptionsAsync(IReadOnlyList<int> questionIds, CancellationToken cancellationToken = default);

    /// <summary>Names of the survey's field rules with a condition or action on the question.</summary>
    Task<IReadOnlyList<string>> FindRuleNamesUsingQuestionAsync(int surveyId, int questionId, CancellationToken cancellationToken = default);
}
