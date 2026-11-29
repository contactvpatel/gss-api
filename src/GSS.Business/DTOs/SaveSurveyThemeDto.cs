using System.Text.Json;

namespace GSS.Business.DTOs;

/// <summary>
/// A department theme, as created or replaced.
/// </summary>
public sealed record SaveSurveyThemeDto
{
    /// <summary>The department that owns the theme (required on create; a theme never moves to another department).</summary>
    public int? DepartmentId { get; init; }

    /// <summary>Name shown on the theme's card, unique among the department's themes.</summary>
    public string? Name { get; init; }

    /// <summary>The theme's settings, by setting name (required). A setting left out takes the GSS default's value.</summary>
    public IReadOnlyDictionary<string, JsonElement>? Tokens { get; init; }

    /// <summary>The settings a survey using the theme can't change (required; send an empty list for none).</summary>
    public IReadOnlyList<string>? LockedPaths { get; init; }
}
