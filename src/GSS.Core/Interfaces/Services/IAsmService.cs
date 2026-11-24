using GSS.Core.Models;

namespace GSS.Core.Interfaces.Services;

/// <summary>
/// ASM HTTP client: a user's application security.
/// </summary>
public interface IAsmService
{
    /// <summary>Gets the user's roles, positions and per-module access.</summary>
    /// <remarks>ASM identifies the user by the bearer token.</remarks>
    Task<IReadOnlyList<AsmResponseModel>> GetApplicationSecurityAsync(
        string token,
        CancellationToken cancellationToken = default);

    /// <summary>Gets the departments ASM shares with the user in this application, per role and position.</summary>
    /// <remarks>ASM identifies the user by the bearer token. An empty list means no grants, so a failure always throws.</remarks>
    Task<IReadOnlyList<DepartmentAccessModel>> GetDepartmentAccessAsync(
        string token,
        CancellationToken cancellationToken = default);
}
