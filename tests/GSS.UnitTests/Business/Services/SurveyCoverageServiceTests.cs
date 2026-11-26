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
public class SurveyCoverageServiceTests
{
    private const int SurveyId = 5;
    private const int Department = 30;
    private const int Division = 5;
    private const int Event = 1;
    private const int Report = 2;
    private const int Region = 2;
    private const int Center = 3;
    private const int Zone = 8;
    private const string NoSchedule = "The survey needs a schedule with a Region, center or zone geo level.";

    private readonly Mock<ISurveyRepository> _surveys = new();
    private readonly Mock<ISurveyScheduleRepository> _schedules = new();
    private readonly Mock<ISurveyEntityRepository> _coverage = new();
    private readonly Mock<IMisService> _mis = new();
    private readonly Survey _survey = new() { SurveyId = SurveyId, DepartmentId = Department, SurveyAssignmentTypeId = Report };
    private readonly List<SurveySchedule> _storedSchedules = [new() { SurveyScheduleId = 1, GeoLevelId = Center }];
    private readonly List<SurveyEntity> _rows = [];
    private readonly List<SurveyEntity> _added = [];
    private readonly List<(int[] Parents, int Level, int[] Types)> _childCalls = [];
    private readonly SurveyCoverageService _service;

    public SurveyCoverageServiceTests()
    {
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _surveys.Setup(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(_survey);
        _surveys.Setup(r => r.GetCodesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new SurveyCode { GroupName = "SurveyAssignmentTypeId", CodeId = Event, Name = "Event" },
            new SurveyCode { GroupName = "SurveyAssignmentTypeId", CodeId = Report, Name = "Karyakar Report" }
        ]);
        _schedules.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => _storedSchedules);
        _coverage.Setup(r => r.GetBySurveyAsync(SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(() => [.. _rows]);
        _coverage.Setup(r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyEntity>>(), It.IsAny<CancellationToken>()))
            .Callback((IReadOnlyList<SurveyEntity> rows, CancellationToken _) =>
            {
                _added.AddRange(rows);
                _rows.AddRange(rows);
            });
        _mis.Setup(s => s.GetDepartmentByIdAsync(Department, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new DepartmentDto { DepartmentId = Department, DivisionId = Division, DepartmentName = "d", DepartmentCode = "D" });
        _mis.Setup(s => s.GetGeoLevelsAsync(Division, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Level(Region, "Region"), Level(Center, "Center"), Level(Zone, "Zone")]);
        _mis.Setup(s => s.GetEntitiesAsync(Division, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            Entity(30, Center, 40, "Alpha"), Entity(31, Center, 41, "Beta"), Entity(20, Region, 1, "North"),
            Entity(80, Zone, 2, "Zed")
        ]);
        _mis.Setup(s => s.GetEntityTypesAsync(Division, It.IsAny<CancellationToken>()))
            .ReturnsAsync([Type(40, Center, "Yuvak"), Type(41, Center, "Bal"), Type(2, Zone, "z")]);
        _mis.Setup(s => s.GetEntityChildrenAsync(
                Division, It.IsAny<IReadOnlyList<int>>(), It.IsAny<int>(), It.IsAny<IReadOnlyList<int>>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((int _, IReadOnlyList<int> parents, int level, IReadOnlyList<int> types, CancellationToken _) =>
            {
                _childCalls.Add(([.. parents], level, [.. types]));
                return [Entity(level == Zone ? 80 : 30, level, 40, "child"), Entity(999, level, 40, "new in MIS")];
            });
        Mock<IUnitOfWork> unitOfWork = new();
        unitOfWork.SetupGet(u => u.HasActiveTransaction).Returns(true);

        _service = new SurveyCoverageService(
            _surveys.Object, _schedules.Object, _coverage.Object, _mis.Object, unitOfWork.Object,
            NullLogger<SurveyCoverageService>.Instance);
    }

    [Fact]
    public async Task GetAsync_NamesRows_AndOrdersThem()
    {
        _rows.AddRange(
        [
            Row(1, Center, null, 31), Row(2, Center, 40, null), Row(3, Region, 40, 20), Row(4, Center, null, 30),
            Row(5, Center, null, 31)
        ]);

        var coverage = (await _service.GetAsync(SurveyId)).Value;

        coverage.ScheduleGeoLevelId.Should().Be(Center);
        coverage.Rows.Select(r => r.SurveyEntityId).Should().Equal(3, 2, 4, 1, 5);
        coverage.Rows[0].Should().BeEquivalentTo(new SurveyCoverageRowDto
        {
            SurveyEntityId = 3,
            GeoLevelId = Region,
            GeoLevelName = "Region",
            EntityTypeId = 40,
            EntityTypeName = "Yuvak",
            EntityId = 20,
            EntityName = "North"
        });
        coverage.Rows[1].EntityName.Should().BeNull();
    }

    [Fact]
    public async Task GetAsync_UnknownEntity_HasNullName()
    {
        _rows.Add(Row(1, 99, 999, 12345));

        var result = await _service.GetAsync(SurveyId);

        result.IsSuccess.Should().BeTrue();
        var row = result.Value.Rows.Single();
        (row.GeoLevelName, row.EntityTypeName, row.EntityName).Should().Be((null, null, null));
        row.EntityId.Should().Be(12345);
    }

    [Fact]
    public async Task GetAsync_NoRows_MakesNoMisCall()
    {
        _storedSchedules.Clear();

        var coverage = (await _service.GetAsync(SurveyId)).Value;

        coverage.ScheduleGeoLevelId.Should().BeNull();
        coverage.Rows.Should().BeEmpty();
        _mis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task GetAsync_UnknownDepartment_HasNullNames()
    {
        _survey.DepartmentId = 99;
        _rows.Add(Row(1, Center, null, 30));

        var row = (await _service.GetAsync(SurveyId)).Value.Rows.Single();

        (row.GeoLevelName, row.EntityName).Should().Be((null, null));
    }

    [Fact]
    public async Task MissingSurvey_IsNotFound()
    {
        (await _service.GetAsync(404)).IsNotFound.Should().BeTrue();
        (await _service.GetOptionsAsync(404, new SurveyCoverageSelectionDto())).IsNotFound.Should().BeTrue();
        (await _service.AddAsync(404, new SurveyCoverageSelectionDto())).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(404, 1)).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task GetOptionsAsync_RegionLevel_OnlyRegions()
    {
        _storedSchedules[0].GeoLevelId = Region;

        var options = await OptionsAsync(new SurveyCoverageSelectionDto { RegionIds = [20], CenterTypeIds = [40] });

        options.Regions.Should().ContainSingle().Which.Should().BeEquivalentTo(new SurveyPickDto { Id = 20, Name = "North" });
        options.CenterTypes.Should().BeEmpty();
        options.Centers.Should().BeEmpty();
        options.Zones.Should().BeEmpty();
        _childCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task GetOptionsAsync_CenterLevel_TypesNarrowCentersWithoutChildrenCall()
    {
        var all = await OptionsAsync(new SurveyCoverageSelectionDto());
        var narrowed = await OptionsAsync(new SurveyCoverageSelectionDto { CenterTypeIds = [41] });

        all.CenterTypes.Select(t => t.Id).Should().Equal(40, 41);
        all.Centers.Select(c => c.Id).Should().Equal(30, 31);
        all.Zones.Should().BeEmpty();
        narrowed.Centers.Select(c => c.Id).Should().Equal(31);
        _childCalls.Should().BeEmpty();
    }

    [Fact]
    public async Task GetOptionsAsync_RegionsPicked_AsksForChildren()
    {
        var options = await OptionsAsync(new SurveyCoverageSelectionDto { RegionIds = [20], CenterTypeIds = [40] });

        options.Centers.Select(c => c.Id).Should().Equal(30);
        _childCalls.Should().ContainSingle().Which.Should()
            .BeEquivalentTo((Parents: new[] { 20 }, Level: Center, Types: new[] { 40 }));
    }

    [Theory]
    [InlineData("centers", "30", 80)]
    [InlineData("types", "31", 80)]
    [InlineData("regions", "20", 80)]
    [InlineData("nothing", "", 80)]
    public async Task GetOptionsAsync_ZoneLevel_Narrowing(string picked, string parents, int zoneId)
    {
        _storedSchedules[0].GeoLevelId = Zone;
        var selection = picked switch
        {
            "centers" => new SurveyCoverageSelectionDto { CenterIds = [30], RegionIds = null, ZoneIds = [80] },
            "types" => new SurveyCoverageSelectionDto { CenterTypeIds = [41] },
            "regions" => new SurveyCoverageSelectionDto { RegionIds = [20] },
            _ => new SurveyCoverageSelectionDto { ZoneIds = [12345] }
        };

        var options = await OptionsAsync(selection);

        options.Zones.Select(z => z.Id).Should().Equal(zoneId);
        string asked = string.Join(',', _childCalls.Where(c => c.Level == Zone).SelectMany(c => c.Parents));
        asked.Should().Be(parents);
        _childCalls.Where(c => c.Level == Zone).SelectMany(c => c.Types).Should().BeEmpty();
    }

    [Fact]
    public async Task GetOptionsAsync_ChildMissingFromTheCachedEntities_IsNotOffered()
    {
        _storedSchedules[0].GeoLevelId = Zone;

        var options = await OptionsAsync(new SurveyCoverageSelectionDto { RegionIds = [20] });

        options.Centers.Select(c => c.Id).Should().Equal(30);
        options.Zones.Select(z => z.Id).Should().Equal(80);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(99)]
    public async Task GetOptionsAsync_NoSchedule_OrUnsupportedLevel_IsConflict(int? geoLevelId)
    {
        if (geoLevelId is null)
        {
            _storedSchedules.Clear();
        }
        else
        {
            _storedSchedules[0].GeoLevelId = geoLevelId.Value;
        }

        var result = await _service.GetOptionsAsync(SurveyId, new SurveyCoverageSelectionDto());

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be(NoSchedule);
    }

    [Fact]
    public async Task GetOptionsAsync_UnknownDepartment_Fails()
    {
        _survey.DepartmentId = 99;

        var result = await _service.GetOptionsAsync(SurveyId, new SurveyCoverageSelectionDto());

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("The survey's department is not known to MIS.");
    }

    [Fact]
    public async Task AddAsync_CallsMisBeforeLocking()
    {
        List<string> calls = [];
        _mis.Setup(s => s.GetEntityTypesAsync(Division, It.IsAny<CancellationToken>()))
            .Callback(() => calls.Add("mis")).ReturnsAsync([]);
        _surveys.Setup(r => r.LockAsync(SurveyId, It.IsAny<CancellationToken>())).Callback(() => calls.Add("lock")).ReturnsAsync(true);

        await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto());

        calls.Should().Equal("mis", "lock");
    }

    [Fact]
    public async Task AddAsync_SkipsExistingRows()
    {
        _rows.Add(Row(1, Center, null, 30));

        var result = await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto { CenterIds = [30, 31] });

        result.Value.Should().Be(new SurveyCoverageAddedDto { Added = 1, Skipped = 1 });
        _added.Should().ContainSingle().Which.Should().BeEquivalentTo(
            new { SurveyId, GeoLevelId = Center, EntityTypeId = (int?)null, EntityId = (int?)31 });
    }

    [Fact]
    public async Task AddAsync_SameSelectionTwice_AddsNothing()
    {
        SurveyCoverageSelectionDto selection = new() { CenterTypeIds = [40, 41] };

        await _service.AddAsync(SurveyId, selection);
        var again = await _service.AddAsync(SurveyId, selection);

        again.Value.Should().Be(new SurveyCoverageAddedDto { Added = 0, Skipped = 2 });
        _coverage.Verify(
            r => r.AddRangeAsync(It.IsAny<IReadOnlyList<SurveyEntity>>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AddAsync_BadSelection_Fails_WithoutWriting()
    {
        var result = await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto { CenterIds = [999] });

        result.IsFailure.Should().BeTrue();
        result.ErrorMessage.Should().Be("Center 999 does not exist.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task AddAsync_NoSchedule_IsConflict()
    {
        _storedSchedules.Clear();

        var result = await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto());

        result.IsConflict.Should().BeTrue();
        result.ErrorMessage.Should().Be(NoSchedule);
        VerifyNoWrite();
    }

    [Fact]
    public async Task AddAsync_UnknownDepartment_Fails()
    {
        _survey.DepartmentId = 99;

        var result = await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto());

        result.ErrorMessage.Should().Be("The survey's department is not known to MIS.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task AddAsync_NotKaryakar_IsConflict()
    {
        _survey.SurveyAssignmentTypeId = Event;

        var result = await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto());

        result.ErrorMessage.Should().Be("Only a Karyakar Report survey has this step.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task AddAsync_DepartmentChanged_IsConflict()
    {
        _surveys.SetupSequence(r => r.GetByIdAsync(SurveyId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_survey)
            .ReturnsAsync(new Survey { SurveyId = SurveyId, DepartmentId = 31, SurveyAssignmentTypeId = Report });

        var result = await _service.AddAsync(SurveyId, new SurveyCoverageSelectionDto());

        result.ErrorMessage.Should().Be("The survey changed meanwhile. Try again.");
        VerifyNoWrite();
    }

    [Fact]
    public async Task DeleteAsync_Deletes()
    {
        var row = Row(7, Center, null, 30);
        _coverage.Setup(r => r.GetByIdAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(row);

        var result = await _service.DeleteAsync(SurveyId, 7);

        result.Value.Should().Be(7);
        _coverage.Verify(r => r.DeleteAsync(row, It.IsAny<CancellationToken>()), Times.Once);
        _mis.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task DeleteAsync_AlreadyDeleted_Succeeds()
    {
        _coverage.Setup(r => r.BelongsToSurveyAsync(7, SurveyId, It.IsAny<CancellationToken>())).ReturnsAsync(true);

        (await _service.DeleteAsync(SurveyId, 7)).IsSuccess.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task DeleteAsync_OtherSurveyOrUnknown_IsNotFound()
    {
        var other = Row(8, Center, null, 30);
        other.SurveyId = 6;
        _coverage.Setup(r => r.GetByIdAsync(8, It.IsAny<CancellationToken>())).ReturnsAsync(other);

        (await _service.DeleteAsync(SurveyId, 8)).IsNotFound.Should().BeTrue();
        (await _service.DeleteAsync(SurveyId, 9)).IsNotFound.Should().BeTrue();
        VerifyNoWrite();
    }

    [Fact]
    public async Task DeleteAsync_NotKaryakar_IsConflict()
    {
        _survey.SurveyAssignmentTypeId = Event;

        var result = await _service.DeleteAsync(SurveyId, 7);

        result.ErrorMessage.Should().Be("Only a Karyakar Report survey has this step.");
        VerifyNoWrite();
    }

    private async Task<SurveyCoverageOptionsDto> OptionsAsync(SurveyCoverageSelectionDto selection)
    {
        _childCalls.Clear();
        return (await _service.GetOptionsAsync(SurveyId, selection)).Value;
    }

    private static MisGeoLevelDto Level(int id, string name)
    {
        return new MisGeoLevelDto { DivisionId = Division, GeoLevelId = id, Name = name };
    }

    private static MisEntityDto Entity(int id, int geoLevelId, int typeId, string name)
    {
        return new MisEntityDto { DivisionId = Division, EntityId = id, GeoLevelId = geoLevelId, EntityTypeId = typeId, Name = name };
    }

    private static MisEntityTypeDto Type(int id, int geoLevelId, string name)
    {
        return new MisEntityTypeDto { DivisionId = Division, EntityTypeId = id, GeoLevelId = geoLevelId, Name = name };
    }

    private static SurveyEntity Row(int id, int geoLevelId, int? typeId, int? entityId)
    {
        return new SurveyEntity
        {
            SurveyEntityId = id,
            SurveyId = SurveyId,
            GeoLevelId = geoLevelId,
            EntityTypeId = typeId,
            EntityId = entityId
        };
    }

    private void VerifyNoWrite()
    {
        _added.Should().BeEmpty();
        _coverage.Verify(r => r.DeleteAsync(It.IsAny<SurveyEntity>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
