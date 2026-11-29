using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyDesign"/> data access.
/// </summary>
public interface ISurveyDesignRepository : IRepository<SurveyDesign>
{
    /// <summary>The survey's active design; null when it has none.</summary>
    Task<SurveyDesign?> GetBySurveyAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>How many active surveys use each theme, by theme ID; a theme no survey uses is left out.</summary>
    Task<IReadOnlyDictionary<int, int>> CountSurveysByThemeAsync(
        IReadOnlyList<int> surveyThemeIds, CancellationToken cancellationToken = default);
}
