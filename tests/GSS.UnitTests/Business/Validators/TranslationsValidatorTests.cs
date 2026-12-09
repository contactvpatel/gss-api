using FluentAssertions;
using FluentValidation;
using FluentValidation.Results;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

/// <summary>
/// Translation errors name the language they belong to (<c>Translations[gu].Name</c>), and a text sent as JSON null
/// (<c>{"gu":{"name":null}}</c>) is a 400 like a blank one, never a 500.
/// </summary>
[Trait("Category", TestCategories.Unit)]
public class TranslationsValidatorTests
{
    [Fact]
    public void Section_NullName_IsRequired()
    {
        Single(new SectionTranslationsValidator(), new SectionTranslationDto { Name = null! })
            .Should().Be(("Translations[gu].Name", "Translation Name is required."));
    }

    [Fact]
    public void Question_NullText_IsRequired()
    {
        Single(new QuestionTranslationsValidator(), new QuestionTranslationDto { Name = null! })
            .Should().Be(("Translations[gu].Name", "Translation Question is required."));
    }

    [Fact]
    public void Response_NullName_IsRequired()
    {
        Single(new ResponseTranslationsValidator(), new ResponseTranslationDto { Name = null! })
            .Should().Be(("Translations[gu].Name", "Translation Name is required."));
    }

    [Fact]
    public void RegularExpression_NullMessage_IsRequired()
    {
        Single(new RegularExpressionTranslationsValidator(), new RegularExpressionTranslationDto { ValidationMessage = null! })
            .Should().Be(("Translations[gu].ValidationMessage", "Translation Validation message is required."));
    }

    [Fact]
    public void Survey_NameAndDescription_AreEachNamed()
    {
        Errors(new SurveyTranslationsValidator(), new Dictionary<string, SurveyTranslationDto> { ["gu"] = new() { Name = " ", Description = null! } })
            .Should().Equal(
                ("Translations[gu].Name", "Translation name is required."),
                ("Translations[gu].Description", "Translation description is required."));
    }

    [Fact]
    public void ThankYou_MayHaveAnEmptyMessage_ButNeedsAHeading()
    {
        Errors(new SurveyThankYouTranslationsValidator(), new Dictionary<string, SurveyThankYouTranslationDto> { ["gu"] = new() { Heading = "", Message = "" } })
            .Should().Equal(("Translations[gu].Heading", "Translated thank-you heading is required."));
    }

    [Fact]
    public void AnUnsupportedLanguage_AndAMissingTranslation_AreNamedByTheirLanguage()
    {
        var translations = new Dictionary<string, SectionTranslationDto> { ["hi"] = new() { Name = "n" }, ["gu"] = null! };

        Errors(new SectionTranslationsValidator(), translations).Should().Equal(
            ("Translations[hi]", "Translations support only these languages: gu."),
            ("Translations[gu]", "Translation is required."));
    }

    [Fact]
    public void ThroughTheRequest_TheKeyStartsWithTranslations()
    {
        var result = new CreateSectionDtoValidator().Validate(new CreateSectionDto
        {
            Name = "Section",
            DepartmentId = 1,
            Translations = new Dictionary<string, SectionTranslationDto> { ["gu"] = new() { Name = new string('a', CreateSectionDtoValidator.NameMaxLength + 1) } }
        });

        result.Errors.Should().ContainSingle().Which.PropertyName.Should().Be("Translations[gu].Name");
    }

    [Fact]
    public void ValidTranslations_Pass()
    {
        Errors(new SectionTranslationsValidator(), new Dictionary<string, SectionTranslationDto> { ["gu"] = new() { Name = "n", Description = null } })
            .Should().BeEmpty();
    }

    private static (string Key, string Message) Single<T>(AbstractValidator<IReadOnlyDictionary<string, T>> validator, T translation)
    {
        return Errors(validator, new Dictionary<string, T> { ["gu"] = translation }).Should().ContainSingle().Subject;
    }

    private static List<(string Key, string Message)> Errors<T>(
        AbstractValidator<IReadOnlyDictionary<string, T>> validator, Dictionary<string, T> translations)
    {
        // As a request validates them: under its Translations property.
        InlineValidator<Holder<T>> request = [];
        request.RuleFor(h => h.Translations).SetValidator(validator);
        ValidationResult result = request.Validate(new Holder<T>(translations));
        return [.. result.Errors.Select(e => (e.PropertyName, e.ErrorMessage))];
    }

    private sealed record Holder<T>(IReadOnlyDictionary<string, T> Translations);
}
