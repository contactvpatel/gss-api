namespace GSS.Core.Entities;

/// <summary>
/// A category of surveys (<c>dbo.SurveyType</c>), owned by one department.
/// </summary>
public class SurveyType : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyTypeId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyTypeId;
        set => SurveyTypeId = value;
    }

    /// <summary>Name, unique among the active survey types of one department.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Description.</summary>
    public string? Description { get; set; }

    /// <summary>Owning department (an MIS department ID).</summary>
    public int DepartmentId { get; set; }
}
