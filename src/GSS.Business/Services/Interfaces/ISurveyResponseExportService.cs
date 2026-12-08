using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Exports a survey's responses as one Excel or CSV file: at once for a survey of up to
/// <see cref="DownloadNowLimit"/> responses, or as a background export of the caller's for up to
/// <see cref="BackgroundLimit"/>.
/// </summary>
public interface ISurveyResponseExportService
{
    /// <summary>The most responses a direct download holds.</summary>
    const int DownloadNowLimit = 5_000;

    /// <summary>The most responses a background export holds.</summary>
    const int BackgroundLimit = 100_000;

    /// <summary>The file, built now; NotFound for a missing survey, Conflict above <see cref="DownloadNowLimit"/>.</summary>
    Task<Result<SurveyExportFileDto>> ExportNowAsync(int surveyId, string format, CancellationToken cancellationToken = default);

    /// <summary>The caller's exports of the survey; NotFound for a missing survey.</summary>
    Task<Result<SurveyExportsDto>> ListAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Queues a background export of the caller's, or returns their queued or running one of the same format;
    /// NotFound for a missing survey, Conflict above <see cref="BackgroundLimit"/>.
    /// </summary>
    Task<Result<SurveyExportDto>> QueueAsync(int surveyId, string format, CancellationToken cancellationToken = default);

    /// <summary>The file of the caller's ready export of the survey; NotFound otherwise.</summary>
    Task<Result<SurveyExportFileDto>> GetFileAsync(int surveyId, int exportId, CancellationToken cancellationToken = default);

    /// <summary>Builds one due background export, if any; returns how many were taken (0 or 1).</summary>
    Task<int> RunDueAsync(CancellationToken cancellationToken = default);

    /// <summary>Deletes expired exports; returns how many.</summary>
    Task<int> DeleteExpiredAsync(CancellationToken cancellationToken = default);
}
