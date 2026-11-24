namespace GSS.Api.Authorization;

/// <summary>Resolves the departments the caller may manage: own plus ASM grants.</summary>
public interface IDepartmentAccessScopeProvider
{
    /// <summary>
    /// The caller's department scope, or null when the x-app-* headers do not match the caller's MIS position.
    /// ASM is called only when the headers are valid. Resolved at most once per request (kept in
    /// <see cref="HttpContext.Items"/>); an ASM outage throws and is answered by the exception handler.
    /// </summary>
    Task<DepartmentAccessScope?> GetScopeAsync(HttpContext httpContext, CancellationToken cancellationToken);
}
