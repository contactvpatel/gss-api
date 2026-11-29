using FluentAssertions;
using GSS.Business.Helpers;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.UnitTests.Common;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyThemeServiceTests
{
    [Fact]
    public async Task GetAvailableAsync_StartsWithTheDefault_ThenTheStoredThemesInOrder()
    {
        Mock<ISurveyThemeRepository> themes = new();
        themes.Setup(r => r.GetAvailableAsync(new[] { 30, 40 }, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyTheme { SurveyThemeId = 1, Name = "Ocean", TokensJson = """{"color.primary":"#1F5FBF"}""" },
            new SurveyTheme { SurveyThemeId = 9, DepartmentId = 30, Name = "Brand", LockedPathsJson = """["header.logoAssetId"]""" }
        ]);

        var result = await new SurveyThemeService(themes.Object).GetAvailableAsync([30, 40]);

        result.Select(t => (t.SurveyThemeId, t.Name, t.DepartmentId)).Should().Equal(
            ((int?)null, "GSS default", (int?)null), (1, "Ocean", null), (9, "Brand", 30));
        result.Should().AllSatisfy(t => t.Tokens.Should().HaveCount(SurveyThemeTokens.Rules.Count));
        result[1].Tokens["color.primary"].GetString().Should().Be("#1F5FBF");
        result[2].LockedPaths.Should().Equal("header.logoAssetId");
    }
}
