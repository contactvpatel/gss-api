using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a survey's translations: a supported language code, and a name and description per language. Lengths
/// match the <c>dbo.Survey</c> columns of the primary text.
/// </summary>
public class SurveyTranslationsValidator() : TranslationsValidator<SurveyTranslationDto>(
    SurveyTranslations.SupportedLanguages,
    $"Only these translation languages are supported: {string.Join(", ", SurveyTranslations.SupportedLanguages)}.",
    new TranslationValidator())
{
    private sealed class TranslationValidator : AbstractValidator<SurveyTranslationDto>
    {
        public TranslationValidator()
        {
            RuleFor(t => t.Name)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translation name is required.")
                .MaximumLength(CreateSurveyDtoValidator.NameMaxLength)
                .WithMessage($"Translation name must be at most {CreateSurveyDtoValidator.NameMaxLength} characters.");

            RuleFor(t => t.Description)
                .Cascade(CascadeMode.Stop)
                .Must(text => !string.IsNullOrWhiteSpace(text))
                .WithMessage("Translation description is required.")
                .MaximumLength(CreateSurveyDtoValidator.DescriptionMaxLength)
                .WithMessage($"Translation description must be at most {CreateSurveyDtoValidator.DescriptionMaxLength} characters.");
        }
    }
}
