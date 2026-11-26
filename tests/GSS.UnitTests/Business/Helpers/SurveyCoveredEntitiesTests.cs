using System.Globalization;
using FluentAssertions;
using GSS.Business.DTOs;
using GSS.Business.Helpers;
using GSS.Business.Models;
using GSS.Core.Entities;
using GSS.UnitTests.Common;
using Xunit;

namespace GSS.UnitTests.Business.Helpers;

[Trait("Category", TestCategories.Unit)]
public class SurveyCoveredEntitiesTests
{
    private const int RegionLevel = 2;
    private const int CenterLevel = 3;
    private const int ZoneLevel = 8;

    private static readonly MisGeoLevelDto[] GeoLevels =
    [
        Level(1, "Division"), Level(RegionLevel, "Region"), Level(CenterLevel, "Center"), Level(ZoneLevel, "Zone")
    ];

    private static readonly MisEntityDto[] Entities =
    [
        Entity(20, RegionLevel), Entity(21, RegionLevel),
        Entity(30, CenterLevel, 40), Entity(31, CenterLevel, 41),
        Entity(80, ZoneLevel), Entity(81, ZoneLevel)
    ];

    // Rows are "level,type,entity" separated by ';'; child queries are "type:parent,parent" separated by ';'.
    [Theory]
    [InlineData(RegionLevel, "2,-,-", "20,21", "", 0)]
    [InlineData(RegionLevel, "3,40,-", "20,21", "", 0)]
    [InlineData(RegionLevel, "2,-,21", "21", "", 0)]
    [InlineData(CenterLevel, "2,-,20", "", "-:20", 0)]
    [InlineData(CenterLevel, "2,40,20", "", "40:20", 0)]
    [InlineData(CenterLevel, "3,-,-", "30,31", "", 0)]
    [InlineData(CenterLevel, "3,41,-", "31", "", 0)]
    [InlineData(CenterLevel, "3,40,31", "31", "", 0)]
    [InlineData(CenterLevel, "2,-,-;2,40,-;8,-,80;1,-,20", "", "", 4)]
    [InlineData(ZoneLevel, "2,-,20", "", "-:20", 0)]
    [InlineData(ZoneLevel, "2,40,20", "", "40:20", 0)]
    [InlineData(ZoneLevel, "3,-,30", "", "-:30", 0)]
    [InlineData(ZoneLevel, "8,-,-", "80,81", "", 0)]
    [InlineData(ZoneLevel, "8,-,81", "81", "", 0)]
    [InlineData(ZoneLevel, "3,40,-;3,40,30;8,40,-;2,-,-", "", "", 4)]
    public void Plan_FollowsTheLegacyTable(int scheduleLevel, string rows, string direct, string children, int ignored)
    {
        var plan = Plan(scheduleLevel, rows);

        string.Join(',', plan.EntityIds.Order()).Should().Be(direct);
        Text(plan.ChildQueries).Should().Be(children);
        plan.IgnoredRows.Should().Be(ignored);
    }

    [Fact]
    public void SameEntityTwice_CountsOnce()
    {
        var plan = Plan(CenterLevel, "3,-,30;3,-,30;3,40,-");

        plan.EntityIds.Should().Equal(30);
    }

    [Fact]
    public void ChildQueries_AreGroupedByType()
    {
        var plan = Plan(ZoneLevel, "2,-,20;2,-,21;3,-,30;2,-,20;2,40,21");

        Text(plan.ChildQueries).Should().Be("-:20,21,30;40:21");
    }

    private static SurveyCoveragePlan Plan(int scheduleLevel, string rows)
    {
        var schedule = SurveyGeoLevels.ForSchedule(GeoLevels, scheduleLevel)!;
        SurveyEntity[] stored =
        [
            .. rows.Split(';').Select(row => row.Split(',')).Select(cells => new SurveyEntity
            {
                GeoLevelId = int.Parse(cells[0], CultureInfo.InvariantCulture),
                EntityTypeId = Optional(cells[1]),
                EntityId = Optional(cells[2])
            })
        ];

        return SurveyCoveredEntities.Plan(schedule, GeoLevels, stored, Entities);
    }

    private static int? Optional(string cell)
    {
        return cell == "-" ? null : int.Parse(cell, CultureInfo.InvariantCulture);
    }

    private static string Text(IReadOnlyList<SurveyChildQuery> queries)
    {
        return string.Join(';', queries.Select(q =>
            $"{q.EntityTypeId?.ToString(CultureInfo.InvariantCulture) ?? "-"}:{string.Join(',', q.ParentIds.Order())}"));
    }

    private static MisGeoLevelDto Level(int id, string name)
    {
        return new MisGeoLevelDto { DivisionId = 5, GeoLevelId = id, Name = name };
    }

    private static MisEntityDto Entity(int id, int geoLevelId, int typeId = 0)
    {
        return new MisEntityDto { DivisionId = 5, EntityId = id, GeoLevelId = geoLevelId, EntityTypeId = typeId, Name = $"e{id}" };
    }
}
