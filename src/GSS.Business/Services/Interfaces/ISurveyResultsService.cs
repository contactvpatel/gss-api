using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A survey's response summary: its answers added up per question. Read only.
/// </summary>
public interface ISurveyResultsService
{
    /// <summary>Gets the survey's response summary; NotFound when the survey does not exist.</summary>
    Task<Result<SurveyResultsSummaryDto>> GetSummaryAsync(int surveyId, CancellationToken cancellationToken = default);
}
