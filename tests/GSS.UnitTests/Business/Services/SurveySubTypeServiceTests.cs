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
public class SurveySubTypeServiceTests
{
    private readonly Mock<ISurveySubTypeRepository> _repository = new();
    private readonly Mock<ISurveyTypeRepository> _types = new();
    private readonly SurveySubTypeService _service;

    public SurveySubTypeServiceTests()
    {
        _service = new SurveySubTypeService(_repository.Object, _types.Object, NullLogger<SurveySubTypeService>.Instance);
        _repository.Setup(r => r.FindActiveSurveyTypeIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyList<int> ids, CancellationToken _) => ids);
        _repository.Setup(r => r.NameExistsAsync(It.IsAny<string>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        _repository.Setup(r => r.UpdateAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _repository.Setup(r => r.AddAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>()))
            .Callback<SurveySubType, CancellationToken>((e, _) => e.SurveySubTypeId = 7)
            .ReturnsAsync((SurveySubType e, CancellationToken _) => e);
    }

    [Fact]
    public async Task CreateAsync_Valid_ReturnsDtoWithTheNewIdentity()
    {
        var result = await _service.CreateAsync(new CreateSurveySubTypeDto { SurveyTypeId = 3, Name = "Pulse", Description = "Short" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SurveySubTypeDto { SurveySubTypeId = 7, SurveyTypeId = 3, Name = "Pulse", Description = "Short" });
        _repository.Verify(r => r.AddAsync(
            It.Is<SurveySubType>(e => e.SurveyTypeId == 3 && e.Name == "Pulse" && !e.IsDeleted), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateAsync_UnknownSurveyType_FailsWithoutWriting()
    {
        _repository.Setup(r => r.FindActiveSurveyTypeIdsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var result = await _service.CreateAsync(new CreateSurveySubTypeDto { SurveyTypeId = 3, Name = "Pulse", Description = "Short" });

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Contain("Survey type 3");
        _repository.Verify(r => r.AddAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateAsync_DuplicateName_IsAConflict()
    {
        _repository.Setup(r => r.NameExistsAsync("Pulse", 3, 0, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.CreateAsync(new CreateSurveySubTypeDto { SurveyTypeId = 3, Name = "Pulse", Description = "Short" });

        result.IsConflict.Should().BeTrue();
        _repository.Verify(r => r.AddAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateBatchAsync_RepeatedNameInTheRequest_IsAConflict()
    {
        var result = await _service.CreateBatchAsync(
        [
            new CreateSurveySubTypeDto { SurveyTypeId = 3, Name = "Pulse", Description = "a" },
            new CreateSurveySubTypeDto { SurveyTypeId = 3, Name = "PULSE", Description = "b" }
        ]);

        result.IsConflict.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_NullName_ChecksTheCurrentNameInTheNewSurveyType_ExcludingItself()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveySubType { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse", Description = "d" });
        _repository.Setup(r => r.NameExistsAsync("Pulse", 4, 5, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var result = await _service.UpdateAsync(5, new UpdateSurveySubTypeDto { SurveyTypeId = 4 });

        result.IsConflict.Should().BeTrue("moving the sub-type to survey type 4 would duplicate a name there");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_NullFields_KeepTheCurrentValues()
    {
        SurveySubType current = new() { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse", Description = "old" };
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(current);

        var result = await _service.UpdateAsync(5, new UpdateSurveySubTypeDto { Description = "new" });

        result.IsSuccess.Should().BeTrue();
        result.Value.Should().Be(new SurveySubTypeDto { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse", Description = "new" });
    }

    [Fact]
    public async Task DeleteAsync_WithActiveSurveys_IsAConflict()
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveySubType { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse" });
        _repository.Setup(r => r.FindIdsWithActiveSurveysAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([5]);

        var result = await _service.DeleteAsync(5);

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Survey Sub Types with active surveys can't be deleted.");
        _repository.Verify(r => r.DeleteAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task GetByDepartmentsAsync_MapsTheRepositoryRows()
    {
        _repository.Setup(r => r.GetByDepartmentsAsync(It.Is<IReadOnlyList<int>>(d => d.SequenceEqual(new[] { 30 })), 3, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SurveySubType { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse", Description = "d" }]);

        var result = await _service.GetByDepartmentsAsync([30], 3);

        result.Should().ContainSingle().Which.Should().Be(new SurveySubTypeDto { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse", Description = "d" });
    }

    [Fact]
    public async Task UpdateAsync_MovingAUsedSubTypeUnderAnotherDepartmentsType_IsAConflict()
    {
        SetupUsedSubType(newTypeDepartment: 40);

        var result = await _service.UpdateAsync(5, new UpdateSurveySubTypeDto { SurveyTypeId = 4 });

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("A Survey Sub Type that surveys use can't move to another Department's Survey Type.");
        _repository.Verify(r => r.UpdateAsync(It.IsAny<SurveySubType>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UpdateAsync_MovingAUsedSubTypeWithinTheDepartment_Succeeds()
    {
        SetupUsedSubType(newTypeDepartment: 30);

        (await _service.UpdateAsync(5, new UpdateSurveySubTypeDto { SurveyTypeId = 4 })).IsSuccess.Should().BeTrue();
    }

    [Fact]
    public async Task UpdateAsync_RenamingAUsedSubType_Succeeds_WithoutReadingSurveys()
    {
        SetupUsedSubType(newTypeDepartment: 40);

        var result = await _service.UpdateAsync(5, new UpdateSurveySubTypeDto { Name = "Renamed", SurveyTypeId = 3 });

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

    private void SetupUsedSubType(int newTypeDepartment)
    {
        _repository.Setup(r => r.GetByIdAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveySubType { SurveySubTypeId = 5, SurveyTypeId = 3, Name = "Pulse" });
        _types.Setup(r => r.GetByIdAsync(4, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SurveyType { SurveyTypeId = 4, DepartmentId = newTypeDepartment });
        _repository.Setup(r => r.GetSurveyUsagesAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([new SurveyUsage { UsedId = 5, SurveyId = 1, SurveyName = "Pulse", DepartmentId = 30 }]);
    }
}
