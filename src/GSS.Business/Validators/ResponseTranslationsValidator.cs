using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a response's translations: a supported language code, and a text per language.
/// </summary>
public class ResponseTranslationsValidator : AbstractValidator<IReadOnlyDictionary<string, ResponseTranslationDto>>
{
    /// <summary>Defines the rules.</summary>
    public ResponseTranslationsValidator()
    {
        RuleFor(x => x.Keys)
            .Must(keys => keys.All(k => ResponseTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Translations support only these languages: {string.Join(", ", ResponseTranslations.SupportedLanguages)}.");

        RuleForEach(x => x.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.Name))
            .WithMessage("Translation Name is required.")
            .Must(t => t is null || t.Name.Length <= CreateResponseDtoValidator.NameMaxLength)
            .WithMessage($"Translation Name must be at most {CreateResponseDtoValidator.NameMaxLength} characters.");
    }
}
