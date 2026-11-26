using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// The questions of a survey: the question bank to pick from, and the questions already placed on it.
/// </summary>
public interface ISurveyQuestionService
{
    /// <summary>Gets the questions that can be added to the survey; NotFound when there is no such survey.</summary>
    Task<Result<IReadOnlyList<AvailableQuestionDto>>> GetAvailableAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Gets the survey's questions in layout order; NotFound when there is no such survey.</summary>
    Task<Result<IReadOnlyList<SurveyQuestionDto>>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Adds questions of the survey's department, optional and one per row, after the section's last question (at the
    /// end when it has none); returns the added ones. Conflict when one is already on the survey.
    /// </summary>
    Task<Result<IReadOnlyList<SurveyQuestionDto>>> AddAsync(int surveyId, AddSurveyQuestionsDto dto, CancellationToken cancellationToken = default);

    /// <summary>Replaces a survey question's settings and validations (value: the survey question ID).</summary>
    Task<Result<int>> UpdateAsync(int surveyId, int surveyTemplateId, UpdateSurveyQuestionDto dto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Removes a question and its validations; success also when already removed, Conflict when a field rule uses it.
    /// </summary>
    Task<Result<int>> DeleteAsync(int surveyId, int surveyTemplateId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Saves the order, sections and rows of every question (value: the survey ID). Conflict when the layout does not
    /// name exactly the survey's current questions.
    /// </summary>
    Task<Result<int>> SaveLayoutAsync(int surveyId, SurveyLayoutDto layout, CancellationToken cancellationToken = default);
}
