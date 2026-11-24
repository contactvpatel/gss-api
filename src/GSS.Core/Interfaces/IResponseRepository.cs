using GSS.Core.Entities;
using GSS.Core.Interfaces.Base;

namespace GSS.Core.Interfaces;

/// <summary>
/// <see cref="Response"/> data access.
/// </summary>
public interface IResponseRepository : IRepository<Response>
{
    /// <summary>The active response of the department with the text, or null.</summary>
    Task<Response?> FindByNameAsync(string name, int departmentId, CancellationToken cancellationToken = default);

    /// <summary>Active responses owned by the departments, by ID.</summary>
    Task<IReadOnlyList<Response>> GetByDepartmentsAsync(IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);

    /// <summary>True if another active response of the department has the text (<paramref name="excludeId"/>: the one being edited, 0 for a new one).</summary>
    Task<bool> NameExistsAsync(string name, int departmentId, int excludeId, CancellationToken cancellationToken = default);

    /// <summary>The given response IDs linked to at least one active question.</summary>
    Task<IReadOnlyList<int>> FindIdsWithActiveQuestionsAsync(IReadOnlyList<int> responseIds, CancellationToken cancellationToken = default);

    /// <summary>True if the active response belongs to one of the departments.</summary>
    Task<bool> IsInDepartmentsAsync(int responseId, IReadOnlyList<int> departmentIds, CancellationToken cancellationToken = default);
}
