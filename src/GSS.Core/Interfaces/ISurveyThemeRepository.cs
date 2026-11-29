using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyTheme"/> data access.
/// </summary>
public interface ISurveyThemeRepository : IRepository<SurveyTheme>
{
    /// <summary>Active GSS themes and the active themes of the departments, ordered GSS first, then by name and ID.</summary>
    Task<IReadOnlyList<SurveyTheme>> GetAvailableAsync(
        IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
