namespace GSS.Business.DTOs;

/// <summary>
/// One saved state of a survey's design, as the history lists it.
/// </summary>
public sealed record SurveyDesignVersionSummaryDto
{
    /// <summary>The version's ID.</summary>
    public int SurveyDesignVersionId { get; init; }

    /// <summary>When it was saved (UTC).</summary>
    public DateTime Saved { get; init; }

    /// <summary>The theme it was based on; null for the GSS default theme.</summary>
    public int? SurveyThemeId { get; init; }

    /// <summary>The theme's name; null for the GSS default theme or a theme deleted since.</summary>
    public string? ThemeName { get; init; }

    /// <summary>How many settings it changed from its theme.</summary>
    public int Changes { get; init; }
}
