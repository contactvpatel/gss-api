using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="Section"/> data access.
/// </summary>
public interface ISectionRepository : IRepository<Section>
{
    /// <summary>Active sections owned by the departments, by ID.</summary>
    Task<IReadOnlyList<Section>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if another active section of the department has the name (<paramref name="excludeId"/>: the one being edited, 0 for a new one).</summary>
    Task<bool> NameExistsAsync(string name, int departmentId, int excludeId, CancellationToken cancellationToken = default);

    /// <summary>
    /// The given section IDs with at least one active survey template of a non-deleted survey. A deleted survey leaves
    /// its rows active, so they are not counted.
    /// </summary>
    Task<IReadOnlyList<int>> FindIdsWithActiveSurveyTemplatesAsync(IReadOnlyList<int> sectionIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active section belongs to one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int sectionId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>The live surveys with a question in one of the given sections, by survey name then ID.</summary>
    Task<IReadOnlyList<SurveyUsage>> GetSurveyUsagesAsync(IReadOnlyList<int> sectionIds, CancellationToken cancellationToken = default);
}
