namespace GSS.Business.DTOs;

/// <summary>
/// The departments ASM shares with the user for one combination of role and position.
/// </summary>
public sealed record DepartmentAccessDto
{
    /// <summary>Identifier of the role the grants apply to.</summary>
    public int RoleId { get; init; }

    /// <summary>Identifier of the position the grants apply to.</summary>
    public int PositionId { get; init; }

    /// <summary>Departments granted to that role and position.</summary>
    public IReadOnlyList<GrantedDepartmentDto> DepartmentAccess { get; init; } = new List<GrantedDepartmentDto>();
}

/// <summary>
/// One department granted to the user.
/// </summary>
public sealed record GrantedDepartmentDto
{
    /// <summary>Division of the granted department.</summary>
    public int DivisionId { get; init; }

    /// <summary>The granted department.</summary>
    public int DepartmentId { get; init; }
}
