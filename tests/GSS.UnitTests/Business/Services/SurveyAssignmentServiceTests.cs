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
public class SurveyAssignmentServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;
    private const int Division = 5;
    private const int RegionLevel = 2;
    private const int CenterLevel = 3;
    private const int Event = 1;
    private const int Report = 2;
    private const int Primary = 49;
    private const int Secondary = 50;
    private const int Monthly = 51;

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyScheduleRepository> _scheduleRepository = new();
    private readonly Mock<ISurveyOwnerRepository> _ownerRepository = new();
    private readonly Mock<ISurveyEntityRepository> _coverageRepository = new();
    private readonly Mock<ISurveyAssignmentRepository> _assignmentRepository = new();
    private readonly Mock<ISurveyAssignmentOwnerRepository> _assignmentOwnerRepository = new();
    private readonly Mock<ISurveyOccurrenceRepository> _occurrenceRepository = new();
    private readonly Mock<IMisService> _mis = new();
    private readonly Mock<IUnitOfWork> _unitOfWork = new();

    private readonly Survey _survey = new()
    {
        SurveyId = SurveyId,
        DepartmentId = Department,
        SurveyAssignmentTypeId = Report,
        IsActive = true
    };

    private readonly List<SurveyCode> _codes =
    [
        new() { GroupName = "SurveyAssignmentTypeId", CodeId = Event, Name = "Event" },
        new() { GroupName = "SurveyAssignmentTypeId", CodeId = Report, Name = "Karyakar Report" },
        new() { GroupName = "SurveyOwnerTypeId", CodeId = Primary, Name = "Primary" },
        new() { GroupName = "SurveyOwnerTypeId", CodeId = Secondary, Name = "Secondary" },
        new() { GroupName = "SurveyFrequencyTypeId", CodeId = Monthly, Name = "Monthly" }
    ];

    private readonly List<SurveySchedule> _schedules =
    [
        new()
        {
            SurveyScheduleId = 1,
            GeoLevelId = CenterLevel,
            StartDate = new DateTime(2026, 1, 1),
            EndDate = new DateTime(2026, 3, 31),
            SurveyFrequencyTypeId = Monthly
        }
    ];

    private readonly List<SurveyOwner> _owners =
    [
        new() { SurveyOwnerId = 1, SurveyOwnerTypeId = Primary, RoleId = 500 },
        new() { SurveyOwnerId = 2, SurveyOwnerTypeId = Secondary, RoleId = 501 }
    ];

    private readonly List<SurveyEntity> _coverage = [new() { SurveyEntityId = 1, GeoLevelId = CenterLevel }];

    private readonly List<MisOwnerPositionDto> _positions =
    [
        new() { PositionId = 1, RoleId = 500, EntityId = 30, PersonId = 900, HierarchyNames = ["/NA/North"] },
        new() { PositionId = 2, RoleId = 501, PersonId = 901, HierarchyNames = ["/NA"] }
    ];

    private readonly List<SurveyAssignment> _assignments = [];
    private readonly List<SurveyAssignmentOwner> _assignmentOwners = [];
    private readonly List<SurveyOccurrence> _occurrences = [];
    private readonly List<int> _occurrenceWrites = [];
    private readonly List<string> _calls = [];
    private int _nextId = 100;
    private readonly SurveyAssignmentService _service;

    public SurveyAssignmentServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("lock"))
            .ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _survey);
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(() => _codes);
        _scheduleRepository.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _schedules]);
        _ownerRepository.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _owners]);
        _coverageRepository.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _coverage]);
        _assignmentRepository.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _assignments]);
        _assignmentOwnerRepository.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _assignmentOwners]);
        _occurrenceRepository
            .Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, DateTime from, DateTime to, CancellationToken _) =>
                [.. _occurrences.Where(o => o.SurveyEndDate >= from && o.SurveyEndDate <= to)]);
        _occurrenceRepository.Setup(r => r.GetEndDatesAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => [.. _occurrences.Select(o => o.SurveyEndDate).Distinct()]);

        _assignmentRepository
            .Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyAssignment>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<SurveyAssignment> rows, CancellationToken _) => Store(rows, _assignments));
        _assignmentOwnerRepository
            .Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyAssignmentOwner>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<SurveyAssignmentOwner> rows, CancellationToken _) => Store(rows, _assignmentOwners));
        _occurrenceRepository
            .Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyOccurrence>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<SurveyOccurrence> rows, CancellationToken _) =>
            {
                _occurrenceWrites.Add(rows.Count);
                Store(rows, _occurrences);
            });

        _mis.Setup(s => s.GetDepartmentByIdAsync(Department, It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("mis"))
            .ReturnsAsync(new DepartmentDto { DepartmentId = Department, DivisionId = Division, DepartmentName = "d", DepartmentCode = "D" });
        _mis.Setup(s => s.GetGeoLevelsAsync(Division, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Level(1, "Division"), Level(RegionLevel, "Region"), Level(CenterLevel, "Center")]);
        _mis.Setup(s => s.GetEntitiesAsync(Division, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Entity(20, RegionLevel, "East"), Entity(30, CenterLevel, "North"), Entity(31, CenterLevel, "South")]);
        _mis.Setup(s => s.GetOwnerPositionsAsync(It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .Callback(() => _calls.Add("positions"))
            .ReturnsAsync(() => _positions);

        _unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyAssignmentService(
            _surveys.Object, _scheduleRepository.Object, _ownerRepository.Object, _coverageRepository.Object,
            _assignmentRepository.Object, _assignmentOwnerRepository.Object, _occurrenceRepository.Object,
            _mis.Object, _unitOfWork.Object, NullLogger<SurveyAssignmentService>.Instance);
    }

    [Theory]
    [InlineData("report", true, "Only a Karyakar Report survey can be assigned.")]
    [InlineData("published", true, "Publish the survey before assigning it.")]
    [InlineData("schedule", true, "The survey needs a schedule.")]
    [InlineData("frequency", true, "The survey's schedule has an unknown frequency.")]
    [InlineData("types", false, "Survey owner types are not configured.")]
    [InlineData("primary", true, "The survey needs a primary owner.")]
    [InlineData("coverage", true, "The survey needs coverage.")]
    public async Task Eligibility_EachMissingPiece_HasItsMessage(string missing, bool conflict, string message)
    {
        switch (missing)
        {
            case "report": _survey.SurveyAssignmentTypeId = Event; break;
            case "published": _survey.IsActive = false; break;
            case "schedule": _schedules.Clear(); break;
            case "frequency": _schedules[0].SurveyFrequencyTypeId = 999; break;
            case "types": _codes.RemoveAll(c => c.GroupName == "SurveyOwnerTypeId"); break;
            case "primary": _owners.RemoveAt(0); break;
            default: _coverage.Clear(); break;
        }

        var periods = await _service.GetPeriodsAsync(SurveyId);
        var preview = await _service.PreviewAsync(SurveyId, Request("2026-01"));
        var assign = await _service.AssignAsync(SurveyId, Request("2026-01"));

        (periods.IsConflict, periods.ErrorMessage).Should().Be((conflict, message));
        (preview.IsConflict, preview.ErrorMessage).Should().Be((conflict, message));
        (assign.IsConflict, assign.ErrorMessage).Should().Be((conflict, message));
        _mis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetPeriodsAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.PreviewAsync(404, Request("2026-01"))).IsNotFound.Should().BeTrue();
        (await _service.AssignAsync(404, Request("2026-01"))).IsNotFound.Should().BeTrue();
    }

    [Fact]
    public async Task GetPeriodsAsync_MarksAssignedDates_WithoutMis()
    {
        _occurrences.Add(new SurveyOccurrence { SurveyEndDate = new DateTime(2026, 2, 28) });
        _occurrences.Add(new SurveyOccurrence { SurveyEndDate = new DateTime(2026, 2, 14) });

        var periods = (await _service.GetPeriodsAsync(SurveyId)).Value;

        periods.Select(p => p.Period).Should().Equal("2026-01", "2026-02", "2026-03");
        periods[0].AssignedDates.Should().BeEmpty();
        periods[1].Dates.Should().Equal(new DateOnly(2026, 2, 28));
        periods[1].AssignedDates.Should().Equal(new DateOnly(2026, 2, 28));
        _mis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PreviewAsync_ReturnsCounts_AndWritesNothing()
    {
        var summary = (await _service.PreviewAsync(SurveyId, Request("2026-02", "2026-01"))).Value;

        summary.Dates.Should().Equal(new DateOnly(2026, 1, 31), new DateOnly(2026, 2, 28));
        (summary.CoveredEntityCount, summary.AssignableEntityCount, summary.NewAssignmentCount, summary.NewOwnerCount, summary.NewOccurrenceCount)
            .Should().Be((2, 1, 1, 1, 2));
        summary.Entities.Select(e => e.Name).Should().Equal("North", "South");
        _mis.Verify(
            s => s.GetOwnerPositionsAsync(
                It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 500, 501 })), It.IsAny<CancellationToken>()),
            Times.Once);
        VerifyNoWrite();
        _calls.Should().NotContain("lock");
    }

    [Fact]
    public async Task PreviewAsync_ChildQueries_AskForTheScheduleLevel()
    {
        _coverage.Clear();
        _coverage.Add(new SurveyEntity { GeoLevelId = RegionLevel, EntityTypeId = 40, EntityId = 20 });
        _mis.Setup(s => s.GetEntityChildrenAsync(
                Division, It.IsAny<IReadOnlyList<int>>(), CenterLevel, It.IsAny<IReadOnlyList<int>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync([Entity(30, CenterLevel, "North"), Entity(32, CenterLevel, "New")]);

        var summary = (await _service.PreviewAsync(SurveyId, Request("2026-01"))).Value;

        summary.Entities.Select(e => (e.EntityId, e.Name)).Should().Equal((32, "New"), (30, "North"));
        _mis.Verify(
            s => s.GetEntityChildrenAsync(
                Division,
                It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 20 })),
                CenterLevel,
                It.Is<IReadOnlyList<int>>(ids => ids.SequenceEqual(new[] { 40 })),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task PreviewAsync_NobodyMatched_IsSuccessWithZeros()
    {
        _positions.Clear();

        var summary = (await _service.PreviewAsync(SurveyId, Request("2026-01"))).Value;

        (summary.CoveredEntityCount, summary.AssignableEntityCount, summary.NewOccurrenceCount).Should().Be((2, 0, 0));
    }

    [Fact]
    public async Task PreviewAsync_PeriodNotOffered_Fails()
    {
        var result = await _service.PreviewAsync(SurveyId, Request("2026-01", "2026-04", "2025-12"));

        result.IsConflict.Should().BeFalse();
        result.ErrorMessage.Should().Be("Periods 2026-04, 2025-12 can't be assigned.");
        _mis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task PreviewAsync_NoPeriods_Fails()
    {
        (await _service.PreviewAsync(SurveyId, Request())).ErrorMessage.Should().Be("Pick at least one period.");
    }

    [Fact]
    public async Task PreviewAsync_UnknownDepartment_Fails()
    {
        _mis.Setup(s => s.GetDepartmentByIdAsync(Department, It.IsAny<CancellationToken>())).ReturnsAsync((DepartmentDto?)null);

        var result = await _service.PreviewAsync(SurveyId, Request("2026-01"));

        (result.IsFailure, result.IsConflict).Should().Be((true, false));
        result.ErrorMessage.Should().Be("The survey's department is not known to MIS.");
    }

    [Fact]
    public async Task PreviewAsync_UnusableLevel_IsConflict()
    {
        _schedules[0].GeoLevelId = 1;

        var result = await _service.PreviewAsync(SurveyId, Request("2026-01"));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The survey's schedule has a geo level that can't be assigned.");
    }

    [Fact]
    public async Task AssignAsync_CallsMisBeforeLocking()
    {
        await _service.AssignAsync(SurveyId, Request("2026-01"));

        _calls.Should().Equal("mis", "positions", "lock");
    }

    [Fact]
    public async Task AssignAsync_WritesAssignmentsOwnersAndDates()
    {
        var summary = (await _service.AssignAsync(SurveyId, Request("2026-01", "2026-02"))).Value;

        var assignment = _assignments.Should().ContainSingle().Subject;
        (assignment.SurveyId, assignment.GeoLevelId, assignment.EntityId, assignment.SurveyOwnerTypeId, assignment.PositionId, assignment.PersonId)
            .Should().Be((SurveyId, CenterLevel, 30, Primary, 1, 900));
        _assignmentOwners.Select(o => (o.SurveyAssignmentId, o.SurveyOwnerTypeId, o.PositionId, o.PersonId))
            .Should().Equal((assignment.Id, Secondary, 2, 901));
        _occurrences.Select(o => (o.SurveyAssignmentId, o.SurveyEndDate, o.SurveyDueDate, o.SurveySubmittedDate))
            .Should().Equal(
                (assignment.Id, new DateTime(2026, 1, 31), new DateTime(2026, 2, 5), (DateTime?)null),
                (assignment.Id, new DateTime(2026, 2, 28), new DateTime(2026, 3, 5), (DateTime?)null));
        (summary.NewAssignmentCount, summary.NewOwnerCount, summary.NewOccurrenceCount).Should().Be((1, 1, 2));
    }

    [Fact]
    public async Task AssignAsync_ExistingAssignment_GetsOnlyMissingRows()
    {
        _assignments.Add(new SurveyAssignment { SurveyAssignmentId = 7, EntityId = 30, PositionId = 1, PersonId = 900 });
        _occurrences.Add(new SurveyOccurrence { SurveyAssignmentId = 7, SurveyEndDate = new DateTime(2026, 1, 31) });

        var summary = (await _service.AssignAsync(SurveyId, Request("2026-01", "2026-02"))).Value;

        _assignmentRepository.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyAssignment>>(), It.IsAny<CancellationToken>()), Times.Never);
        _assignmentOwners.Should().ContainSingle().Which.SurveyAssignmentId.Should().Be(7);
        _occurrences.Should().HaveCount(2);
        _occurrences[1].SurveyAssignmentId.Should().Be(7);
        (summary.NewOccurrenceCount, summary.ExistingOccurrenceCount).Should().Be((1, 1));
    }

    [Fact]
    public async Task AssignAsync_Twice_WritesNothingTheSecondTime()
    {
        await _service.AssignAsync(SurveyId, Request("2026-01"));
        _assignmentRepository.Invocations.Clear();
        _assignmentOwnerRepository.Invocations.Clear();
        _occurrenceRepository.Invocations.Clear();

        var summary = (await _service.AssignAsync(SurveyId, Request("2026-01"))).Value;

        VerifyNoWrite();
        (summary.NewAssignmentCount, summary.NewOwnerCount, summary.NewOccurrenceCount, summary.ExistingOccurrenceCount)
            .Should().Be((0, 0, 0, 1));
    }

    [Fact]
    public async Task AssignAsync_ManyRows_WritesInChunks()
    {
        _positions.Clear();
        _positions.AddRange(Enumerable.Range(1, 1001).Select(i => new MisOwnerPositionDto
        {
            PositionId = i,
            RoleId = 500,
            EntityId = 30,
            PersonId = i
        }));

        await _service.AssignAsync(SurveyId, Request("2026-01"));

        _occurrenceWrites.Should().Equal(1000, 1);
        _occurrences.Select(o => o.SurveyAssignmentId).Should().Equal(_assignments.Select(a => a.Id));
    }

    [Fact]
    public async Task AssignAsync_NobodyMatched_IsConflict()
    {
        _positions.Clear();

        var result = await _service.AssignAsync(SurveyId, Request("2026-01"));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("Nobody can be assigned: no covered entity has a primary owner position.");
        _calls.Should().NotContain("lock");
        VerifyNoWrite();
    }

    [Theory]
    [InlineData("department")]
    [InlineData("schedule")]
    [InlineData("dates")]
    [InlineData("owners")]
    [InlineData("coverage")]
    public async Task AssignAsync_ChangedMeanwhile_IsConflict(string changed)
    {
        // The change lands between the MIS read and the lock.
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() =>
            {
                switch (changed)
                {
                    case "department": _survey.DepartmentId = 31; break;
                    case "schedule": _schedules[0].SurveyScheduleId = 2; break;
                    case "dates": _schedules[0].EndDate = new DateTime(2026, 6, 30); break;
                    case "owners": _owners.Add(new SurveyOwner { SurveyOwnerId = 3, SurveyOwnerTypeId = Secondary, RoleId = 502 }); break;
                    default: _coverage.Add(new SurveyEntity { SurveyEntityId = 2, GeoLevelId = CenterLevel, EntityId = 31 }); break;
                }
            })
            .ReturnsAsync(true);

        var result = await _service.AssignAsync(SurveyId, Request("2026-01"));

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be("The survey changed meanwhile. Try again.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task AssignAsync_UnpublishedMeanwhile_IsConflict()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>()))
            .Callback(() => _survey.IsActive = false)
            .ReturnsAsync(true);

        var result = await _service.AssignAsync(SurveyId, Request("2026-01"));

        result.ErrorMessage.Should().Be("Publish the survey before assigning it.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task AssignAsync_DeletedMeanwhile_IsNotFound()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(false);

        (await _service.AssignAsync(SurveyId, Request("2026-01"))).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task PreviewAsync_AtTheDateLimit_Succeeds()
    {
        UsePrimaryPositions(50_000);

        var result = await _service.PreviewAsync(SurveyId, Request("2026-01", "2026-02"));

        result.Value.NewOccurrenceCount.Should().Be(100_000);
    }

    [Fact]
    public async Task TooManyReportDates_FailBeforeAnyWrite()
    {
        UsePrimaryPositions(50_001);
        const string message =
            "The assignment holds 100002 report dates; the most in one request is 100000. Pick fewer periods.";

        var preview = await _service.PreviewAsync(SurveyId, Request("2026-01", "2026-02"));
        var assign = await _service.AssignAsync(SurveyId, Request("2026-01", "2026-02"));

        (preview.IsFailure, preview.IsConflict, preview.ErrorMessage).Should().Be((true, false, message));
        (assign.IsFailure, assign.IsConflict, assign.ErrorMessage).Should().Be((true, false, message));
        _calls.Should().NotContain("lock");
        VerifyNoWrite();
    }

    [Theory]
    [InlineData(100_000, true)]
    [InlineData(100_001, false)]
    public async Task SecondaryOwners_AreLimitedToo(int owners, bool succeeds)
    {
        _positions.RemoveAt(1);
        _positions.AddRange(Enumerable.Range(1, owners).Select(i => new MisOwnerPositionDto
        {
            PositionId = i + 1,
            RoleId = 501,
            PersonId = i,
            HierarchyNames = ["/NA"]
        }));

        var result = await _service.PreviewAsync(SurveyId, Request("2026-01"));

        result.IsSuccess.Should().Be(succeeds);
        if (!succeeds)
        {
            result.ErrorMessage.Should().Be(
                "The assignment holds 100001 secondary owners; the most in one request is 100000. "
                + "Narrow the survey's coverage or secondary owner roles.");
        }
    }

    private void UsePrimaryPositions(int count)
    {
        _positions.Clear();
        _positions.AddRange(Enumerable.Range(1, count).Select(i => new MisOwnerPositionDto
        {
            PositionId = i,
            RoleId = 500,
            EntityId = 30,
            PersonId = i
        }));
    }

    private void VerifyNoWrite()
    {
        _assignmentRepository.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyAssignment>>(), It.IsAny<CancellationToken>()), Times.Never);
        _assignmentOwnerRepository.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyAssignmentOwner>>(), It.IsAny<CancellationToken>()), Times.Never);
        _occurrenceRepository.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyOccurrence>>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    private void Store<T>(IReadOnlyList<T> rows, List<T> table)
        where T : EntityBase
    {
        foreach (var row in rows)
        {
            row.Id = _nextId++;
            table.Add(row);
        }
    }

    private static SurveyAssignmentRequestDto Request(params string[] periods)
    {
        return new SurveyAssignmentRequestDto { Periods = periods };
    }

    private static MisGeoLevelDto Level(int id, string name)
    {
        return new MisGeoLevelDto { DivisionId = Division, GeoLevelId = id, Name = name };
    }

    private static MisEntityDto Entity(int id, int geoLevelId, string name)
    {
        return new MisEntityDto { DivisionId = Division, EntityId = id, GeoLevelId = geoLevelId, Name = name };
    }
}
