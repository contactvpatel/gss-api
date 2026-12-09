using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a question's translations: a supported language code, and a question text per language.
/// </summary>
public class QuestionTranslationsValidator() : TranslationsValidator<QuestionTranslationDto>(
    QuestionTranslations.SupportedLanguages,
    $"Translations support only these languages: {string.Join(", ", QuestionTranslations.SupportedLanguages)}.",
    new TranslationValidator())
{
    private sealed class TranslationValidator : AbstractValidator<QuestionTranslationDto>
    {
        public TranslationValidator()
        {
            RuleFor(t => t.Name)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translation Question is required.")
                .MaximumLength(CreateQuestionDtoValidator.NameMaxLength)
                .WithMessage($"Translation Question must be at most {CreateQuestionDtoValidator.NameMaxLength} characters.");
        }
    }
}
