using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a regular expression's translations: a supported language code, and a validation message per language.
/// </summary>
public class RegularExpressionTranslationsValidator() : TranslationsValidator<RegularExpressionTranslationDto>(
    RegularExpressionTranslations.SupportedLanguages,
    $"Translations support only these languages: {string.Join(", ", RegularExpressionTranslations.SupportedLanguages)}.",
    new TranslationValidator())
{
    private sealed class TranslationValidator : AbstractValidator<RegularExpressionTranslationDto>
    {
        public TranslationValidator()
        {
            RuleFor(t => t.ValidationMessage)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translation Validation message is required.")
                .MaximumLength(CreateRegularExpressionDtoValidator.ValidationMessageMaxLength)
                .WithMessage($"Translation Validation message must be at most {CreateRegularExpressionDtoValidator.ValidationMessageMaxLength} characters.");
        }
    }
}
