namespace GSS.Core.Entities;

/// <summary>
/// A sub-category of a survey type (<c>dbo.SurveySubType</c>). Department ownership comes from the parent survey type.
/// </summary>
public class SurveySubType : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveySubTypeId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveySubTypeId;
        set => SurveySubTypeId = value;
    }

    /// <summary>Parent survey type.</summary>
    public int SurveyTypeId { get; set; }

    /// <summary>Name, unique among the active sub-types of one survey type.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Description.</summary>
    public string? Description { get; set; }

    /// <summary>Name of the parent survey type. Read-only: filled by list reads that join the survey type, never written.</summary>
    public string? SurveyTypeName { get; set; }
}
