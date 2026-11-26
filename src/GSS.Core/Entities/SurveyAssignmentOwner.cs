namespace GSS.Core.Entities;

/// <summary>
/// A further owner of a survey assignment (<c>dbo.SurveyAssignmentOwner</c>).
/// </summary>
public class SurveyAssignmentOwner : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyAssignmentOwnerId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyAssignmentOwnerId;
        set => SurveyAssignmentOwnerId = value;
    }

    /// <summary>The assignment.</summary>
    public int SurveyAssignmentId { get; set; }

    /// <summary>A <c>dbo.Code</c> ID of the <c>SurveyOwnerTypeId</c> code group.</summary>
    public int SurveyOwnerTypeId { get; set; }

    /// <summary>MIS position of the owner.</summary>
    public int PositionId { get; set; }

    /// <summary>MIS person holding the position; null when vacant.</summary>
    public int? PersonId { get; set; }
}
