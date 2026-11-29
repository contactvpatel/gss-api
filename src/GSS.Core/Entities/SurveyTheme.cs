namespace GSS.Core.Entities;

/// <summary>
/// A theme surveys can be designed from (<c>dbo.SurveyTheme</c>): a GSS theme when <see cref="DepartmentId"/> is null,
/// else one department's. The built-in GSS default theme is not a row.
/// </summary>
public class SurveyTheme : EntityBase
{
    /// <summary>Identity column.</summary>
    public int SurveyThemeId { get; set; }

    /// <inheritdoc />
    public override int Id
    {
        get => SurveyThemeId;
        set => SurveyThemeId = value;
    }

    /// <summary>The department that owns the theme; null for a theme GSS offers every department.</summary>
    public int? DepartmentId { get; set; }

    /// <summary>Name shown on the theme's card.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Every token, as a JSON object of token path to value.</summary>
    public string TokensJson { get; set; } = "{}";

    /// <summary>The token paths a survey using the theme may not override, as a JSON array.</summary>
    public string LockedPathsJson { get; set; } = "[]";

    /// <summary>Raised on each change of the tokens or locks.</summary>
    public int Version { get; set; }
}
