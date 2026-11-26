using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Copies a survey.
/// </summary>
public interface ISurveyCloneService
{
    /// <summary>Copies the survey and its setup into a new inactive survey; assignments and responses are left behind.</summary>
    Task<Result<SurveyDto>> CloneAsync(int surveyId, CloneSurveyDto dto, CancellationToken cancellationToken = default);
}
