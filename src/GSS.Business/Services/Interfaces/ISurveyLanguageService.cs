using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A survey's language settings and translations. A missing survey is <c>NotFound</c>.
/// </summary>
public interface ISurveyLanguageService
{
    /// <summary>The settings and translations.</summary>
    Task<Result<SurveyLanguagesDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the settings and translations.</summary>
    Task<Result<int>> UpdateAsync(int surveyId, UpdateSurveyLanguagesDto dto, CancellationToken cancellationToken = default);
}
