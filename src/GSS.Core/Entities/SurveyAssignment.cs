namespace GSS.Core.Entities;

/// <summary>
/// A Karyakar Report survey given to the holder of a position for one entity (<c>dbo.SurveyAssignment</c>).
/// </summary>
public class SurveyAssignment : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyAssignmentId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyAssignmentId;
        set => SurveyAssignmentId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>MIS geo level of the entity.</summary>
    public int GeoLevelId { get; set; }

    /// <summary>MIS entity reported on.</summary>
    public int EntityId { get; set; }

    /// <summary>A <c>dbo.Code</c> ID of the <c>SurveyOwnerTypeId</c> code group.</summary>
    public int SurveyOwnerTypeId { get; set; }

    /// <summary>MIS position of the owner.</summary>
    public int PositionId { get; set; }

    /// <summary>MIS person holding the position; null when vacant.</summary>
    public int? PersonId { get; set; }
}
