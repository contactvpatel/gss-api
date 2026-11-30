using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// How a survey looks: its theme, the settings it changes and its thank-you page. A missing survey is <c>NotFound</c>.
/// </summary>
public interface ISurveyDesignService
{
    /// <summary>The survey's design; the GSS default design when it was never saved.</summary>
    Task<Result<SurveyDesignDto>> GetAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Creates or replaces the survey's design, adding a version to its history when it changed.</summary>
    Task<Result<int>> SaveAsync(int surveyId, SaveSurveyDesignDto dto, CancellationToken cancellationToken = default);

    /// <summary>The survey's design history, newest first, at most <see cref="Helpers.SurveyDesignVersions.ListLimit"/>.</summary>
    Task<Result<IReadOnlyList<SurveyDesignVersionSummaryDto>>> ListVersionsAsync(
        int surveyId, CancellationToken cancellationToken = default);

    /// <summary>One version of the survey's design; <c>NotFound</c> when the survey has no such version.</summary>
    Task<Result<SurveyDesignVersionDto>> GetVersionAsync(
        int surveyId, int surveyDesignVersionId, CancellationToken cancellationToken = default);
}
