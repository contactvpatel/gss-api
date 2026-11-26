using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Services;
using GSS.Business.Services.Interfaces;
using GSS.Core.Entities;
using GSS.Core.Interfaces;
using GSS.Core.Interfaces.Base;
using GSS.Core.Models;
using GSS.UnitTests.Common;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace GSS.UnitTests.Business.Services;

[Trait("Category", TestCategories.Unit)]
public class SurveyScheduleServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;
    private const int Division = 5;
    private const int Event = 1;
    private const int Report = 2;
    private const int Monthly = 51;
    private const int Weekly = 53;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyScheduleRepository> _schedules = new();
    private readonly Mock<ISurveyEntityRepository> _coverage = new();
    private readonly Mock<IMisService> _mis = new();
    private readonly Survey _survey = new() { SurveyId = SurveyId, DepartmentId = Department, SurveyAssignmentTypeId = Report };
    private readonly List<SurveySchedule> _stored = [];
    private readonly List<SurveyEntity> _rows = [];
    private readonly SurveyScheduleService _service;

    public SurveyScheduleServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyCode { GroupName = "SurveyAssignmentTypeId", CodeId = Event, Name = "Event" },
            new SurveyCode { GroupName = "SurveyAssignmentTypeId", CodeId = Report, Name = "Karyakar Report" },
            new SurveyCode { GroupName = "SurveyFrequencyTypeId", CodeId = Monthly, Name = "Monthly" },
            new SurveyCode { GroupName = "SurveyFrequencyTypeId", CodeId = Weekly, Name = "Weekly" }
        ]);
        _schedules.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _stored);
        _schedules.Setup(r => r.UpdateAsync(It.IsAny<SurveySchedule>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _coverage.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _rows);
        _mis.Setup(s => s.GetDepartmentByIdAsync(Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentDto { DepartmentId = Department, DivisionId = Division, DepartmentName = "d", DepartmentCode = "D" });
        _mis.Setup(s => s.GetGeoLevelsAsync(Division, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Level(1, "Division"), Level(2, "Region"), Level(3, "Center")]);
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyScheduleService(
            _surveys.Object, _schedules.Object, _coverage.Object, _mis.Object, unitOfWork.Object,
            NullLogger<SurveyScheduleService>.Instance);
    }

    [Fact]
    public async Task GetAsync_NoSchedule_ReturnsNullWithLevels()
    {
        var step = (await _service.GetAsync(SurveyId)).Value;

        step.Schedule.Should().BeNull();
        step.GeoLevels.Select(l => l.GeoLevelId).Should().Equal(2, 3);
    }

    [Fact]
    public async Task GetAsync_UnknownDepartment_HasNoLevels()
    {
        _survey.DepartmentId = 99;

        var step = (await _service.GetAsync(SurveyId)).Value;

        step.GeoLevels.Should().BeEmpty();
    }

    [Fact]
    public async Task GetAsync_TwoSchedules_ReturnsLowestId()
    {
        _stored.AddRange([Stored(7), Stored(9, frequency: Weekly)]);

        var schedule = (await _service.GetAsync(SurveyId)).Value.Schedule;

        schedule.Should().BeEquivalentTo(new SurveyScheduleDto
        {
            SurveyScheduleId = 7,
            GeoLevelId = 2,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            SurveyFrequencyTypeId = Monthly,
            AllowOnDemandSurveyCreation = false
        });
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.SaveAsync(404, Request())).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_DeletedBeforeTheLock_IsNotFound()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.SaveAsync(SurveyId, Request())).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_CallsMisBeforeLocking()
    {
        List<string> calls = [];
        _mis.Setup(s => s.GetGeoLevelsAsync(Division, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("mis")).ReturnsAsync([Level(2, "Region")]);
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);

        await _service.SaveAsync(SurveyId, Request());

        calls.Should().Equal("mis", "lock");
    }

    [Fact]
    public async Task SaveAsync_New_Inserts()
    {
        var result = await _service.SaveAsync(SurveyId, Request(onDemand: true));

        result.Value.Should().Be(SurveyId);
        _schedules.Verify(r => r.AddAsync(
            It.Is<SurveySchedule>(s => s.SurveyId == SurveyId && s.GeoLevelId == 2
                && s.StartDate == new DateTime(2026, 1, 1) && s.EndDate == new DateTime(2026, 12, 31)
                && s.SurveyFrequencyTypeId == Monthly && s.AllowOnDemandSurveyCreation),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_Changed_UpdatesKeptRow()
    {
        _stored.Add(Stored(7));

        var result = await _service.SaveAsync(SurveyId, Request(frequency: Weekly));

        result.IsSuccess.Should().BeTrue();
        _schedules.Verify(r => r.UpdateAsync(
            It.Is<SurveySchedule>(s => s.SurveyScheduleId == 7 && s.SurveyFrequencyTypeId == Weekly),
            It.IsAny<CancellationToken>()), Times.Once);
        _schedules.Verify(r => r.AddAsync(It.IsAny<SurveySchedule>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_Unchanged_WritesNothing()
    {
        _stored.Add(Stored(7));

        (await _service.SaveAsync(SurveyId, Request())).IsSuccess.Should().BeTrue();

        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_Extras_AreDeleted()
    {
        _stored.AddRange([Stored(7), Stored(9), Stored(11)]);

        (await _service.SaveAsync(SurveyId, Request())).IsSuccess.Should().BeTrue();

        _schedules.Verify(r => r.DeleteRangeAsync(
            It.Is<IReadOnlyList<SurveySchedule>>(rows => rows.Select(x => x.Id).SequenceEqual(new[] { 9, 11 })),
            It.IsAny<CancellationToken>()), Times.Once);
        _schedules.Verify(r => r.UpdateAsync(It.IsAny<SurveySchedule>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task SaveAsync_RowDeletedMeanwhile_IsNotFound()
    {
        _stored.Add(Stored(7));
        _schedules.Setup(r => r.UpdateAsync(It.IsAny<SurveySchedule>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.SaveAsync(SurveyId, Request(frequency: Weekly))).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task SaveAsync_LegacyLevel_DatesChanged_Succeeds()
    {
        _stored.Add(Stored(7, geoLevel: 1));
        _rows.Add(new SurveyEntity { SurveyEntityId = 1 });

        var result = await _service.SaveAsync(SurveyId, Request(geoLevel: 1) with { EndDate = new DateOnly(2027, 1, 31) });

        result.IsSuccess.Should().BeTrue();
        _schedules.Verify(r => r.UpdateAsync(
            It.Is<SurveySchedule>(s => s.GeoLevelId == 1 && s.EndDate == new DateTime(2027, 1, 31)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_LegacyFrequency_Unchanged_Succeeds()
    {
        _stored.Add(Stored(7, frequency: 999));

        (await _service.SaveAsync(SurveyId, Request(frequency: 999, onDemand: true))).IsSuccess.Should().BeTrue();
    }

    [Theory]
    [InlineData(2, 999, "Frequency 999 does not exist.")]
    [InlineData(1, Monthly, "Geo level 1 cannot be used for a schedule.")]
    [InlineData(99, Monthly, "Geo level 99 cannot be used for a schedule.")]
    public async Task SaveAsync_BadFrequency_Or_BadLevel_Fails(int geoLevel, int frequency, string message)
    {
        _stored.Add(Stored(7, geoLevel: 3, frequency: Weekly));

        var result = await _service.SaveAsync(SurveyId, Request(geoLevel, frequency));

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be(message);
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_UnknownDepartment_Fails()
    {
        _survey.DepartmentId = 99;

        var result = await _service.SaveAsync(SurveyId, Request());

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("The survey's department is not known to MIS.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_LevelChangeWithCoverage_IsConflict()
    {
        _stored.Add(Stored(7));
        _rows.Add(new SurveyEntity { SurveyEntityId = 1 });

        var result = await _service.SaveAsync(SurveyId, Request(geoLevel: 3));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Remove the survey's coverage before changing the geo level.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_LevelChangeWithoutCoverage_Succeeds()
    {
        _stored.Add(Stored(7));

        (await _service.SaveAsync(SurveyId, Request(geoLevel: 3))).IsSuccess.Should().BeTrue();

        _schedules.Verify(r => r.UpdateAsync(
            It.Is<SurveySchedule>(s => s.GeoLevelId == 3), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task SaveAsync_NotKaryakar_IsConflict()
    {
        _survey.SurveyAssignmentTypeId = Event;

        var result = await _service.SaveAsync(SurveyId, Request());

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Only a Karyakar Report survey has this step.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task SaveAsync_DepartmentChanged_IsConflict()
    {
        _surveys.SetupSequence(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_survey)
            .ReturnsAsync(new Survey { SurveyId = SurveyId, DepartmentId = 31, SurveyAssignmentTypeId = Report });

        var result = await _service.SaveAsync(SurveyId, Request());

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The survey changed meanwhile. Try again.");
        VerifyNoWrite();
    }

    private static MisGeoLevelDto Level(int id, string name)
    {
        return new MisGeoLevelDto { DivisionId = Division, GeoLevelId = id, Name = name };
    }

    private static SurveySchedule Stored(int id, int geoLevel = 2, int frequency = Monthly)
    {
        return new SurveySchedule
        {
            SurveyScheduleId = id,
            SurveyId = SurveyId,
            GeoLevelId = geoLevel,
            StartDate = new DateTime(2026, 1, 1),
            EndDate = new DateTime(2026, 12, 31),
            SurveyFrequencyTypeId = frequency
        };
    }

    private static SaveSurveyScheduleDto Request(int geoLevel = 2, int frequency = Monthly, bool onDemand = false)
    {
        return new SaveSurveyScheduleDto
        {
            GeoLevelId = geoLevel,
            StartDate = new DateOnly(2026, 1, 1),
            EndDate = new DateOnly(2026, 12, 31),
            SurveyFrequencyTypeId = frequency,
            AllowOnDemandSurveyCreation = onDemand
        };
    }

    private void VerifyNoWrite()
    {
        _schedules.Verify(r => r.AddAsync(It.IsAny<SurveySchedule>(), It.IsAny<CancellationToken>()), Times.Never);
        _schedules.Verify(r => r.UpdateAsync(It.IsAny<SurveySchedule>(), It.IsAny<CancellationToken>()), Times.Never);
        _schedules.Verify(
            r => r.DeleteRangeAsync(It.IsAny<IReadOnlyList<SurveySchedule>>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
