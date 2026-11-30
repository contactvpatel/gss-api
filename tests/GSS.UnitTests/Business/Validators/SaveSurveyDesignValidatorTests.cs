using System.Text.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Validators;

[Trait("Category", TestCategories.Unit)]
public class SaveSurveyDesignValidatorTests
{
    private readonly SaveSurveyDesignDtoValidator _validator = new();

    [Fact]
    public void AcceptsADesign_AndNoOverrides()
    {
        IsValid(Design()).Should().BeTrue();
        IsValid(Design() with { Overrides = new Dictionary<string, JsonElement>(), SurveyThemeId = null }).Should().BeTrue();
    }

    [Fact]
    public void NeedsOverridesAndAThankYouPage()
    {
        IsValid(Design() with { Overrides = null }).Should().BeFalse();
        IsValid(Design() with { ThankYou = null }).Should().BeFalse();
    }

    [Fact]
    public void RejectsAnInvalidThemeId()
    {
        IsValid(Design() with { SurveyThemeId = 0 }).Should().BeFalse();
    }

    [Fact]
    public void RejectsEachInvalidOverride_KeyedBySetting()
    {
        var dto = Design() with
        {
            Overrides = new Dictionary<string, JsonElement>
            {
                ["color.primary"] = Value("\"#FFFF00\""),
                ["nope"] = Value("1"),
                ["density"] = Value("\"compact\"")
            }
        };

        _validator.Validate(dto).Errors.Select(e => e.PropertyName).Should().BeEquivalentTo("Overrides.color.primary", "Overrides.nope");
    }

    [Theory]
    [InlineData("", "m", "check")]
    [InlineData("   ", "m", "check")]
    [InlineData("h", "m", "logo")]
    public void RejectsAnIncompleteThankYouPage(string heading, string message, string picture)
    {
        IsValid(Design() with { ThankYou = ThankYou() with { Heading = heading, Message = message, Picture = picture } })
            .Should().BeFalse();
    }

    [Fact]
    public void ThankYouLengths_AreBounded()
    {
        IsValid(Design() with { ThankYou = ThankYou() with { Heading = new string('h', 120), Message = new string('m', 1000) } })
            .Should().BeTrue();
        IsValid(Design() with { ThankYou = ThankYou() with { Heading = new string('h', 121) } }).Should().BeFalse();
        IsValid(Design() with { ThankYou = ThankYou() with { Message = new string('m', 1001) } }).Should().BeFalse();
        IsValid(Design() with { ThankYou = ThankYou() with { Message = string.Empty } }).Should().BeTrue();
    }

    private bool IsValid(SaveSurveyDesignDto dto)
    {
        return _validator.Validate(dto).IsValid;
    }

    private static SaveSurveyDesignDto Design()
    {
        return new SaveSurveyDesignDto
        {
            SurveyThemeId = 4,
            Overrides = new Dictionary<string, JsonElement> { ["color.primary"] = Value("\"#A33A3A\"") },
            ThankYou = ThankYou()
        };
    }

    private static SaveSurveyThankYouDto ThankYou()
    {
        return new SaveSurveyThankYouDto { Heading = "Thank you", Message = "Done.", Picture = "check", ShowClose = true };
    }

    private static JsonElement Value(string json)
    {
        return JsonDocument.Parse(json).RootElement.Clone();
    }
}
