namespace GSS.Business.DTOs;

/// <summary>
/// A department the caller may manage.
/// </summary>
public sealed record ManageableDepartmentDto
{
    /// <summary>The department.</summary>
    public int DepartmentId { get; init; }

    /// <summary>True when ASM shares the department with the caller; false when it belongs to the caller's own position.</summary>
    public bool IsGranted { get; init; }
}
