using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveySchedule"/> data access.
/// </summary>
public interface ISurveyScheduleRepository : IRepository<SurveySchedule>
{
    /// <summary>Active schedules of the survey, by ID.</summary>
    Task<IReadOnlyList<SurveySchedule>> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);
}
