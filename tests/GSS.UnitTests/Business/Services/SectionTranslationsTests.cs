using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Validators;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SectionTranslationsTests
{
    [Fact]
    public void Parse_ReadsTheLegacyShape()
    {
        var result = SectionTranslations.Parse("{\"gu\":{\"Name\":\"વિભાગ\",\"Description\":\"વર્ણન\"}}");

        result!["gu"].Should().Be(new SectionTranslationDto { Name = "વિભાગ", Description = "વર્ણન" });
    }

    [Theory]
    [InlineData("{\"gu\":{\"Name\":\"વિભાગ\"}}")]
    [InlineData("{\"gu\":{\"Name\":\"વિભાગ\",\"Description\":\"\"}}")]
    [InlineData("{\"gu\":{\"Name\":\"વિભાગ\",\"Description\":null}}")]
    public void Parse_NoDescription_IsNull(string stored)
    {
        SectionTranslations.Parse(stored)!["gu"].Description.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("{\"gu\":\"x\"}")]
    [InlineData("{\"gu\":{\"Description\":\"only\"}}")]
    public void Parse_NoUsableTranslations_IsNull(string? stored)
    {
        SectionTranslations.Parse(stored).Should().BeNull();
    }

    [Fact]
    public void Serialize_RoundTripsAndKeepsTheLegacyShape()
    {
        var json = SectionTranslations.Serialize(new Dictionary<string, SectionTranslationDto>
        {
            ["gu"] = new() { Name = "a\"b", Description = "d" }
        });

        SectionTranslations.Parse(json)!["gu"].Should().Be(new SectionTranslationDto { Name = "a\"b", Description = "d" });
        json.Should().StartWith("{\"gu\":{\"Name\":");
        SectionTranslations.Serialize(new Dictionary<string, SectionTranslationDto> { ["gu"] = new() { Name = "n" } })
            .Should().Be("{\"gu\":{\"Name\":\"n\",\"Description\":\"\"}}", "the legacy editor always wrote both fields");
    }

    [Fact]
    public void Serialize_NullIsNull_EmptyIsEmptyObject()
    {
        SectionTranslations.Serialize(null).Should().BeNull();
        SectionTranslations.Serialize(new Dictionary<string, SectionTranslationDto>()).Should().Be("{}");
    }

    [Fact]
    public void Validator_RejectsUnsupportedLanguage_BlankName_AndLongText()
    {
        var validator = new CreateSectionDtoValidator();
        CreateSectionDto Dto(string lang, string name, string? description = null) => new()
        {
            Name = "s",
            DepartmentId = 1,
            Translations = new Dictionary<string, SectionTranslationDto> { [lang] = new() { Name = name, Description = description } }
        };

        validator.Validate(Dto("gu", "ok")).IsValid.Should().BeTrue();
        validator.Validate(Dto("gu", "ok", "about")).IsValid.Should().BeTrue();
        validator.Validate(Dto("fr", "ok")).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", " ")).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", new string('x', 251))).IsValid.Should().BeFalse();
        validator.Validate(Dto("gu", "ok", new string('x', 1001))).IsValid.Should().BeFalse();
        new UpdateSectionDtoValidator().Validate(new UpdateSectionDto
        {
            Translations = new Dictionary<string, SectionTranslationDto> { ["gu"] = new() { Name = "" } }
        }).IsValid.Should().BeFalse();
    }
}
