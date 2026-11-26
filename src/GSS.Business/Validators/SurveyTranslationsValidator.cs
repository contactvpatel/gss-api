using FluentValidation;
using GSS.Business.DTOs;
using GSS.Business.Helpers;

namespace GSS.Business.Validators;

/// <summary>
/// Validates a survey's translations: a supported language code, and a name and description per language. Lengths
/// match the <c>dbo.Survey</c> columns of the primary text.
/// </summary>
public class SurveyTranslationsValidator : AbstractValidator<IReadOnlyDictionary<string, SurveyTranslationDto>>
{
    /// <summary>Defines the rules.</summary>
    public SurveyTranslationsValidator()
    {
        RuleFor(x => x.Keys)
            .Must(keys => keys.All(k => SurveyTranslations.SupportedLanguages.Contains(k)))
            .WithMessage($"Only these translation languages are supported: {string.Join(", ", SurveyTranslations.SupportedLanguages)}.");

        RuleForEach(x => x.Values)
            .Must(t => t is not null && !string.IsNullOrWhiteSpace(t.Name) && !string.IsNullOrWhiteSpace(t.Description))
            .WithMessage("A translation needs a name and a description.")
            .Must(t => t?.Name is null || t.Name.Length <= CreateSurveyDtoValidator.NameMaxLength)
            .WithMessage($"Translation name must be at most {CreateSurveyDtoValidator.NameMaxLength} characters.")
            .Must(t => t?.Description is null || t.Description.Length <= CreateSurveyDtoValidator.DescriptionMaxLength)
            .WithMessage($"Translation description must be at most {CreateSurveyDtoValidator.DescriptionMaxLength} characters.");
    }
}
