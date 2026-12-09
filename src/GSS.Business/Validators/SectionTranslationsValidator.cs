using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a section's translations: a supported language code, a name per language and an optional description, as
/// long as the section's own columns allow.
/// </summary>
public class SectionTranslationsValidator() : TranslationsValidator<SectionTranslationDto>(
    SectionTranslations.SupportedLanguages,
    $"Translations support only these languages: {string.Join(", ", SectionTranslations.SupportedLanguages)}.",
    new TranslationValidator())
{
    private sealed class TranslationValidator : AbstractValidator<SectionTranslationDto>
    {
        public TranslationValidator()
        {
            RuleFor(t => t.Name)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translation Name is required.")
                .MaximumLength(CreateSectionDtoValidator.NameMaxLength)
                .WithMessage($"Translation Name must be at most {CreateSectionDtoValidator.NameMaxLength} characters.");

            RuleFor(t => t.Description)
                .MaximumLength(CreateSectionDtoValidator.DescriptionMaxLength)
                .WithMessage($"Translation Description must be at most {CreateSectionDtoValidator.DescriptionMaxLength} characters.");
        }
    }
}
