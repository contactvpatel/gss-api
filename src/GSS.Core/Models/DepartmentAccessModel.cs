namespace GSS.Core.Models;

/// <summary>
/// The departments ASM shares with the user for one combination of role and position.
/// </summary>
public class DepartmentAccessModel
{
    /// <summary>Identifier of the role the grants apply to.</summary>
    public int RoleId { get; set; }

    /// <summary>Identifier of the position the grants apply to.</summary>
    public int PositionId { get; set; }

    /// <summary>Departments granted to that role and position for this application.</summary>
    public List<GrantedDepartmentModel> DepartmentAccess { get; set; } = new();
}

/// <summary>
/// One department granted to the user.
/// </summary>
public class GrantedDepartmentModel
{
    /// <summary>Division of the granted department.</summary>
    public int DivisionId { get; set; }

    /// <summary>The granted department.</summary>
    public int DepartmentId { get; set; }
}
