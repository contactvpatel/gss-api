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
}
