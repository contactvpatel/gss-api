namespace GSS.Business.Helpers;

/// <summary>
/// The language codes a drawn survey uses. Primary languages are data (<c>PrimaryLanguageId</c> codes), so the primary
/// language is known by its name, as the legacy app knows it.
/// </summary>
public static class SurveyLanguageCodes
{
    /// <summary>The survey's own text.</summary>
    public const string English = "en";

    /// <summary>The one translation GSS keeps.</summary>
    public const string Gujarati = "gu";

    /// <summary>gu for the code named Gujarati; en for any other name, or none.</summary>
    public static string FromName(string? name)
    {
        return string.Equals(name?.Trim(), "Gujarati", StringComparison.OrdinalIgnoreCase) ? Gujarati : English;
    }
}
