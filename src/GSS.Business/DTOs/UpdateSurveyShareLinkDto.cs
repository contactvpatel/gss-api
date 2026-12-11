namespace GSS.Business.DTOs;

/// <summary>
/// Changes to a share link. A field left out keeps its value. The access mode and the address never change.
/// </summary>
public sealed record UpdateSurveyShareLinkDto
{
    /// <summary>Name for managers (at most 100 characters).</summary>
    public string? Label { get; init; }

    /// <summary>New responses are accepted from this time (UTC).</summary>
    public DateTime? OpensAt { get; init; }

    /// <summary>New responses are accepted until this time (UTC), later than the start.</summary>
    public DateTime? ClosesAt { get; init; }

    /// <summary>Most responses the link accepts (at least 1).</summary>
    public int? MaxResponses { get; init; }

    /// <summary>False revokes the link: nothing opens through it. True turns it back on.</summary>
    public bool? IsActive { get; init; }
}
