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
}
