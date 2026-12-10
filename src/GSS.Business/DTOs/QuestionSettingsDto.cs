namespace GSS.Business.DTOs;

/// <summary>
/// Options of a question that depend on its type. A setting the type does not use is kept but has no effect.
/// </summary>
public sealed record QuestionSettingsDto
{
    /// <summary>Decimal and Currency: the most digits after the decimal point (0 to 6); null means 2.</summary>
    public int? DecimalPlaces { get; init; }

    /// <summary>Currency: the ISO 4217 code shown beside the amount, e.g. USD or INR; null means USD.</summary>
    public string? CurrencyCode { get; init; }

    /// <summary>Consent: the terms the respondent agrees to, shown beside the checkbox (at most 4000 characters).</summary>
    public string? TermsText { get; init; }

    /// <summary>Consent: an https link to the full terms.</summary>
    public string? TermsUrl { get; init; }

    /// <summary>Rating Star: how many symbols the rating has (3 to 10); null means 5.</summary>
    public int? RatingCount { get; init; }

    /// <summary>Rating Star: the symbol rated with, star, heart or thumb; null means a star.</summary>
    public string? RatingIcon { get; init; }
}
