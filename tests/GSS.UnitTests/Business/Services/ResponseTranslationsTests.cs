using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class ResponseTranslationsTests
{
    [Fact]
    public void Parse_ReadsTheLegacyShape()
    {
        var result = ResponseTranslations.Parse("{\"gu\":{\"Name\":\"નામ\"}}");

        result.Should().ContainKey("gu").WhoseValue.Name.Should().Be("નામ");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("{\"gu\":\"x\"}")]
    public void Parse_NoUsableTranslations_IsNull(string? stored)
    {
        ResponseTranslations.Parse(stored).Should().BeNull();
    }

    [Fact]
    public void Serialize_RoundTripsAndKeepsTheLegacyShape()
    {
        var json = ResponseTranslations.Serialize(new Dictionary<string, ResponseTranslationDto> { ["gu"] = new() { Name = "a\"b" } });

        ResponseTranslations.Parse(json)!["gu"].Name.Should().Be("a\"b");
        json.Should().StartWith("{\"gu\":{\"Name\":");
    }

    [Fact]
    public void Serialize_NullIsNull_EmptyIsEmptyObject()
    {
        ResponseTranslations.Serialize(null).Should().BeNull();
        ResponseTranslations.Serialize(new Dictionary<string, ResponseTranslationDto>()).Should().Be("{}");
    }

    [Fact]
    public void Validator_RejectsUnsupportedLanguageAndBlankOrLongText()
    {
        var validator = new CreateResponseDtoValidator();
        CreateResponseDto Dto(string lang, string name) => new()
        {
            Name = "q",
            DepartmentId = 1,
            Translations = new Dictionary<string, ResponseTranslationDto> { [lang] = new() { Name = name } }
        };

        validator.Validate(Dto("gu", "ok")).IsValid.Should().BeTrue();
        validator.Validate(Dto("fr", "ok")).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", " ")).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", new string('x', 513))).IsValid.Should().BeFalse();
    }
}
