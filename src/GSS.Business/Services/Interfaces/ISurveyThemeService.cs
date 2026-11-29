using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// The themes surveys can be designed from, and the departments' own themes.
/// </summary>
public interface ISurveyThemeService
{
    /// <summary>The GSS default theme, the other GSS themes, then the themes of the departments.</summary>
    Task<IReadOnlyList<SurveyThemeDto>> GetAvailableAsync(
        IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>A GSS theme or one of the departments' themes; not found otherwise.</summary>
    Task<Result<SurveyThemeDto>> GetAsync(
        int surveyThemeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Adds a theme to its department (the caller has checked the department is in scope).</summary>
    Task<Result<SurveyThemeDto>> CreateAsync(SaveSurveyThemeDto dto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces a department theme, raising its version. Surveys using it change at once; their own settings are kept.
    /// A theme outside the departments is not found; a GSS theme can't be changed.
    /// </summary>
    Task<Result<int>> UpdateAsync(
        int surveyThemeId, SaveSurveyThemeDto dto, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Deletes a department theme no survey uses. A theme outside the departments is not found.</summary>
    Task<Result<int>> DeleteAsync(
        int surveyThemeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
