namespace GSS.Business.DTOs;

/// <summary>All of a survey's owners.</summary>
public sealed record SaveSurveyOwnersDto
{
    /// <summary>MIS role of the primary owner.</summary>
    public int PrimaryRoleId { get; init; }

    /// <summary>MIS roles of the secondary owners, without the primary one.</summary>
    public IReadOnlyList<int> SecondaryRoleIds { get; init; } = [];
}
