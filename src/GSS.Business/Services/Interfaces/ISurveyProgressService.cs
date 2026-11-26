using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A survey's wizard progress and publishing. A missing survey is <c>NotFound</c>.
/// </summary>
public interface ISurveyProgressService
{
    /// <summary>Each step's state and whether the survey can be published.</summary>
    Task<Result<SurveyProgressDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Activates the survey, or <c>Conflict</c> naming what blocks it. A published survey stays as it is.</summary>
    Task<Result<int>> PublishAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Deactivates the survey.</summary>
    Task<Result<int>> UnpublishAsync(int surveyId, CancellationToken cancellationToken = default);
}
