using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveySubType"/> data access. Department ownership is the owning survey type's department.
/// </summary>
public interface ISurveySubTypeRepository : IRepository<SurveySubType>
{
    /// <summary>Active sub-types of survey types owned by the departments (optionally one survey type), by ID.</summary>
    Task<IReadOnlyList<SurveySubType>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, int? surveyTypeId = null, CancellationToken cancellationToken = default);

    /// <summary>True if another active sub-type of the survey type has the name (<paramref name="excludeId"/>: the one being edited, 0 for a new one).</summary>
    Task<bool> NameExistsAsync(string name, int surveyTypeId, int excludeId, CancellationToken cancellationToken = default);

    /// <summary>The given survey type IDs that exist and are active.</summary>
    Task<IReadOnlyList<int>> FindActiveSurveyTypeIdsAsync(IReadOnlyList<int> surveyTypeIds, CancellationToken cancellationToken = default);

    /// <summary>The given sub-type IDs with at least one active survey.</summary>
    Task<IReadOnlyList<int>> FindIdsWithActiveSurveysAsync(IReadOnlyList<int> surveySubTypeIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active survey type belongs to one of the departments.</summary>
    Task<bool> IsSurveyTypeInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if the sub-type (deleted or not) belongs to a survey type of one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int surveySubTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The live surveys of the given sub-types, by survey name then ID.</summary>
    Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(IReadOnlyList<int> surveySubTypeIds, CancellationToken cancellationToken = default);
}
