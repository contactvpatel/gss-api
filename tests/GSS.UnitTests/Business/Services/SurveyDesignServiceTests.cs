using System.Text.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyDesignServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;
    private const int DepartmentTheme = 4;
    private const int OtherDepartmentTheme = 6;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyThemeRepository> _themes = new();
    private readonly Mock<ISurveyDesignRepository> _designs = new();
    private readonly Mock<IDesignAssetRepository> _assets = new();
    private readonly List<string> _calls = [];
    private readonly SurveyDesignService _service;

    private readonly SurveyTheme _departmentTheme = new()
    {
        SurveyThemeId = DepartmentTheme,
        DepartmentId = Department,
        Name = "Department brand",
        TokensJson = """{"color.primary":"#A33A3A","font.family":"Ovo"}""",
        LockedPathsJson = """["color.primary"]""",
        Version = 3
    };

    private SurveyDesign? _stored;
    private SurveyDesign? _added;
    private SurveyDesign? _updated;

    public SurveyDesignServiceTests()
    {
        var survey = new Survey { SurveyId = SurveyId, DepartmentId = Department };
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(survey);
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("lock"))
            .ReturnsAsync(true);
        _themes.Setup(r => r.GetByIdAsync(DepartmentTheme, It.IsAny<CancellationToken>())).ReturnsAsync(_departmentTheme);
        _themes.Setup(r => r.GetByIdAsync(OtherDepartmentTheme, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyTheme { SurveyThemeId = OtherDepartmentTheme, DepartmentId = 31, Name = "Other" });
        _designs.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("read design"))
            .ReturnsAsync(() => _stored);
        _designs.Setup(r => r.AddAsync(It.IsAny<SurveyDesign>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyDesign design, CancellationToken _) => _added = design);
        _designs.Setup(r => r.UpdateAsync(It.IsAny<SurveyDesign>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyDesign design, CancellationToken _) => _updated = design)
            .ReturnsAsync(true);

        _assets.Setup(r => r.FindInDepartmentAsync(It.IsAny<IReadOnlyList<int>>(), Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, int _, CancellationToken _) => [.. ids.Where(id => id < 100)]);

        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyDesignService(
            _surveys.Object, _themes.Object, _designs.Object, _assets.Object, unitOfWork.Object, NullLogger<SurveyDesignService>.Instance);
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.SaveAsync(404, Save())).IsNotFound.Should().BeTrue();
        _designs.Verify(r => r.AddAsync(It.IsAny<SurveyDesign>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetAsync_NeverSaved_IsTheDefaultDesign()
    {
        var design = (await _service.GetAsync(SurveyId)).Value;

        design.IsSaved.Should().BeFalse();
        design.Theme.SurveyThemeId.Should().BeNull();
        design.Theme.Name.Should().Be("GSS default");
        design.Theme.Tokens.Should().BeEquivalentTo(SurveyThemeTokens.Defaults);
        design.Overrides.Should().BeEmpty();
        design.ThankYou.Should().Be(SurveyThankYou.Default);
    }

    [Fact]
    public async Task GetAsync_Saved_HasTheThemeWithEveryToken_TheOverridesAndThePage()
    {
        _stored = new SurveyDesign
        {
            SurveyId = SurveyId,
            SurveyThemeId = DepartmentTheme,
            OverridesJson = """{"density":"compact"}""",
            ThankYouJson = """{"heading":"Thanks","message":"Line 1\nLine 2","picture":"none","showClose":false,"translations":{}}"""
        };

        var design = (await _service.GetAsync(SurveyId)).Value;

        design.IsSaved.Should().BeTrue();
        (design.Theme.SurveyThemeId, design.Theme.Name, design.Theme.Version).Should().Be((DepartmentTheme, "Department brand", 3));
        design.Theme.Tokens.Should().HaveCount(SurveyThemeTokens.Rules.Count);
        design.Theme.Tokens["font.family"].GetString().Should().Be("Ovo");
        design.Theme.LockedPaths.Should().Equal("color.primary");
        design.Overrides.Should().ContainSingle().Which.Value.GetString().Should().Be("compact");
        (design.ThankYou.Heading, design.ThankYou.Message, design.ThankYou.Picture, design.ThankYou.ShowClose)
            .Should().Be(("Thanks", "Line 1\nLine 2", "none", false));
    }

    [Fact]
    public async Task GetAsync_ThemeDeletedSince_FallsBackToTheDefaultTheme_KeepingTheOverrides()
    {
        _stored = new SurveyDesign { SurveyId = SurveyId, SurveyThemeId = 77, OverridesJson = """{"choices":"chips"}""" };

        var design = (await _service.GetAsync(SurveyId)).Value;

        design.Theme.SurveyThemeId.Should().BeNull();
        design.Overrides.Keys.Should().Equal("choices");
        design.ThankYou.Should().Be(SurveyThankYou.Default);
    }

    [Fact]
    public async Task SaveAsync_FirstSave_AddsTheDesign_AfterLockingTheSurvey()
    {
        var result = await _service.SaveAsync(SurveyId, Save(themeId: DepartmentTheme, ("density", "\"compact\"")));

        result.IsSuccess.Should().BeTrue();
        _calls.Should().StartWith("lock");
        _added.Should().NotBeNull();
        (_added!.SurveyId, _added.SurveyThemeId, _added.OverridesJson).Should().Be((SurveyId, DepartmentTheme, """{"density":"compact"}"""));
        SurveyThankYou.Parse(_added.ThankYouJson).Heading.Should().Be("Thanks");
    }

    [Fact]
    public async Task SaveAsync_Again_UpdatesTheSameRow()
    {
        _stored = new SurveyDesign { SurveyDesignId = 12, SurveyId = SurveyId, SurveyThemeId = DepartmentTheme };

        (await _service.SaveAsync(SurveyId, Save(themeId: null))).IsSuccess.Should().BeTrue();

        _added.Should().BeNull();
        (_updated!.SurveyDesignId, _updated.SurveyThemeId).Should().Be((12, (int?)null));
    }

    [Fact]
    public async Task SaveAsync_KeepsTheThankYouTranslations_TheLanguagesStepSets()
    {
        _stored = new SurveyDesign
        {
            SurveyDesignId = 12,
            SurveyId = SurveyId,
            ThankYouJson = """{"heading":"Old","message":"","picture":"none","showClose":false,"translations":{"gu":{"heading":"આભાર","message":"સંદેશ"}}}"""
        };

        await _service.SaveAsync(SurveyId, Save(themeId: null));

        var page = SurveyThankYou.Parse(_updated!.ThankYouJson);
        (page.Heading, page.Picture, page.ShowClose).Should().Be(("Thanks", "check", true));
        page.Translations.Should().ContainSingle().Which.Value.Should().Be(new SurveyThankYouTranslationDto { Heading = "આભાર", Message = "સંદેશ" });
    }

    [Fact]
    public async Task SaveAsync_FirstSave_HasNoTranslations()
    {
        await _service.SaveAsync(SurveyId, Save(themeId: null));

        SurveyThankYou.Parse(_added!.ThankYouJson).Translations.Should().BeEmpty();
    }

    [Fact]
    public async Task SaveAsync_DropsOverridesEqualToTheTheme_AndStoresColoursUpperCase()
    {
        await _service.SaveAsync(
            SurveyId,
            Save(themeId: DepartmentTheme, ("font.family", "\"Ovo\""), ("background.color", "\"#ffffff\""), ("card.radius", "8")));

        _added!.OverridesJson.Should().Be("""{"background.color":"#FFFFFF"}""");
    }

    [Fact]
    public async Task SaveAsync_LockedSetting_IsConflict_WritingNothing()
    {
        var result = await _service.SaveAsync(SurveyId, Save(themeId: DepartmentTheme, ("color.primary", "\"#1F5FBF\"")));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The theme locks these settings: color.primary.");
        _added.Should().BeNull();
    }

    [Fact]
    public async Task SaveAsync_LockedSettingOfAnotherTheme_IsFine()
    {
        (await _service.SaveAsync(SurveyId, Save(themeId: null, ("color.primary", "\"#1F5FBF\"")))).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(77, "Theme 77 does not exist.")]
    [InlineData(OtherDepartmentTheme, "Theme 6 belongs to another department.")]
    public async Task SaveAsync_ThemeTheSurveyCantUse_IsFailure(int themeId, string error)
    {
        var result = await _service.SaveAsync(SurveyId, Save(themeId: themeId));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be(error);
        _added.Should().BeNull();
    }

    [Fact]
    public async Task SaveAsync_ImageOfTheDepartment_IsStored()
    {
        (await _service.SaveAsync(SurveyId, Save(themeId: null, ("header.imageAssetId", "12")))).IsSuccess.Should().BeTrue();

        _added!.OverridesJson.Should().Be("""{"header.imageAssetId":12}""");
    }

    [Fact]
    public async Task SaveAsync_ImageNotInTheDepartment_IsFailure_WritingNothing()
    {
        var result = await _service.SaveAsync(
            SurveyId, Save(themeId: null, ("header.imageAssetId", "12"), ("header.logoAssetId", "140")));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Image 140 does not exist in the department.");
        _added.Should().BeNull();
    }

    private static SaveSurveyDesignDto Save(int? themeId = null, params (string Path, string Json)[] overrides)
    {
        return new SaveSurveyDesignDto
        {
            SurveyThemeId = themeId,
            Overrides = overrides.ToDictionary(o => o.Path, o => JsonDocument.Parse(o.Json).RootElement.Clone()),
            ThankYou = new SaveSurveyThankYouDto { Heading = "Thanks", Message = string.Empty, Picture = "check", ShowClose = true }
        };
    }
}
