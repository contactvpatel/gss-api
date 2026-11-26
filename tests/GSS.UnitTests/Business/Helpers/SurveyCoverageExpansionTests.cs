using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

/// <summary>How a coverage selection becomes rows: the legacy app's nested choices.</summary>
[Trait("Category", TestCategories.Unit)]
public class SurveyCoverageExpansionTests
{
    // Geo levels: region 2, center 3, zone 8.
    private static readonly SurveyCoverageLevels RegionSchedule = new(CoverageLevel.Region, 2, 2, 3, 8);
    private static readonly SurveyCoverageLevels CenterSchedule = new(CoverageLevel.Center, 3, 2, 3, 8);
    private static readonly SurveyCoverageLevels ZoneSchedule = new(CoverageLevel.Zone, 8, 2, 3, 8);

    private static readonly MisEntityDto[] Entities =
    [
        Entity(20, 2), Entity(21, 2), Entity(30, 3), Entity(31, 3), Entity(80, 8), Entity(81, 8)
    ];

    private static readonly MisEntityTypeDto[] Types = [Type(40, 3), Type(41, 3), Type(90, 8)];

    // Selections are "regions;types;centers;zones"; rows are "level,type,entity" with "-" for none.
    [Theory]
    [InlineData("region", ";;;", "2,-,-")]
    [InlineData("region", "20,21;;;", "2,-,20 2,-,21")]
    [InlineData("center", ";;;", "3,-,-")]
    [InlineData("center", "20;40;30,31;", "3,-,30 3,-,31")]
    [InlineData("center", ";40,41;;", "3,40,- 3,41,-")]
    [InlineData("center", "20,21;40,41;;", "2,40,20 2,41,20 2,40,21 2,41,21")]
    [InlineData("center", "21;;;", "2,-,21")]
    [InlineData("zone", ";;;", "8,-,-")]
    [InlineData("zone", "20;40;30;80,81", "8,-,80 8,-,81")]
    [InlineData("zone", "20;40;30;", "3,-,30")]
    [InlineData("zone", "20;40;;", "2,40,20")]
    [InlineData("zone", "20;;;", "2,-,20")]
    [InlineData("zone", ";40;;80", "8,-,80")]
    public void Expand_FirstMatchingChoiceWins(string schedule, string selection, string rows)
    {
        var result = Expand(Levels(schedule), Selection(selection));

        result.Violation.Should().BeNull();
        result.Rows.Select(r => $"{r.GeoLevelId},{Text(r.EntityTypeId)},{Text(r.EntityId)}")
            .Should().Equal(rows.Split(' '));
    }

    [Theory]
    [InlineData("region", ";40;;", "The schedule's geo level does not take center types, centers or zones.")]
    [InlineData("region", ";;30;", "The schedule's geo level does not take center types, centers or zones.")]
    [InlineData("region", ";;;80", "The schedule's geo level does not take center types, centers or zones.")]
    [InlineData("center", ";;;80", "The schedule's geo level does not take zones.")]
    public void ListNotTakenByLevel_Fails(string schedule, string selection, string message)
    {
        AssertInvalid(Expand(Levels(schedule), Selection(selection)), message);
    }

    [Theory]
    [InlineData("zone", "30;;;", "Region 30 does not exist.")]
    [InlineData("zone", "20,99;98;;", "Region 99 does not exist.")]
    [InlineData("center", ";90;;", "Center type 90 does not exist.")]
    [InlineData("center", ";;20;", "Center 20 does not exist.")]
    [InlineData("zone", ";;;30", "Zone 30 does not exist.")]
    public void UnknownOrWrongLevelId_Fails(string schedule, string selection, string message)
    {
        AssertInvalid(Expand(Levels(schedule), Selection(selection)), message);
    }

    [Fact]
    public void ZoneScheduleWithTypesOnly_Fails()
    {
        AssertInvalid(
            Expand(ZoneSchedule, Selection(";40;;")),
            "Also pick regions, centers or zones: center types alone assign nobody on a zone schedule.");
    }

    [Fact]
    public void EmptyListsEqualMissing()
    {
        SurveyCoverageSelectionDto empty = new() { RegionIds = [], CenterTypeIds = [], CenterIds = [], ZoneIds = [] };

        Expand(RegionSchedule, empty).Rows.Should().Equal(new SurveyCoverageKey(2, null, null));
        Expand(RegionSchedule, new SurveyCoverageSelectionDto()).Rows.Should().Equal(new SurveyCoverageKey(2, null, null));
    }

    [Theory]
    [InlineData(50, 20, 1000, null)]
    [InlineData(50, 21, 1050, "The selection makes 1050 rows; the most is 1000.")]
    public void TooManyRows_Fails(int regions, int types, int count, string? message)
    {
        int[] regionIds = [.. Enumerable.Range(1, regions)];
        int[] typeIds = [.. Enumerable.Range(1, types)];

        var result = SurveyCoverageExpansion.Expand(
            CenterSchedule,
            new SurveyCoverageSelectionDto { RegionIds = regionIds, CenterTypeIds = typeIds },
            [.. regionIds.Select(id => Entity(id, 2))],
            [.. typeIds.Select(id => Type(id, 3))]);

        if (message is null)
        {
            result.Rows.Should().HaveCount(count);
        }
        else
        {
            AssertInvalid(result, message);
        }
    }

    [Fact]
    public void DivisionWithoutCenterLevel_FailsOnCenterIds()
    {
        SurveyCoverageLevels levels = new(CoverageLevel.Zone, 8, 2, null, 8);

        AssertInvalid(Expand(levels, Selection(";;30;")), "Center 30 does not exist.");
    }

    private static void AssertInvalid(
        (IReadOnlyList<SurveyCoverageKey> Rows, RuleViolation? Violation) result, string message)
    {
        result.Rows.Should().BeEmpty();
        result.Violation.Should().NotBeNull();
        result.Violation!.IsConflict.Should().BeFalse();
        result.Violation.Message.Should().Be(message);
    }

    private static (IReadOnlyList<SurveyCoverageKey> Rows, RuleViolation? Violation) Expand(
        SurveyCoverageLevels levels, SurveyCoverageSelectionDto selection)
    {
        return SurveyCoverageExpansion.Expand(levels, selection, Entities, Types);
    }

    private static SurveyCoverageLevels Levels(string schedule)
    {
        return schedule switch
        {
            "region" => RegionSchedule,
            "center" => CenterSchedule,
            _ => ZoneSchedule
        };
    }

    private static SurveyCoverageSelectionDto Selection(string text)
    {
        int[]?[] lists =
        [
            .. text.Split(';').Select(part => part.Length == 0
                ? null
                : part.Split(',').Select(id => int.Parse(id, System.Globalization.CultureInfo.InvariantCulture)).ToArray())
        ];
        return new SurveyCoverageSelectionDto
        {
            RegionIds = lists[0],
            CenterTypeIds = lists[1],
            CenterIds = lists[2],
            ZoneIds = lists[3]
        };
    }

    private static string Text(int? id)
    {
        return id?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "-";
    }

    private static MisEntityDto Entity(int id, int geoLevelId)
    {
        return new MisEntityDto { DivisionId = 5, EntityId = id, GeoLevelId = geoLevelId, Name = $"e{id}" };
    }

    private static MisEntityTypeDto Type(int id, int geoLevelId)
    {
        return new MisEntityTypeDto { DivisionId = 5, EntityTypeId = id, GeoLevelId = geoLevelId, Name = $"t{id}" };
    }
}
