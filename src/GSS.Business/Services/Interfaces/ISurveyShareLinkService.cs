using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Managers' side of share links: making, listing, changing and removing a survey's links.
/// </summary>
public interface ISurveyShareLinkService
{
    /// <summary>
    /// Makes a link to the published survey. NotFound when there is no such survey; Failure for dates out of order;
    /// Conflict when the survey is not published or has a question type the mode can't serve.
    /// </summary>
    Task<Result<SurveyShareLinkDto>> CreateAsync(int surveyId, CreateSurveyShareLinkDto dto, CancellationToken cancellationToken = default);

    /// <summary>The survey's links, oldest first, each with its address and response count; NotFound when there is no such survey.</summary>
    Task<Result<IReadOnlyList<SurveyShareLinkDto>>> ListAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Changes the label, dates, limit or active flag; NotFound when the survey has no such link; Failure for dates out of order.</summary>
    Task<Result<SurveyShareLinkDto>> UpdateAsync(int surveyId, int linkId, UpdateSurveyShareLinkDto dto, CancellationToken cancellationToken = default);

    /// <summary>Soft-deletes the link (its responses stay); NotFound when the survey has no such link. Returns the link ID.</summary>
    Task<Result<int>> DeleteAsync(int surveyId, int linkId, CancellationToken cancellationToken = default);
}
