using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="SurveyType"/> data access.
/// </summary>
public interface ISurveyTypeRepository : IRepository<SurveyType>
{
    /// <summary>Active survey types owned by the departments, by ID.</summary>
    Task<IReadOnlyList<SurveyType>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if another active survey type of the department has the name (<paramref name="excludeId"/>: the one being edited, 0 for a new one).</summary>
    Task<bool> NameExistsAsync(string name, int departmentId, int excludeId, CancellationToken cancellationToken = default);

    /// <summary>The given survey type IDs with at least one active sub-type.</summary>
    Task<IReadOnlyList<int>> FindIdsWithActiveSubTypesAsync(IReadOnlyList<int> surveyTypeIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active survey type belongs to one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int surveyTypeId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The live surveys under a sub-type of the given survey types, by survey name then ID.</summary>
    Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(IReadOnlyList<int> surveyTypeIds, CancellationToken cancellationToken = default);
}
