using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SectionServiceTests
{
    private readonly Mock<ISectionRepository> _repository = new();
    private readonly SectionService _service;

    public SectionServiceTests()
    {
        _service = new SectionService(_repository.Object, NullLogger<SectionService>.Instance);
        _repository.Setup(r => r.NameExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<Section>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.AddAsync(It.IsAny<Section>(), It.IsAny<CancellationToken>()))
            .Callback<Section, CancellationToken>((e, _) => e.SectionId = 7)
            .ReturnsAsync((Section e, CancellationToken _) => e);
    }

    [Fact]
    public async Task CreateAsync_Valid_ReturnsDtoWithTheNewIdentity()
    {
        var result = await _service.CreateAsync(new CreateSectionDto { Name = "Pulse", Description = "Short", DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SectionDto { SectionId = 7, Name = "Pulse", Description = "Short", DepartmentId = 30 });
        _repository.Verify(r => r.AddAsync(
            It.Is<Section>(e => e.DepartmentId == 30 && e.Name == "Pulse" && !e.IsDeleted), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_WithTranslations_StoresTheLegacyJson()
    {
        var result = await _service.CreateAsync(new CreateSectionDto
        {
            Name = "Venue",
            DepartmentId = 30,
            Translations = new Dictionary<string, SectionTranslationDto> { ["gu"] = new() { Name = "સ્થળ", Description = "વિગત" } }
        });

        result.Value!.Translations!["gu"].Should().Be(new SectionTranslationDto { Name = "સ્થળ", Description = "વિગત" });
        _repository.Verify(r => r.AddAsync(
            It.Is<Section>(e => e.LanguageMetadata!.StartsWith("{\"gu\":{\"Name\"", StringComparison.Ordinal)), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateAsync_NullTranslationsKeepThem_EmptyOnesClearThem()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(() => new Section
        {
            SectionId = 5,
            DepartmentId = 30,
            Name = "Venue",
            LanguageMetadata = "{\"gu\":{\"Name\":\"x\",\"Description\":\"\"}}"
        });

        var kept = await _service.UpdateAsync(5, new UpdateSectionDto { Name = "Venue 2" });
        kept.Value!.Translations!["gu"].Name.Should().Be("x");

        var cleared = await _service.UpdateAsync(5, new UpdateSectionDto { Translations = new Dictionary<string, SectionTranslationDto>() });
        cleared.Value!.Translations.Should().BeNull();
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_IsAConflict()
    {
        _repository.Setup(r => r.NameExistsAsync("Pulse", 30, 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateAsync(new CreateSectionDto { Name = "Pulse", DepartmentId = 30 });

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.AddAsync(It.IsAny<Section>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullName_ChecksTheCurrentNameInTheNewDepartment_ExcludingItself()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Section { SectionId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.NameExistsAsync("Pulse", 31, 5, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.UpdateAsync(5, new UpdateSectionDto { DepartmentId = 31 });

        result.IsConflict.Should().BeTrue("moving the section to department 31 would duplicate a name there");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Section>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullFields_KeepTheCurrentValues()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Section { SectionId = 5, DepartmentId = 30, Name = "Pulse", Description = "old" });

        var result = await _service.UpdateAsync(5, new UpdateSectionDto { Description = "new" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SectionDto { SectionId = 5, DepartmentId = 30, Name = "Pulse", Description = "new" });
    }

    [Fact]
    public async Task DeleteAsync_WithActiveSurveyTemplates_IsAConflict()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Section { SectionId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.FindIdsWithActiveSurveyTemplatesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.DeleteAsync(It.IsAny<Section>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByDepartmentsAsync_MapsTheRepositoryRows()
    {
        _repository.Setup(r => r.GetByDepartmentsAsync(It.Is<IReadOnlyList<int>>(d => d.SequenceEqual(new[] { 30 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new Section { SectionId = 5, DepartmentId = 30, Name = "Pulse", Description = "d" }]);

        var result = await _service.GetByDepartmentsAsync([30]);

        result.Should().ContainSingle().Which.Should().Be(new SectionDto { SectionId = 5, DepartmentId = 30, Name = "Pulse", Description = "d" });
    }

    [Fact]
    public async Task UpdateAsync_MovingASectionSurveysUse_IsAConflict()
    {
        SetupUsedSection();

        var result = await _service.UpdateAsync(5, new UpdateSectionDto { DepartmentId = 40 });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The Department of a Section that surveys use can't be changed.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<Section>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_RenamingAUsedSection_Succeeds_WithoutReadingSurveys()
    {
        SetupUsedSection();

        var result = await _service.UpdateAsync(5, new UpdateSectionDto { Name = "Renamed", DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        _repository.Verify(
            r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetSurveysAsync_NamesTheCallersSurveys_AndCountsTheRest()
    {
        _repository.Setup(r => r.GetSurveyUsagesAsync(new[] { 5 }, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyUsage { UsedId = 5, SurveyId = 1, SurveyName = "Pulse", DepartmentId = 30, IsActive = true },
            new SurveyUsage { UsedId = 5, SurveyId = 2, SurveyName = "Other", DepartmentId = 99 }
        ]);

        var surveys = await _service.GetSurveysAsync(5, [30]);

        surveys.Surveys.Should().Equal(new UsingSurveyDto { SurveyId = 1, Name = "Pulse", IsActive = true });
        surveys.OtherSurveyCount.Should().Be(1);
    }

    private void SetupUsedSection()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Section { SectionId = 5, Name = "Pulse", DepartmentId = 30 });
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SurveyUsage { UsedId = 5, SurveyId = 1, SurveyName = "Pulse", DepartmentId = 30 }]);
    }
}
