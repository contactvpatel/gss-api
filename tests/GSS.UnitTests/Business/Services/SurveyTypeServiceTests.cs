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
public class SurveyTypeServiceTests
{
    private readonly Mock<ISurveyTypeRepository> _repository = new();
    private readonly SurveyTypeService _service;

    public SurveyTypeServiceTests()
    {
        _service = new SurveyTypeService(_repository.Object, NullLogger<SurveyTypeService>.Instance);
        _repository.Setup(r => r.NameExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<SurveyType>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _repository.Setup(r => r.AddAsync(It.IsAny<SurveyType>(), It.IsAny<CancellationToken>()))
            .Callback<SurveyType, CancellationToken>((e, _) => e.SurveyTypeId = 7)
            .ReturnsAsync((SurveyType e, CancellationToken _) => e);
    }

    [Fact]
    public async Task CreateAsync_Valid_ReturnsDtoWithTheNewIdentity()
    {
        var result = await _service.CreateAsync(new CreateSurveyTypeDto { Name = "Pulse", Description = "Short", DepartmentId = 30 });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SurveyTypeDto { SurveyTypeId = 7, Name = "Pulse", Description = "Short", DepartmentId = 30 });
        _repository.Verify(r => r.AddAsync(
            It.Is<SurveyType>(e => e.DepartmentId == 30 && e.Name == "Pulse" && !e.IsDeleted), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_IsAConflict()
    {
        _repository.Setup(r => r.NameExistsAsync("Pulse", 30, 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateAsync(new CreateSurveyTypeDto { Name = "Pulse", DepartmentId = 30 });

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.AddAsync(It.IsAny<SurveyType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullName_ChecksTheCurrentNameInTheNewDepartment_ExcludingItself()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyType { SurveyTypeId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.NameExistsAsync("Pulse", 31, 5, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.UpdateAsync(5, new UpdateSurveyTypeDto { DepartmentId = 31 });

        result.IsConflict.Should().BeTrue("moving the survey type to department 31 would duplicate a name there");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<SurveyType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullFields_KeepTheCurrentValues()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyType { SurveyTypeId = 5, DepartmentId = 30, Name = "Pulse", Description = "old" });

        var result = await _service.UpdateAsync(5, new UpdateSurveyTypeDto { Description = "new" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SurveyTypeDto { SurveyTypeId = 5, DepartmentId = 30, Name = "Pulse", Description = "new" });
    }

    [Fact]
    public async Task UpdateAsync_MovingATypeSurveysUse_IsAConflict()
    {
        SetupUsedType(surveyDepartment: 30);

        var result = await _service.UpdateAsync(5, new UpdateSurveyTypeDto { DepartmentId = 40 });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The Department of a Survey Type that surveys use can't be changed.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<SurveyType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_MovingAUsedTypeToItsSurveysDepartment_Succeeds()
    {
        // Legacy data can hold a type in another department than its surveys: moving it to theirs repairs it.
        SetupUsedType(surveyDepartment: 40);

        (await _service.UpdateAsync(5, new UpdateSurveyTypeDto { DepartmentId = 40 })).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_RenamingAUsedType_Succeeds_WithoutReadingSurveys()
    {
        SetupUsedType(surveyDepartment: 30);

        var result = await _service.UpdateAsync(5, new UpdateSurveyTypeDto { Name = "Renamed", DepartmentId = 30 });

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

    private void SetupUsedType(int surveyDepartment)
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyType { SurveyTypeId = 5, Name = "Pulse", DepartmentId = 30 });
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SurveyUsage { UsedId = 5, SurveyId = 1, SurveyName = "Pulse", DepartmentId = surveyDepartment }]);
    }

    [Fact]
    public async Task DeleteAsync_WithActiveSubTypes_IsAConflict()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyType { SurveyTypeId = 5, DepartmentId = 30, Name = "Pulse" });
        _repository.Setup(r => r.FindIdsWithActiveSubTypesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.DeleteAsync(It.IsAny<SurveyType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByDepartmentsAsync_MapsTheRepositoryRows()
    {
        _repository.Setup(r => r.GetByDepartmentsAsync(It.Is<IReadOnlyList<int>>(d => d.SequenceEqual(new[] { 30 })), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SurveyType { SurveyTypeId = 5, DepartmentId = 30, Name = "Pulse", Description = "d" }]);

        var result = await _service.GetByDepartmentsAsync([30]);

        result.Should().ContainSingle().Which.Should().Be(new SurveyTypeDto { SurveyTypeId = 5, DepartmentId = 30, Name = "Pulse", Description = "d" });
    }
}
