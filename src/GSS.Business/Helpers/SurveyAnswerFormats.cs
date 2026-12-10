using System.Globalization;
using System.Text.RegularExpressions;
using GSS.Business.DTOs;

namespace GSS.Business.Helpers;

/// <summary>
/// Checks that a typed answer of a formatted question type (<see cref="QuestionTypeNames.Formatted"/>), or of a Rating
/// Star, is in the form the answer form writes, so a crafted request cannot store a value reports and exports cannot
/// read. A blank answer is not checked here (whether an answer is required is a separate rule).
/// </summary>
/// <remarks>
/// Stored formats (<c>SurveyResponseAnswer.Value</c>): Number <c>-12</c>; Decimal and Currency <c>1234.50</c> (invariant,
/// no grouping, the amount only); Email and Phone as typed; Date Time <c>MM/dd/yyyy hh:mm AM</c> (the legacy Date and
/// Time formats joined, the respondent's wall-clock time); Signature a PNG data URL; Consent <c>Agreed</c>; Rating Star
/// the number of symbols chosen, <c>0</c> to its count (<c>0</c> for none, as the legacy app stores it).
/// </remarks>
public static partial class SurveyAnswerFormats
{
    /// <summary>The value a ticked Consent checkbox stores.</summary>
    public const string ConsentValue = "Agreed";

    /// <summary>The start of a stored signature.</summary>
    public const string SignaturePrefix = "data:image/png;base64,";

    /// <summary>The longest stored signature (characters of the data URL, about 150 KB of image).</summary>
    public const int SignatureMaxLength = 200_000;

    /// <summary>The longest email address (RFC 5321).</summary>
    public const int EmailMaxLength = 254;

    /// <summary>The Date Time format, as stored.</summary>
    public const string DateTimeFormat = "MM/dd/yyyy hh:mm tt";

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    /// <summary>The message when the answer is not in its type's form, or null when it is (or the type has no format).</summary>
    public static string? Check(SurveyQuestionDto question, string? value)
    {
        ArgumentNullException.ThrowIfNull(question);
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return question.QuestionTypeName switch
        {
            QuestionTypeNames.Number => WholeNumber().IsMatch(value) ? null : "Enter a whole number.",
            QuestionTypeNames.Decimal => CheckDecimal(value, QuestionSettings.DecimalPlaces(question.Settings), allowNegative: true),
            QuestionTypeNames.Currency => CheckDecimal(value, QuestionSettings.DecimalPlaces(question.Settings), allowNegative: false),
            QuestionTypeNames.Email => value.Length <= EmailMaxLength && Email().IsMatch(value) ? null : "Enter a valid email address.",
            QuestionTypeNames.Phone => IsPhone(value) ? null : "Enter a valid phone number.",
            QuestionTypeNames.DateTime => DateTime.TryParseExact(
                value, DateTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? null : "Enter a valid date and time.",
            QuestionTypeNames.Signature => IsSignature(value) ? null : "The signature could not be read.",
            QuestionTypeNames.Consent => value == ConsentValue ? null : "Consent can only be given.",
            QuestionTypeNames.RatingStar => CheckRating(question, value),
            _ => null
        };
    }

    /// <summary>
    /// A rating is a whole number of symbols, up to the count: its options' when it has any (a legacy rating whose
    /// options name its stars), else its settings'.
    /// </summary>
    private static string? CheckRating(SurveyQuestionDto question, string value)
    {
        int count = question.Responses.Count > 0 ? question.Responses.Count : QuestionSettings.RatingCount(question.Settings);
        return RatingNumber().IsMatch(value) && int.Parse(value, CultureInfo.InvariantCulture) <= count
            ? null
            : $"Choose a rating from 1 to {count}.";
    }

    private static string? CheckDecimal(string value, int places, bool allowNegative)
    {
        var match = DecimalNumber().Match(value);
        if (!match.Success || (!allowNegative && value.StartsWith('-')))
        {
            return allowNegative ? "Enter a number." : "Enter an amount of zero or more.";
        }

        int fraction = match.Groups["fraction"].Length;
        if (fraction > places)
        {
            return places == 0 ? "Enter a whole number." : $"Enter a number with at most {places} decimal places.";
        }

        return null;
    }

    private static bool IsPhone(string value)
    {
        if (!PhoneCharacters().IsMatch(value))
        {
            return false;
        }

        int digits = value.Count(char.IsAsciiDigit);
        return digits is >= 7 and <= 15;
    }

    private static bool IsSignature(string value)
    {
        if (value.Length > SignatureMaxLength || !value.StartsWith(SignaturePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        string data = value[SignaturePrefix.Length..];
        byte[] bytes = new byte[data.Length * 3 / 4];
        return Convert.TryFromBase64String(data, bytes, out int written)
            && written >= PngSignature.Length
            && bytes.AsSpan(0, PngSignature.Length).SequenceEqual(PngSignature);
    }

    [GeneratedRegex(@"^-?[0-9]{1,15}$", RegexOptions.CultureInvariant)]
    private static partial Regex WholeNumber();

    [GeneratedRegex(@"^[0-9]{1,2}$", RegexOptions.CultureInvariant)]
    private static partial Regex RatingNumber();

    [GeneratedRegex(@"^-?[0-9]{1,15}(\.(?<fraction>[0-9]{1,6}))?$", RegexOptions.CultureInvariant)]
    private static partial Regex DecimalNumber();

    // The browser's own email check (an <input type="email">), plus a dot in the domain.
    [GeneratedRegex(@"^[a-zA-Z0-9.!#$%&'*+/=?^_`{|}~-]+@[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?(?:\.[a-zA-Z0-9](?:[a-zA-Z0-9-]{0,61}[a-zA-Z0-9])?)+$", RegexOptions.CultureInvariant)]
    private static partial Regex Email();

    [GeneratedRegex(@"^\+?[0-9 ().\-]{7,24}$", RegexOptions.CultureInvariant)]
    private static partial Regex PhoneCharacters();
}
