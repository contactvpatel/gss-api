using GSS.Business.DTOs;
using GSS.Business.Models;

namespace GSS.Business.Services.Interfaces;

/// <summary>
/// Surveys and their basic information.
/// </summary>
public interface ISurveyService : IEntityService<SurveyDto, CreateSurveyDto, UpdateSurveyDto>
{
    /// <summary>
    /// Updates the basic information with the survey locked, so that the checks still hold when the change is written.
    /// </summary>
    Task<Result<SurveyDto>> UpdateBasicInfoAsync(int surveyId, UpdateSurveyDto updateDto, CancellationToken cancellationToken = default);

    /// <summary>
    /// Soft-deletes the survey with its row locked, so that the checks still hold when it is deleted.
    /// </summary>
    Task<Result<int>> DeleteUnderLockAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Gets whether the survey is assigned and has answers; NotFound when it does not exist.</summary>
    Task<Result<SurveyActivityDto>> GetActivityAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Gets the surveys of the departments, by name.</summary>
    Task<IReadOnlyList<SurveyDto>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Gets one survey with its survey type and names; NotFound when it does not exist.</summary>
    Task<Result<SurveyDto>> GetDetailAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>True if the survey (deleted or not) belongs to one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int surveyId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>Gets the values of the survey pickers.</summary>
    Task<SurveyLookupsDto> GetLookupsAsync(CancellationToken cancellationToken = default);
}
