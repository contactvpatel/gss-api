using System.Text.Json;

namespace GSS.Business.DTOs;

/// <summary>
/// A theme a survey can be designed from.
/// </summary>
public sealed record SurveyThemeDto
{
    /// <summary>Theme ID; null for the built-in GSS default theme.</summary>
    public int? SurveyThemeId { get; init; }

    /// <summary>Name shown on the theme's card.</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>The department that owns the theme; null for a GSS theme.</summary>
    public int? DepartmentId { get; init; }

    /// <summary>Raised on each change of the theme.</summary>
    public int Version { get; init; }

    /// <summary>Every design setting, by setting name (e.g. <c>color.primary</c>).</summary>
    public IReadOnlyDictionary<string, JsonElement> Tokens { get; init; } = new Dictionary<string, JsonElement>();

    /// <summary>The settings a survey using the theme can't change.</summary>
    public IReadOnlyList<string> LockedPaths { get; init; } = [];

    /// <summary>How many surveys use a department theme; null for a GSS theme, which no department can change.</summary>
    public int? UsedBySurveys { get; init; }
}
