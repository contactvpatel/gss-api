using System.Text.RegularExpressions;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Matches a typed answer against the regular expressions of its survey question, as the answer form does in the
/// browser: the trimmed text, only for the two text question types (the ones that take validations).
/// </summary>
public static class SurveyAnswerPatterns
{
    /// <summary>The message when a validation has none of its own.</summary>
    public const string DefaultMessage = "This answer is not in the expected form.";

    // Short, because the legacy entry is anonymous. A save stops at its first failure, so it waits this long once at most.
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromMilliseconds(250);

    /// <summary>The names of the question types whose answers are typed text.</summary>
    public static readonly IReadOnlyList<string> TextQuestionTypes = ["Text Box", "Text Area (Multiline Text Box)"];

    /// <summary>The message of the first validation the answer fails, or null when it passes them all.</summary>
    public static string? Check(SurveyQuestionDto question, string? value)
    {
        ArgumentNullException.ThrowIfNull(question);
        string text = value?.Trim() ?? string.Empty;
        if (text.Length == 0 || !TextQuestionTypes.Contains(question.QuestionTypeName, StringComparer.OrdinalIgnoreCase))
        {
            return null;
        }

        var failed = question.Validations.FirstOrDefault(v => !Matches(v.Pattern, text));
        if (failed is null)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(failed.ValidationMessage) ? DefaultMessage : failed.ValidationMessage.Trim();
    }

    /// <summary>
    /// False when the text does not match, or cannot be matched in time. A blank pattern (a deleted expression) and one
    /// that does not compile (saved by the old app) are not checked.
    /// </summary>
    private static bool Matches(string pattern, string text)
    {
        if (string.IsNullOrEmpty(pattern))
        {
            return true;
        }

        try
        {
            return Regex.IsMatch(text, pattern, RegexOptions.None, MatchTimeout);
        }
        catch (ArgumentException)
        {
            return true;
        }
        catch (RegexMatchTimeoutException)
        {
            return false;
        }
    }
}
