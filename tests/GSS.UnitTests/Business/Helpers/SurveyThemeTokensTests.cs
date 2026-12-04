using System.Text.Json;
using FluentAssertions;
using GSS.Business.Helpers;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyThemeTokensTests
{
    [Fact]
    public void Defaults_HaveEveryToken_EachOneValid()
    {
        SurveyThemeTokens.Defaults.Keys.Should().BeEquivalentTo(SurveyThemeTokens.Rules.Keys);
        SurveyThemeTokens.Defaults.Select(t => SurveyThemeTokens.Check(t.Key, t.Value)).Should().AllSatisfy(e => e.Should().BeNull());
    }

    [Theory]
    [InlineData("color.primary", "\"#A33A3A\"")]
    [InlineData("color.primary", "\"#a33a3a\"")]
    [InlineData("background.color", "\"#FFFFFF\"")]
    [InlineData("header.layout", "\"cover\"")]
    [InlineData("header.logoPosition", "\"beside\"")]
    [InlineData("font.family", "\"Noto Serif\"")]
    [InlineData("font.size.heading", "40")]
    [InlineData("card.radius", "0")]
    [InlineData("progressBar", "true")]
    [InlineData("header.imageAssetId", "null")]
    [InlineData("header.imageAssetId", "41")]
    public void Check_AcceptsValidValues(string path, string json)
    {
        SurveyThemeTokens.Check(path, Value(json)).Should().BeNull();
    }

    [Theory]
    [InlineData("color.primary", "\"A33A3A\"", "'color.primary' must be a colour like #A33A3A.")]
    [InlineData("color.primary", "\"#A33A3\"", "'color.primary' must be a colour like #A33A3A.")]
    [InlineData("color.primary", "\"#GGGGGG\"", "'color.primary' must be a colour like #A33A3A.")]
    [InlineData("color.primary", "12", "'color.primary' must be a colour like #A33A3A.")]
    [InlineData("header.layout", "\"Cover\"", "'header.layout' must be one of: banner, cover, plain.")]
    [InlineData("header.logoPosition", "\"left\"", "'header.logoPosition' must be one of: above, beside, right.")]
    [InlineData("font.family", "\"Comic Sans\"", "'font.family' must be one of: Inter, Ovo, Noto Serif, Mukta.")]
    [InlineData("font.size.heading", "41", "'font.size.heading' must be a whole number from 20 to 40.")]
    [InlineData("font.size.heading", "28.5", "'font.size.heading' must be a whole number from 20 to 40.")]
    [InlineData("progressBar", "\"true\"", "'progressBar' must be true or false.")]
    [InlineData("header.imageAssetId", "0", "'header.imageAssetId' must be an uploaded image's ID, or null for none.")]
    [InlineData("header.logoAssetId", "\"41\"", "'header.logoAssetId' must be an uploaded image's ID, or null for none.")]
    [InlineData("background.imageAssetId", "4.5", "'background.imageAssetId' must be an uploaded image's ID, or null for none.")]
    [InlineData("color.text", "\"#000000\"", "'color.text' is not a design setting.")]
    public void Check_RejectsInvalidValues_NamingTheSetting(string path, string json, string error)
    {
        SurveyThemeTokens.Check(path, Value(json)).Should().Be(error);
    }

    [Theory]
    [InlineData("#767676", true)]
    [InlineData("#777777", false)]
    [InlineData("#FFFF00", false)]
    public void Check_PrimaryColour_NeedsContrastWithWhite(string hex, bool valid)
    {
        SurveyThemeTokens.Check("color.primary", Value($"\"{hex}\"")).Should().Be(valid
            ? null
            : "'color.primary' is too light: white text on it must have a contrast of at least 4.5:1.");
    }

    [Fact]
    public void Check_BackgroundColour_NeedsNoContrast()
    {
        SurveyThemeTokens.Check("background.color", Value("\"#FFFF00\"")).Should().BeNull();
    }

    [Fact]
    public void AssetIds_AreTheReferencedImages_EachOnce()
    {
        Dictionary<string, JsonElement> tokens = new()
        {
            ["header.imageAssetId"] = Value("7"),
            ["header.logoAssetId"] = Value("3"),
            ["background.imageAssetId"] = Value("7"),
            ["card.radius"] = Value("8")
        };

        SurveyThemeTokens.AssetIds(tokens).Should().Equal(3, 7);
        SurveyThemeTokens.AssetIds(new Dictionary<string, JsonElement> { ["header.logoAssetId"] = Value("null") }).Should().BeEmpty();
    }

    [Theory]
    [InlineData("#FFFFFF", 1.0)]
    [InlineData("#000000", 21.0)]
    [InlineData("#767676", 4.54)]
    public void ContrastWithWhite_FollowsWcag(string hex, double ratio)
    {
        SurveyThemeTokens.ContrastWithWhite(hex).Should().BeApproximately(ratio, 0.01);
    }

    [Fact]
    public void Normalize_UpperCasesColours_Only()
    {
        SurveyThemeTokens.Normalize("color.primary", Value("\"#a33a3a\"")).GetString().Should().Be("#A33A3A");
        SurveyThemeTokens.Normalize("header.layout", Value("\"cover\"")).GetString().Should().Be("cover");
    }

    [Fact]
    public void ParseTheme_FillsMissingAndInvalidTokens_FromTheDefaults()
    {
        var tokens = SurveyThemeTokens.ParseTheme("""{"color.primary":"#1f5fbf","card.radius":99,"unknown":1}""");

        tokens.Keys.Should().BeEquivalentTo(SurveyThemeTokens.Rules.Keys);
        tokens["color.primary"].GetString().Should().Be("#1F5FBF");
        tokens["card.radius"].GetInt32().Should().Be(8);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("""{"color.primary":"#1F5FBF","color.primary":"#000000"}""")]
    public void ParseOverrides_UnreadableJson_IsEmpty(string? json)
    {
        SurveyThemeTokens.ParseOverrides(json).Should().BeEmpty();
    }

    [Fact]
    public void ParseOverrides_KeepsValidTokens_IncludingNull()
    {
        var tokens = SurveyThemeTokens.ParseOverrides("""{"header.logoAssetId":null,"density":"loose","choices":"chips"}""");

        tokens.Keys.Should().BeEquivalentTo("header.logoAssetId", "choices");
        tokens["header.logoAssetId"].ValueKind.Should().Be(JsonValueKind.Null);
    }

    [Fact]
    public void ParseLocks_KeepsKnownPathsOnce()
    {
        SurveyThemeTokens.ParseLocks("""["color.primary","nope",3,"color.primary","header.logoAssetId"]""")
            .Should().Equal("color.primary", "header.logoAssetId");
        SurveyThemeTokens.ParseLocks("{}").Should().BeEmpty();
    }

    [Fact]
    public void Serialize_OrdersPaths_SoEqualMapsStoreEqualText()
    {
        var tokens = new Dictionary<string, JsonElement> { ["density"] = Value("\"compact\""), ["choices"] = Value("\"chips\"") };

        SurveyThemeTokens.Serialize(tokens).Should().Be("""{"choices":"chips","density":"compact"}""");
        SurveyThemeTokens.ParseOverrides(SurveyThemeTokens.Serialize(tokens)).Should().HaveCount(2);
    }

    private static JsonElement Value(string json)
    {
        return JsonDocument.Parse(json).RootElement.Clone();
    }
}
