namespace GSS.Business.DTOs;

/// <summary>The roles that own a survey.</summary>
public sealed record SurveyOwnersDto
{
    /// <summary>MIS role of the primary owner, or null when there is none.</summary>
    public int? PrimaryRoleId { get; init; }

    /// <summary>MIS roles of the secondary owners.</summary>
    public IReadOnlyList<int> SecondaryRoleIds { get; init; } = [];
}
