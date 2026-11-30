using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class RegularExpressionTranslationsTests
{
    [Fact]
    public void Parse_ReadsTheLegacyShape()
    {
        var result = RegularExpressionTranslations.Parse("{\"gu\":{\"ValidationMessage\":\"ફક્ત અંકો\"}}");

        result!["gu"].ValidationMessage.Should().Be("ફક્ત અંકો");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("{\"gu\":\"x\"}")]
    [InlineData("{\"gu\":{\"Name\":\"wrong field\"}}")]
    public void Parse_NoUsableTranslations_IsNull(string? stored)
    {
        RegularExpressionTranslations.Parse(stored).Should().BeNull();
    }

    [Fact]
    public void Serialize_RoundTripsAndKeepsTheLegacyShape()
    {
        var json = RegularExpressionTranslations.Serialize(new Dictionary<string, RegularExpressionTranslationDto>
        {
            ["gu"] = new() { ValidationMessage = "a\"b" }
        });

        RegularExpressionTranslations.Parse(json)!["gu"].ValidationMessage.Should().Be("a\"b");
        json.Should().StartWith("{\"gu\":{\"ValidationMessage\":");
    }

    [Fact]
    public void Serialize_NullIsNull_EmptyIsEmptyObject()
    {
        RegularExpressionTranslations.Serialize(null).Should().BeNull();
        RegularExpressionTranslations.Serialize(new Dictionary<string, RegularExpressionTranslationDto>()).Should().Be("{}");
    }

    [Fact]
    public void Validator_RejectsUnsupportedLanguage_AndBlankOrLongMessage()
    {
        var validator = new CreateRegularExpressionDtoValidator();
        CreateRegularExpressionDto Dto(string lang, string message) => new()
        {
            Name = "Digits",
            Pattern = "^[0-9]+$",
            ValidationMessage = "Digits only",
            Translations = new Dictionary<string, RegularExpressionTranslationDto> { [lang] = new() { ValidationMessage = message } }
        };

        validator.Validate(Dto("gu", "ok")).IsValid.Should().BeTrue();
        validator.Validate(Dto("fr", "ok")).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", " ")).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", new string('x', 501))).IsValid.Should().BeFalse();
        new UpdateRegularExpressionDtoValidator().Validate(new UpdateRegularExpressionDto
        {
            Translations = new Dictionary<string, RegularExpressionTranslationDto> { ["gu"] = new() { ValidationMessage = "" } }
        }).IsValid.Should().BeFalse();
    }
}
