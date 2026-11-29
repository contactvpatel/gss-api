using System.Text.Json;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyThemeServiceTests
{
    private const int Department = 30;
    private const int GssTheme = 1;
    private const int BrandTheme = 9;
    private const int OtherDepartmentTheme = 12;

    private readonly Mock<ISurveyThemeRepository> _themes = new();
    private readonly Mock<ISurveyDesignRepository> _designs = new();
    private readonly Mock<IDesignAssetRepository> _assets = new();
    private readonly Dictionary<int, int> _used = [];
    private readonly SurveyThemeService _service;

    private readonly SurveyTheme _brand = new()
    {
        SurveyThemeId = BrandTheme,
        DepartmentId = Department,
        Name = "Brand",
        LockedPathsJson = """["header.logoAssetId"]""",
        Version = 4
    };

    private SurveyTheme? _added;
    private SurveyTheme? _updated;
    private SurveyTheme? _deleted;

    public SurveyThemeServiceTests()
    {
        _themes.Setup(r => r.GetAvailableAsync(new[] { Department, 40 }, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyTheme { SurveyThemeId = GssTheme, Name = "Ocean", TokensJson = """{"color.primary":"#1F5FBF"}""" },
            _brand
        ]);
        _themes.Setup(r => r.GetByIdAsync(GssTheme, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyTheme { SurveyThemeId = GssTheme, Name = "Ocean" });
        _themes.Setup(r => r.GetByIdAsync(BrandTheme, It.IsAny<CancellationToken>())).ReturnsAsync(_brand);
        _themes.Setup(r => r.GetByIdAsync(OtherDepartmentTheme, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyTheme { SurveyThemeId = OtherDepartmentTheme, DepartmentId = 31, Name = "Other" });
        _themes.Setup(r => r.NameExistsAsync(Department, "Taken", It.IsAny<int?>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        _themes.Setup(r => r.AddAsync(It.IsAny<SurveyTheme>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((SurveyTheme theme, CancellationToken _) =>
            {
                theme.SurveyThemeId = 20;
                return _added = theme;
            });
        _themes.Setup(r => r.UpdateAsync(It.IsAny<SurveyTheme>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyTheme theme, CancellationToken _) => _updated = theme)
            .ReturnsAsync(true);
        _themes.Setup(r => r.DeleteAsync(It.IsAny<SurveyTheme>(), It.IsAny<CancellationToken>()))
            .Callback((SurveyTheme theme, CancellationToken _) => _deleted = theme)
            .Returns(Task.CompletedTask);
        _designs.Setup(r => r.CountSurveysByThemeAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) =>
                ids.Where(_used.ContainsKey).ToDictionary(id => id, id => _used[id]));
        _assets.Setup(r => r.FindInDepartmentAsync(It.IsAny<IReadOnlyList<int>>(), Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, int _, CancellationToken _) => [.. ids.Where(id => id < 100)]);

        _service = new SurveyThemeService(
            _themes.Object, _designs.Object, _assets.Object, NullLogger<SurveyThemeService>.Instance);
    }

    [Fact]
    public async Task GetAvailableAsync_StartsWithTheDefault_ThenTheStoredThemesInOrder_CountingUseOfDepartmentThemes()
    {
        _used[BrandTheme] = 3;

        var result = await _service.GetAvailableAsync([Department, 40]);

        result.Select(t => (t.SurveyThemeId, t.Name, t.DepartmentId, t.UsedBySurveys)).Should().Equal(
            ((int?)null, "GSS default", (int?)null, (int?)null), (GssTheme, "Ocean", null, null), (BrandTheme, "Brand", Department, 3));
        result.Should().AllSatisfy(t => t.Tokens.Should().HaveCount(SurveyThemeTokens.Rules.Count));
        result[1].Tokens["color.primary"].GetString().Should().Be("#1F5FBF");
        result[2].LockedPaths.Should().Equal("header.logoAssetId");
        _designs.Verify(r => r.CountSurveysByThemeAsync(new[] { BrandTheme }, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task GetAsync_GssOrOwnTheme_IsFound_AnotherDepartmentsIsNot()
    {
        (await _service.GetAsync(GssTheme, [Department])).Value.UsedBySurveys.Should().BeNull();
        (await _service.GetAsync(BrandTheme, [Department])).Value.UsedBySurveys.Should().Be(0);
        (await _service.GetAsync(OtherDepartmentTheme, [Department])).IsNotFound.Should().BeTrue();
        (await _service.GetAsync(404, [Department])).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task CreateAsync_StoresEveryToken_TheSortedLocks_AndVersionOne()
    {
        var result = await _service.CreateAsync(Save(
            "  Sabha  ", Department, ["font.family", "color.primary"], ("color.primary", "\"#a33a3a\""), ("header.imageAssetId", "7")));

        result.IsSuccess.Should().BeTrue();
        (result.Value.SurveyThemeId, result.Value.Name, result.Value.Version, result.Value.UsedBySurveys)
            .Should().Be(((int?)20, "Sabha", 1, (int?)0));
        (_added!.DepartmentId, _added.Name).Should().Be(((int?)Department, "Sabha"));
        var tokens = SurveyThemeTokens.ParseTheme(_added.TokensJson);
        tokens.Should().HaveCount(SurveyThemeTokens.Rules.Count);
        tokens["color.primary"].GetString().Should().Be("#A33A3A");
        tokens["header.imageAssetId"].GetInt32().Should().Be(7);
        tokens["font.family"].GetString().Should().Be("Inter", "a setting left out takes the default's value");
        _added.LockedPathsJson.Should().Be("""["color.primary","font.family"]""");
    }

    [Fact]
    public async Task CreateAsync_WithoutDepartment_IsFailure()
    {
        (await _service.CreateAsync(Save("Sabha", null, []))).ErrorMessage.Should().Be("Department is required.");
        _added.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_TakenName_IsConflict()
    {
        var result = await _service.CreateAsync(Save("Taken", Department, []));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The department already has a theme named 'Taken'.");
        _added.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_ImageNotInTheDepartment_IsFailure()
    {
        var result = await _service.CreateAsync(Save("Sabha", Department, [], ("header.logoAssetId", "150"), ("header.imageAssetId", "120")));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Images 120, 150 do not exist in the department.");
        _added.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_ReplacesTheTheme_AndRaisesItsVersion()
    {
        var result = await _service.UpdateAsync(BrandTheme, Save("Brand 2", null, [], ("density", "\"compact\"")), [Department]);

        result.IsSuccess.Should().BeTrue();
        (_updated!.Name, _updated.Version, _updated.LockedPathsJson).Should().Be(("Brand 2", 5, "[]"));
        SurveyThemeTokens.ParseTheme(_updated.TokensJson)["density"].GetString().Should().Be("compact");
        _themes.Verify(r => r.NameExistsAsync(Department, "Brand 2", BrandTheme, It.IsAny<CancellationToken>()));
    }

    [Fact]
    public async Task UpdateAsync_ThemeTheCallerCantSee_IsNotFound()
    {
        (await _service.UpdateAsync(OtherDepartmentTheme, Save("x", null, []), [Department])).IsNotFound.Should().BeTrue();
        (await _service.UpdateAsync(404, Save("x", null, []), [Department])).IsNotFound.Should().BeTrue();
        _updated.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_GssTheme_IsConflict()
    {
        var result = await _service.UpdateAsync(GssTheme, Save("x", null, []), [Department]);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("GSS themes can't be changed.");
    }

    [Fact]
    public async Task UpdateAsync_ToAnotherDepartment_IsFailure()
    {
        var result = await _service.UpdateAsync(BrandTheme, Save("Brand", 40, []), [Department, 40]);

        result.ErrorMessage.Should().Be("A theme can't move to another department.");
        _updated.Should().BeNull();
    }

    [Fact]
    public async Task UpdateAsync_DeletedMeanwhile_IsNotFound()
    {
        _themes.Setup(r => r.UpdateAsync(It.IsAny<SurveyTheme>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.UpdateAsync(BrandTheme, Save("Brand", null, []), [Department])).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task DeleteAsync_UnusedTheme_IsDeleted()
    {
        (await _service.DeleteAsync(BrandTheme, [Department])).IsSuccess.Should().BeTrue();
        _deleted.Should().BeSameAs(_brand);
    }

    [Theory]
    [InlineData(1, "The theme is used by 1 survey; give them another theme first.")]
    [InlineData(4, "The theme is used by 4 surveys; give them another theme first.")]
    public async Task DeleteAsync_ThemeSurveysUse_IsConflict(int surveys, string error)
    {
        _used[BrandTheme] = surveys;

        var result = await _service.DeleteAsync(BrandTheme, [Department]);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be(error);
        _deleted.Should().BeNull();
    }

    [Fact]
    public async Task DeleteAsync_GssOrUnseenTheme_IsRejected()
    {
        (await _service.DeleteAsync(GssTheme, [Department])).IsConflict.Should().BeTrue();
        (await _service.DeleteAsync(OtherDepartmentTheme, [Department])).IsNotFound.Should().BeTrue();
        _deleted.Should().BeNull();
    }

    private static SaveSurveyThemeDto Save(
        string name, int? departmentId, IReadOnlyList<string> locks, params (string Path, string Json)[] tokens)
    {
        return new SaveSurveyThemeDto
        {
            Name = name,
            DepartmentId = departmentId,
            LockedPaths = locks,
            Tokens = tokens.ToDictionary(t => t.Path, t => JsonDocument.Parse(t.Json).RootElement.Clone())
        };
    }
}
