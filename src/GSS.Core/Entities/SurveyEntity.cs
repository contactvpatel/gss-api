namespace GSS.Core.Entities;

/// <summary>
/// One row of a survey's coverage: who it is run for (<c>dbo.SurveyEntity</c>).
/// </summary>
public class SurveyEntity : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyEntityId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyEntityId;
        set => SurveyEntityId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>MIS geo level of the row.</summary>
    public int GeoLevelId { get; set; }

    /// <summary>MIS entity type, or null for every type.</summary>
    public int? EntityTypeId { get; set; }

    /// <summary>MIS entity, or null for every entity.</summary>
    public int? EntityId { get; set; }
}
