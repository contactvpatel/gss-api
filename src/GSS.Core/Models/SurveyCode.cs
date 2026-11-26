namespace GSS.Core.Models;

/// <summary>A lookup value used by surveys: an active <c>dbo.Code</c> row with its group's name.</summary>
public sealed class SurveyCode
{
    /// <summary>Name of the code group, e.g. <c>SurveyAssignmentTypeId</c>.</summary>
    public string GroupName { get; init; } = string.Empty;

    /// <summary>Code ID, as stored on the survey tables.</summary>
    public int CodeId { get; init; }

    /// <summary>Display name, e.g. <c>Karyakar Report</c>.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>Position within the group.</summary>
    public int DisplayOrder { get; init; }
}
