using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a question's settings: decimal places in range, a three-letter currency code, Consent terms of a
/// bounded length with an https link, and a Rating Star count in range with a known symbol.
/// </summary>
public class QuestionSettingsValidator : AbstractValidator<QuestionSettingsDto>
{
    /// <summary>Defines the rules.</summary>
    public QuestionSettingsValidator()
    {
        RuleFor(x => x.DecimalPlaces)
            .InclusiveBetween(0, QuestionSettings.MaxDecimalPlaces)
            .When(x => x.DecimalPlaces != null)
            .WithMessage($"Decimal places must be between 0 and {QuestionSettings.MaxDecimalPlaces}.");

        RuleFor(x => x.CurrencyCode)
            .Must(code => code!.Trim().Length == 3 && code.Trim().All(char.IsAsciiLetter))
            .When(x => !string.IsNullOrWhiteSpace(x.CurrencyCode))
            .WithMessage("Currency must be a three-letter ISO 4217 code, e.g. USD.");

        RuleFor(x => x.TermsText)
            .MaximumLength(QuestionSettings.TermsTextMaxLength)
            .WithMessage($"Terms must be at most {QuestionSettings.TermsTextMaxLength} characters.");

        RuleFor(x => x.TermsUrl)
            .MaximumLength(QuestionSettings.TermsUrlMaxLength)
            .WithMessage($"Terms link must be at most {QuestionSettings.TermsUrlMaxLength} characters.")
            .Must(IsHttpsUrl)
            .When(x => !string.IsNullOrWhiteSpace(x.TermsUrl))
            .WithMessage("Terms link must be an absolute https address.");

        RuleFor(x => x.RatingCount)
            .InclusiveBetween(QuestionSettings.MinRatingCount, QuestionSettings.MaxRatingCount)
            .When(x => x.RatingCount != null)
            .WithMessage($"Rating must have between {QuestionSettings.MinRatingCount} and {QuestionSettings.MaxRatingCount} symbols.");

        RuleFor(x => x.RatingIcon)
            .Must(icon => QuestionSettings.RatingIcons.Contains(icon!.Trim().ToLowerInvariant()))
            .When(x => !string.IsNullOrWhiteSpace(x.RatingIcon))
            .WithMessage($"Rating symbol must be one of: {string.Join(", ", QuestionSettings.RatingIcons)}.");
    }

    private static bool IsHttpsUrl(string? url)
    {
        return Uri.TryCreate(url!.Trim(), UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && !string.IsNullOrEmpty(uri.Host);
    }
}
