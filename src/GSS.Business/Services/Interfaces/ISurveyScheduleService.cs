using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A Karyakar Report survey's schedule. A missing survey is <c>NotFound</c>.
/// </summary>
public interface ISurveyScheduleService
{
    /// <summary>The schedule, if any, and the geo levels it can use.</summary>
    Task<Result<SurveyScheduleStepDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Creates or replaces the schedule.</summary>
    Task<Result<int>> SaveAsync(int surveyId, SaveSurveyScheduleDto dto, CancellationToken cancellationToken = default);
}
