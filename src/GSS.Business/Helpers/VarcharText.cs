namespace GSS.Business.Helpers;

/// <summary>
/// Text a legacy <c>varchar</c> column (code page 1252) can hold: SQL Server would silently store any other character
/// as a question mark.
/// </summary>
internal static class VarcharText
{
    /// <summary>The characters code page 1252 puts outside Latin-1 (euro sign, curly quotes, dashes, ...).</summary>
    private const string CodePageExtras =
        "\u20ac\u201a\u0192\u201e\u2026\u2020\u2021\u02c6\u2030\u0160\u2039\u0152\u017d\u2018\u2019\u201c\u201d\u2022\u2013\u2014\u02dc\u2122\u0161\u203a\u0153\u017e\u0178";

    /// <summary>True for null and for text made only of code page 1252 characters.</summary>
    public static bool IsStorable(string? text)
    {
        return text is null || text.All(c => c <= '\u00ff' || CodePageExtras.Contains(c, StringComparison.Ordinal));
    }
}
