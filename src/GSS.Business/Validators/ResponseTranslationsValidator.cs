using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a response's translations: a supported language code, and a text per language.
/// </summary>
public class ResponseTranslationsValidator() : TranslationsValidator<ResponseTranslationDto>(
    ResponseTranslations.SupportedLanguages,
    $"Translations support only these languages: {string.Join(", ", ResponseTranslations.SupportedLanguages)}.",
    new TranslationValidator())
{
    private sealed class TranslationValidator : AbstractValidator<ResponseTranslationDto>
    {
        public TranslationValidator()
        {
            RuleFor(t => t.Name)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translation Name is required.")
                .MaximumLength(CreateResponseDtoValidator.NameMaxLength)
                .WithMessage($"Translation Name must be at most {CreateResponseDtoValidator.NameMaxLength} characters.");
        }
    }
}
