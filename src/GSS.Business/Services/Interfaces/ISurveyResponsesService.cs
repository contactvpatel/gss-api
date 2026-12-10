using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>A survey's individual responses, one page of respondents or one response at a time.</summary>
public interface ISurveyResponsesService
{
    /// <summary>A page (from 1) of the survey's respondents in arrival order; NotFound when the survey is missing.</summary>
    Task<Result<SurveyResponsePageDto>> GetPageAsync(int surveyId, int page, int pageSize, CancellationToken cancellationToken = default);

    /// <summary>One response of the survey; NotFound when the survey or the response is missing.</summary>
    Task<Result<SurveyResponseDetailDto>> GetAsync(int surveyId, int surveyResponseId, CancellationToken cancellationToken = default);
}
