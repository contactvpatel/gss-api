using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a regular expression's translations: a supported language code, and a validation message per language.
/// </summary>
public class RegularExpressionTranslationsValidator : AbstractValidator<IReadOnlyDictionary<string, RegularExpressionTranslationDto>>
{
    /// <summary>Defines the rules.</summary>
    public RegularExpressionTranslationsValidator()
    {
        RuleFor(x => x.Keys)
            .Must(keys => keys.All(k => RegularExpressionTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Translations support only these languages: {string.Join(", ", RegularExpressionTranslations.SupportedLanguages)}.");

        RuleForEach(x => x.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.ValidationMessage))
            .WithMessage("Translation Validation message is required.")
            .Must(t => t is null || t.ValidationMessage.Length <= CreateRegularExpressionDtoValidator.ValidationMessageMaxLength)
            .WithMessage(
                $"Translation Validation message must be at most {CreateRegularExpressionDtoValidator.ValidationMessageMaxLength} characters.");
    }
}
