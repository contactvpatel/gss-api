using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A Karyakar Report survey's owners. A missing survey is <c>NotFound</c>.
/// </summary>
public interface ISurveyOwnerService
{
    /// <summary>The primary and secondary owners.</summary>
    Task<Result<SurveyOwnersDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the owners.</summary>
    Task<Result<int>> SaveAsync(int surveyId, SaveSurveyOwnersDto dto, CancellationToken cancellationToken = default);
}
