using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyTranslationsTests
{
    [Fact]
    public void Parse_ReadsTheLegacyShape()
    {
        var translations = SurveyTranslations.Parse("""{"gu":{"Name":"ચાતુર્માસ","Description":"નિયમ"}}""");

        translations.Should().ContainSingle();
        translations["gu"].Should().Be(new SurveyTranslationDto { Name = "ચાતુર્માસ", Description = "નિયમ" });
    }

    [Fact]
    public void Parse_MissingField_ReadsAsEmpty()
    {
        SurveyTranslations.Parse("""{"gu":{"Name":"n","Description":5}}""")["gu"]
            .Should().Be(new SurveyTranslationDto { Name = "n", Description = string.Empty });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[1]")]
    [InlineData("{}")]
    [InlineData("""{"gu":"text"}""")]
    [InlineData("""{"gu":{}}""")]
    [InlineData("""{"hi":{"Name":"x"}}""")]
    [InlineData("""{"gu":{"Name":"a","Name":"b"}}""")]
    [InlineData("""{"gu":{"Name":"\ud800"}}""")]
    public void Parse_Unreadable_IsEmpty(string? stored)
    {
        SurveyTranslations.Parse(stored).Should().BeEmpty();
    }

    [Fact]
    public void Serialize_WritesTheLegacyShape()
    {
        SurveyTranslations.Serialize(null, Gujarati("n", "d"))
            .Should().Be("""{"gu":{"Name":"n","Description":"d"}}""");
    }

    [Fact]
    public void Serialize_KeepsUnknownContent_AndWritesGujaratiUnescaped()
    {
        const string stored = """{"hi":{"Name":"x"},"gu":{"Name":"old","Extra":1},"v":2}""";

        string json = SurveyTranslations.Serialize(stored, Gujarati("નિયમ", "<b>નોંધ</b>"));

        json.Should().Contain("નિયમ").And.Contain("<b>નોંધ</b>").And.NotContain("old");
        json.Should().Contain("\"hi\"").And.Contain("\"Extra\":1").And.Contain("\"v\":2");
    }

    [Fact]
    public void Serialize_WithoutALanguage_RemovesOnlyThatLanguage()
    {
        var none = new Dictionary<string, SurveyTranslationDto>();

        SurveyTranslations.Serialize("""{"gu":{"Name":"n"}}""", none).Should().Be("{}");
        SurveyTranslations.Serialize(null, none).Should().Be("{}");
        SurveyTranslations.Serialize("""{"gu":{"Name":"n"},"v":2}""", none).Should().Be("""{"v":2}""");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("[1]")]
    [InlineData("""{"v":1,"v":2}""")]
    public void Serialize_OverUnreadableText_StartsAgain(string stored)
    {
        SurveyTranslations.Serialize(stored, Gujarati("n", "d"))
            .Should().Be("""{"gu":{"Name":"n","Description":"d"}}""");
    }

    // Half of a character pair, which nvarchar can store (e.g. text cut in the middle of an emoji). Built at run time:
    // an attribute argument can't carry it.
    public static TheoryData<int> BrokenText => [0, 1, 2, 3];

    [Theory]
    [MemberData(nameof(BrokenText))]
    public void BrokenUnicodeAnywhere_ReadsAsEmpty_AndIsReplacedOnSave(int variant)
    {
        char half = (char)0xD800;
        string stored = variant switch
        {
            0 => $$$"""{"gu":{"Name":"{{{half}}}"}}""",
            1 => $$$"""{"gu":{"Name":"n"},"hi":{"Name":"{{{half}}}"}}""",
            2 => """{"gu":{"Name":"n"},"hi":{"Name":"\ud800"}}""",
            _ => """{"gu":{"Name":"n","Extra":"\ud800"}}"""
        };

        SurveyTranslations.Parse(stored).Should().BeEmpty();
        SurveyTranslations.Serialize(stored, Gujarati("n", "d"))
            .Should().Be("""{"gu":{"Name":"n","Description":"d"}}""");
    }

    private static Dictionary<string, SurveyTranslationDto> Gujarati(string name, string description)
    {
        return new() { ["gu"] = new SurveyTranslationDto { Name = name, Description = description } };
    }
}
