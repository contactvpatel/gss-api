using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a section's translations: a supported language code, a name per language and an optional description, as
/// long as the section's own columns allow.
/// </summary>
public class SectionTranslationsValidator : AbstractValidator<IReadOnlyDictionary<string, SectionTranslationDto>>
{
    /// <summary>Defines the rules.</summary>
    public SectionTranslationsValidator()
    {
        RuleFor(x => x.Keys)
            .Must(keys => keys.All(k => SectionTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Translations support only these languages: {string.Join(", ", SectionTranslations.SupportedLanguages)}.");

        RuleForEach(x => x.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.Name))
            .WithMessage("Translation Name is required.")
            .Must(t => t is null || t.Name.Length <= CreateSectionDtoValidator.NameMaxLength)
            .WithMessage($"Translation Name must be at most {CreateSectionDtoValidator.NameMaxLength} characters.")
            .Must(t => t?.Description is null || t.Description.Length <= CreateSectionDtoValidator.DescriptionMaxLength)
            .WithMessage($"Translation Description must be at most {CreateSectionDtoValidator.DescriptionMaxLength} characters.");
    }
}
