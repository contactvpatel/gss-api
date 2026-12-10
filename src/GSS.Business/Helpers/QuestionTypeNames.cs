namespace GSS.Business.Helpers;

/// <summary>
/// Names of the question types added with typed answer formats (codes of the <c>QuestionTypeId</c> group, seeded by
/// <c>GSS-018</c>). Code and client match a type by its name, as for the legacy types.
/// </summary>
public static class QuestionTypeNames
{
    /// <summary>A whole number (number keypad).</summary>
    public const string Number = "Number";

    /// <summary>A number with a fraction; the places come from the question's settings.</summary>
    public const string Decimal = "Decimal";

    /// <summary>An amount of money in the currency of the question's settings.</summary>
    public const string Currency = "Currency";

    /// <summary>An email address.</summary>
    public const string Email = "Email";

    /// <summary>A phone number (phone keypad).</summary>
    public const string Phone = "Phone";

    /// <summary>A date and a time of day, as the respondent entered them.</summary>
    public const string DateTime = "Date Time";

    /// <summary>A drawn signature.</summary>
    public const string Signature = "Signature";

    /// <summary>A checkbox that agrees to terms; the question's settings hold the terms' text or link.</summary>
    public const string Consent = "Consent";

    /// <summary>
    /// A legacy type (not in <see cref="Formatted"/>): its answer is the number of stars chosen, 0 for none, and its
    /// settings hold how many symbols it has.
    /// </summary>
    public const string RatingStar = "Rating Star";

    /// <summary>
    /// A legacy type (not in <see cref="Formatted"/>): the respondent puts its options in order. Named "Reorder Response
    /// Options" until the GSS-020 seed renamed it.
    /// </summary>
    public const string Ranking = "Ranking";

    /// <summary>Every formatted type above, in the order the seed adds them.</summary>
    public static readonly IReadOnlyList<string> Formatted =
        [Number, Decimal, Currency, Email, Phone, DateTime, Signature, Consent];
}
