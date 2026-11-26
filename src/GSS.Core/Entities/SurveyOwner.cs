namespace GSS.Core.Entities;

/// <summary>
/// A role that owns a survey (<c>dbo.SurveyOwner</c>).
/// </summary>
public class SurveyOwner : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyOwnerId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyOwnerId;
        set => SurveyOwnerId = value;
    }

    /// <summary>The survey.</summary>
    public int SurveyId { get; set; }

    /// <summary>A <c>dbo.Code</c> ID of the <c>SurveyOwnerTypeId</c> code group.</summary>
    public int SurveyOwnerTypeId { get; set; }

    /// <summary>MIS role.</summary>
    public int RoleId { get; set; }
}
