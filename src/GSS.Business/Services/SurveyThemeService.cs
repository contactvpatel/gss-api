using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services.Interfaces;
using GSS.Core.Interfaces;

namespace GSS.Business.Services;

/// <summary>
/// The themes surveys can be designed from: the built-in GSS default, the GSS themes and the departments' own.
/// </summary>
public class SurveyThemeService(ISurveyThemeRepository themeRepository) : ISurveyThemeService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<SurveyThemeDto>> GetAvailableAsync(
        IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(departmentIds);
        var themes = await themeRepository.GetAvailableAsync(departmentIds, cancellationToken).ConfigureAwait(false);
        return [SurveyThemes.Default, .. themes.Select(SurveyThemes.ToDto)];
    }
}
