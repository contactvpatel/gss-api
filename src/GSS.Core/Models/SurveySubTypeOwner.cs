namespace GSS.Core.Models;

/// <summary>The department that owns an active survey sub-type, through its survey type.</summary>
public sealed class SurveySubTypeOwner
{
    /// <summary>The sub-type.</summary>
    public int SurveySubTypeId { get; init; }

    /// <summary>Department of the sub-type's survey type.</summary>
    public int DepartmentId { get; init; }
}
