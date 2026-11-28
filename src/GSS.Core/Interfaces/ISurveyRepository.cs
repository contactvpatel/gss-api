using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="Survey"/> data access, with the lookups a survey write needs. <c>UpdateAsync</c> and
/// <c>UpdateRangeAsync</c> write the basic information only, never <c>IsActive</c> or the language columns.
/// </summary>
public interface ISurveyRepository : IRepository<Survey>
{
    /// <summary>
    /// Writes <c>EnableMultiLanguage</c>, <c>PrimaryLanguageId</c> and <c>LanguageMetadata</c> only; false if the survey
    /// is no longer active.
    /// </summary>
    Task<bool> UpdateLanguagesAsync(Survey survey, CancellationToken cancellationToken = default);

    /// <summary>Writes <c>IsActive</c> only; false if the survey is no longer active (deleted).</summary>
    Task<bool> UpdateActiveAsync(Survey survey, CancellationToken cancellationToken = default);

    /// <summary>The survey's active schedules, primary owners and coverage rows.</summary>
    Task<SurveyStepCounts> GetStepCountsAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Active surveys of the departments with their joined names, by name then ID.</summary>
    Task<IReadOnlyList<Survey>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The active survey with its joined names, or null.</summary>
    Task<Survey?> GetDetailAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>True if the survey (deleted or not) belongs to one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int surveyId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>
    /// Takes an update lock on the active survey's row, held until the current transaction ends, so writers of one
    /// survey run one after the other. False when there is no active survey with the ID.
    /// </summary>
    Task<bool> LockAsync(int surveyId, CancellationToken cancellationToken = default);

    /// <summary>Active codes of the survey lookup groups, by group name, display order and ID.</summary>
    Task<IReadOnlyList<SurveyCode>> GetCodesAsync(CancellationToken cancellationToken = default);

    /// <summary>The owning departments of the given sub-types that are active under an active survey type.</summary>
    Task<IReadOnlyList<SurveySubTypeOwner>> FindActiveSubTypeOwnersAsync(IReadOnlyList<int> surveySubTypeIds, CancellationToken cancellationToken = default);

    /// <summary>The given survey IDs with at least one question.</summary>
    Task<IReadOnlyList<int>> FindIdsWithActiveQuestionsAsync(IReadOnlyList<int> surveyIds, CancellationToken cancellationToken = default);

    /// <summary>Whether each given live survey is assigned and has collected answers; surveys with neither are left out.</summary>
    Task<IReadOnlyList<SurveyActivity>> GetActivityAsync(IReadOnlyList<int> surveyIds, CancellationToken cancellationToken = default);

    /// <summary>The given survey IDs with at least one coverage row.</summary>
    Task<IReadOnlyList<int>> FindIdsWithCoverageAsync(IReadOnlyList<int> surveyIds, CancellationToken cancellationToken = default);
}
