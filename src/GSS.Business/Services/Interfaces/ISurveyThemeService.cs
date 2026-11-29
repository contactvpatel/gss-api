using GSS.Business.DTOs;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// The themes surveys can be designed from.
/// </summary>
public interface ISurveyThemeService
{
    /// <summary>The GSS default theme, the other GSS themes, then the themes of the departments.</summary>
    Task<IReadOnlyList<SurveyThemeDto>> GetAvailableAsync(
        IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
