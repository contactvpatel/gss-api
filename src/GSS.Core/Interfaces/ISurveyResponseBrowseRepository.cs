using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// Reads a survey's active responses (<c>dbo.SurveyResponse</c>, the legacy table) one page or one response at a time,
/// in arrival order (<c>SurveyResponseId</c>). Read only.
/// </summary>
public interface ISurveyResponseBrowseRepository
{
    /// <summary>A page (from 1) of the survey's active responses, and how many there are.</summary>
    Task<SurveyResponsePageRows> GetPageAsync(int surveyId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>An active response of the survey with its place and neighbours; null when it is not one.</summary>
    Task<SurveyResponsePlace?> GetPlaceAsync(int surveyId, int surveyResponseId, CancellationToken cancellationToken = default);

    /// <summary>The names <c>dbo.MisEntity</c> holds for the entities; unknown ones are left out.</summary>
    Task<IReadOnlyDictionary<int, string>> GetEntityNamesAsync(IReadOnlyList<int> entityIds, CancellationToken cancellationToken = default);
}
