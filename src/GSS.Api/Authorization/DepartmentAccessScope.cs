namespace GSS.Api.Authorization;

/// <summary>
/// The departments a caller may manage: the ones of the selected position plus the ones ASM grants to it.
/// </summary>
/// <param name="OwnDepartmentIds">Departments from <c>x-app-department-id</c>, confirmed against the caller's MIS position.</param>
/// <param name="GrantedDepartmentIds">Departments ASM shares with the caller's role and position, in the caller's division, not already own.</param>
public sealed record DepartmentAccessScope(IReadOnlyList<int> OwnDepartmentIds, IReadOnlyList<int> GrantedDepartmentIds)
{
    /// <summary>Own and granted departments: what every list, read and write is scoped to.</summary>
    public IReadOnlyList<int> ManageableDepartmentIds { get; } = [.. OwnDepartmentIds, .. GrantedDepartmentIds];

    /// <summary>True if the department is granted (not one of the caller's own).</summary>
    public bool IsGranted(int departmentId)
    {
        return GrantedDepartmentIds.Contains(departmentId);
    }
}
