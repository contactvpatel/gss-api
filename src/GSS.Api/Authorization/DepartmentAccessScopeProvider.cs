using GSS.Business.Services.Interfaces;
using GSS.Util.Security;

namespace GSS.Api.Authorization;

/// <inheritdoc />
public sealed class DepartmentAccessScopeProvider(ICallerValidator callerValidator, IAsmService asmService) : IDepartmentAccessScopeProvider
{
    private const string ItemsKey = "GSS.DepartmentAccessScope";

    /// <inheritdoc />
    public async Task<DepartmentAccessScope?> GetScopeAsync(HttpContext httpContext, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        var validation = await callerValidator.ValidateAsync(httpContext, cancellationToken).ConfigureAwait(false);
        if (!validation.Succeeded)
        {
            return null;
        }

        var caller = validation.Caller!;
        if (httpContext.Items[ItemsKey] is CachedScope cached && string.Equals(cached.UserId, caller.UserId, StringComparison.Ordinal))
        {
            return cached.Scope;
        }

        string? token = httpContext.Items[HttpContextItemKeys.UserToken] as string;
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        // Cached per token by AsmService. ASM returns only the caller's own positions; the entry for the selected
        // position and role is the one that applies, and a grant never crosses the selected division.
        var access = await asmService.GetDepartmentAccessAsync(token, JwtTokenHelper.GetTokenExpiration(httpContext.User), cancellationToken).ConfigureAwait(false);
        var entry = access.FirstOrDefault(a => a.PositionId == caller.PositionId && a.RoleId == caller.RoleId);
        HashSet<int> own = [.. caller.DepartmentIds];
        List<int> granted = entry == null
            ? []
            : [.. entry.DepartmentAccess.Where(d => d.DivisionId == caller.DivisionId).Select(d => d.DepartmentId).Where(id => !own.Contains(id)).Distinct()];

        var scope = new DepartmentAccessScope(caller.DepartmentIds, granted);
        httpContext.Items[ItemsKey] = new CachedScope(caller.UserId, scope);
        return scope;
    }

    private sealed record CachedScope(string UserId, DepartmentAccessScope Scope);
}
