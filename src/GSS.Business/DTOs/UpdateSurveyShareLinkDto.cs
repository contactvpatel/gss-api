namespace GSS.Business.DTOs;

/// <summary>
/// The editable fields of a share link, all replaced at once: a date or limit left out (null) means none. The access
/// mode and the address never change.
/// </summary>
public sealed record UpdateSurveyShareLinkDto
{
    /// <summary>Name for managers (required, at most 100 characters).</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>New responses are accepted from this time (UTC); leave out for no start.</summary>
    public DateTime? OpensAt { get; init; }

    /// <summary>New responses are accepted until this time (UTC), later than the start; leave out for no end.</summary>
    public DateTime? ClosesAt { get; init; }

    /// <summary>Most responses the link accepts (at least 1); leave out for no limit.</summary>
    public int? MaxResponses { get; init; }

    /// <summary>Required. False revokes the link: nothing opens through it. True turns it back on.</summary>
    public bool? IsActive { get; init; }
}
