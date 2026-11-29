using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// A survey as the renderer draws it, wherever it is shown: the Preview page, an iframe or a host page's element.
/// </summary>
public interface ISurveyRenderService
{
    /// <summary>Everything the survey needs to be drawn; not found when the survey does not exist.</summary>
    Task<Result<SurveyRenderDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);
}
