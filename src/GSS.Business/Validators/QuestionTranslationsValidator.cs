using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a question's translations: a supported language code, and a question text per language.
/// </summary>
public class QuestionTranslationsValidator : AbstractValidator<IReadOnlyDictionary<string, QuestionTranslationDto>>
{
    /// <summary>Defines the rules.</summary>
    public QuestionTranslationsValidator()
    {
        RuleFor(x => x.Keys)
            .Must(keys => keys.All(k => QuestionTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Translations support only these languages: {string.Join(", ", QuestionTranslations.SupportedLanguages)}.");

        RuleForEach(x => x.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.Name))
            .WithMessage("Translation Question is required.")
            .Must(t => t is null || t.Name.Length <= CreateQuestionDtoValidator.NameMaxLength)
            .WithMessage($"Translation Question must be at most {CreateQuestionDtoValidator.NameMaxLength} characters.");
    }
}
