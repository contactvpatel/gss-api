using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class UpdateSurveyLanguagesValidatorTests
{
    private readonly UpdateSurveyLanguagesDtoValidator _validator = new();

    [Fact]
    public void AcceptsTheLongestTranslation_AndNone()
    {
        IsValid(Enabled(new string('n', 250), new string('d', 512))).Should().BeTrue();
        IsValid(Enabled() with { Translations = new Dictionary<string, SurveyTranslationDto>() }).Should().BeTrue();
    }

    [Fact]
    public void SwitchingOff_ChecksNothingElse()
    {
        IsValid(new UpdateSurveyLanguagesDto { EnableMultiLanguage = false }).Should().BeTrue();
        IsValid(Enabled(string.Empty, string.Empty) with { EnableMultiLanguage = false, PrimaryLanguageId = 0 }).Should().BeTrue();
    }

    [Fact]
    public void NeedsTheSwitch()
    {
        IsValid(Enabled() with { EnableMultiLanguage = null }).Should().BeFalse();
    }

    [Fact]
    public void WhenOn_NeedsAPrimaryLanguageAndTranslations()
    {
        IsValid(Enabled() with { PrimaryLanguageId = null }).Should().BeFalse();
        IsValid(Enabled() with { PrimaryLanguageId = 0 }).Should().BeFalse();
        IsValid(Enabled() with { Translations = null }).Should().BeFalse();
    }

    [Fact]
    public void RejectsAnotherLanguage_NamingTheSupportedOnes()
    {
        var dto = Enabled() with
        {
            Translations = new Dictionary<string, SurveyTranslationDto> { ["hi"] = new() { Name = "n", Description = "d" } }
        };

        _validator.Validate(dto).Errors.Should().ContainSingle()
            .Which.ErrorMessage.Should().Be("Only these translation languages are supported: gu.");
    }

    [Fact]
    public void RejectsANullTranslation()
    {
        var dto = Enabled() with { Translations = new Dictionary<string, SurveyTranslationDto> { ["gu"] = null! } };

        IsValid(dto).Should().BeFalse();
    }

    [Theory]
    [InlineData("", "d")]
    [InlineData(" ", "d")]
    [InlineData(null, "d")]
    [InlineData("n", "")]
    [InlineData("n", null)]
    public void NeedsNameAndDescription(string? name, string? description)
    {
        IsValid(Enabled(name!, description!)).Should().BeFalse();
    }

    [Fact]
    public void RejectsTooLongText()
    {
        IsValid(Enabled(new string('n', 251), "d")).Should().BeFalse();
        IsValid(Enabled("n", new string('d', 513))).Should().BeFalse();
    }

    [Fact]
    public void ThankYouTranslations_AreOptional_AndMayBeEmpty()
    {
        IsValid(Enabled() with { ThankYouTranslations = null }).Should().BeTrue();
        IsValid(Enabled() with { ThankYouTranslations = new Dictionary<string, SurveyThankYouTranslationDto>() }).Should().BeTrue();
        IsValid(ThankYou("gu", "આભાર", string.Empty)).Should().BeTrue();
        IsValid(ThankYou("gu", new string('h', 120), new string('m', 1000))).Should().BeTrue();
    }

    [Fact]
    public void ThankYouTranslations_NeedASupportedLanguageAHeadingAndAMessage()
    {
        IsValid(ThankYou("hi", "h", "m")).Should().BeFalse();
        IsValid(ThankYou("gu", " ", "m")).Should().BeFalse();
        IsValid(ThankYou("gu", null!, "m")).Should().BeFalse();
        IsValid(ThankYou("gu", "h", null!)).Should().BeFalse();
        IsValid(Enabled() with { ThankYouTranslations = new Dictionary<string, SurveyThankYouTranslationDto> { ["gu"] = null! } })
            .Should().BeFalse();
    }

    [Fact]
    public void ThankYouTranslations_AreBounded()
    {
        IsValid(ThankYou("gu", new string('h', 121), "m")).Should().BeFalse();
        IsValid(ThankYou("gu", "h", new string('m', 1001))).Should().BeFalse();
    }

    [Fact]
    public void ThankYouTranslations_AreNotCheckedWhenOff()
    {
        IsValid(ThankYou("hi", " ", "m") with { EnableMultiLanguage = false }).Should().BeTrue();
    }

    private static UpdateSurveyLanguagesDto ThankYou(string language, string heading, string message)
    {
        return Enabled() with
        {
            ThankYouTranslations = new Dictionary<string, SurveyThankYouTranslationDto>
            {
                [language] = new() { Heading = heading, Message = message }
            }
        };
    }

    private bool IsValid(UpdateSurveyLanguagesDto dto)
    {
        return _validator.Validate(dto).IsValid;
    }

    private static UpdateSurveyLanguagesDto Enabled(string name = "નામ", string description = "વર્ણન")
    {
        return new UpdateSurveyLanguagesDto
        {
            EnableMultiLanguage = true,
            PrimaryLanguageId = 64,
            Translations = new Dictionary<string, SurveyTranslationDto>
            {
                ["gu"] = new() { Name = name, Description = description }
            }
        };
    }
}
